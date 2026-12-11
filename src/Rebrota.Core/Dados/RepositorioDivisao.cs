using System.Data.Common;
using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>Como terminou o pedido de divisão: o corte, a mensagem do problema (nula se deu certo) e o registro gravado.</summary>
public sealed record ResultadoDivisao(ResultadoCorte Corte, string? Erro, Guid? DivisaoId)
{
    public bool Gravou => DivisaoId is not null;
}

/// <summary>A aprovação: o pedido de processamento usado e se ele foi criado agora (ou era um que já estava na fila).</summary>
public sealed record ResultadoAprovacao(long ProcessamentoId, bool PedidoNovo, bool JaEstavaAprovada);

/// <summary>
/// Divisão de área pelo produtor. O corte é do PostGIS (<c>ST_Split</c>) e é refeito dentro da transação que
/// grava, a partir da linha: a tela nunca manda o desenho das partes. A original é desativada, as partes nascem
/// com a leitura do satélite travada (até a aprovação) e os lotes passam para a parte escolhida, com o registro
/// da mudança. As travas finais (dentro da fazenda, sem sobreposição, histórico imutável) estão no banco.
/// </summary>
public sealed class RepositorioDivisao(FabricaConexao fabrica, ServicoDivisao regra)
{
    private const string ConsultaDivisao = """
        SELECT d.id, d.fazenda_id, f.nome AS fazenda_nome, d.area_original_id, o.nome AS original_nome,
               d.area_a_id, a.nome AS nome_a, a.tarefas AS tarefas_a, d.area_b_id, b.nome AS nome_b, b.tarefas AS tarefas_b,
               d.data, u.nome AS usuario_nome, d.aprovada_em, ap.nome AS aprovada_por_nome, d.aprovacao_automatica, d.processamento_id,
               d.desfeita_em, d.desfeita_data, (a.ativa AND b.ativa) AS partes_ativas
        FROM divisao_area d
        JOIN fazenda f ON f.id = d.fazenda_id
        JOIN area o ON o.id = d.area_original_id
        JOIN area a ON a.id = d.area_a_id
        JOIN area b ON b.id = d.area_b_id
        JOIN usuario u ON u.id = d.usuario_id
        LEFT JOIN usuario ap ON ap.id = d.aprovada_por
        """;

    /// <summary>
    /// Área que pode ser dividida a partir desta fazenda: ativa, da própria fazenda e que não é represa. Área de
    /// outra fazenda (ou já dividida) devolve nulo, e a página responde 404.
    /// </summary>
    public async Task<Area?> AreaParaDividirAsync(Guid fazendaId, Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Area>("""
            SELECT id, fazenda_id, nome, nome_original, tipo, tarefas, area_tarefas_informada AS tarefas_informadas, ativa, reserva_legal,
                   desenho_alterado_em, profundidade_m
            FROM area WHERE id = @areaId AND fazenda_id = @fazendaId AND ativa AND tipo <> 'represa'
            """, new { fazendaId, areaId });
    }

    /// <summary>Como a linha corta a área, sem gravar nada (a prévia que o produtor confere antes de confirmar).</summary>
    public async Task<(ResultadoCorte Corte, IReadOnlyList<ParteDaArea> Partes)> CortarAsync(Guid areaId, IReadOnlyList<PontoDaLinha> linha,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var (corte, partes) = await CortarAsync(conexao, null, areaId, linha);
        return (corte, [.. partes.Select(p => new ParteDaArea(p.GeoJson, p.Tarefas))]);
    }

    private sealed record ParteCortada(string GeoJson, string Wkt, decimal Tarefas);

    private sealed class DivisaoParaAprovar
    {
        public Guid FazendaId { get; init; }
        public Guid Original { get; init; }
        public Guid A { get; init; }
        public Guid B { get; init; }
        public long? ProcessamentoId { get; init; }
    }

    private async Task<(ResultadoCorte, List<ParteCortada>)> CortarAsync(NpgsqlConnection conexao, DbTransaction? transacao, Guid areaId,
        IReadOnlyList<PontoDaLinha> linha)
    {
        var wkt = ServicoDivisao.WktProlongado(linha);
        var (simples, poligonos) = await conexao.QuerySingleAsync<(bool, int)>("""
            SELECT ST_IsSimple(ST_GeomFromText(@wkt, 4674)), (SELECT ST_NumGeometries(geom) FROM area WHERE id = @areaId)
            """, new { wkt, areaId }, transacao);
        if (!simples) return (ResultadoCorte.LinhaCruzada, []);

        List<ParteCortada> partes;
        try
        {
            // Partes de menos de 1 m² são sobra do cálculo, não pedaço de terra
            partes = [.. await conexao.QueryAsync<ParteCortada>("""
                SELECT ST_AsGeoJSON(d.geom, 7) AS geojson, ST_AsText(d.geom) AS wkt, area_em_tarefas(d.geom) AS tarefas
                FROM area a, ST_Dump(ST_Split(a.geom, ST_GeomFromText(@wkt, 4674))) d
                WHERE a.id = @areaId AND ST_Area(d.geom::geography) > 1
                ORDER BY ST_Area(d.geom::geography) DESC
                """, new { wkt, areaId }, transacao)];
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.InternalError)
        {
            // O GEOS recusa linha que corre por cima da cerca da área: pede para marcar de novo
            return (ResultadoCorte.SobreACerca, []);
        }
        // Área desenhada em mais de um pedaço: a linha que não atravessa devolve os mesmos pedaços
        if (partes.Count <= poligonos) return (ResultadoCorte.NaoAtravessou, partes);
        return (regra.Avaliar([.. partes.Select(p => p.Tarefas)]), partes);
    }

    /// <summary>Nomes que as partes não podem repetir: o de cada área da fazenda (ativa ou não) e o da importação.</summary>
    /// <param name="ignorar">As partes da divisão que vai ser trocada ("mudar a linha"): os nomes delas ficam livres.</param>
    public async Task<IReadOnlyList<string>> NomesEmUsoAsync(Guid fazendaId, IReadOnlyList<Guid>? ignorar = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<string>(ConsultaNomesEmUso, new { fazendaId, ignorar = (ignorar ?? []).ToArray() })];
    }

    // O nome de cada área ativa e da área dividida (que volta se a divisão for desfeita), e o nome original de todas
    // (o banco não deixa repetir; o das partes desfeitas ganha um sufixo e fica livre)
    private const string ConsultaNomesEmUso = """
        SELECT nome FROM area
        WHERE fazenda_id = @fazendaId AND NOT (id = ANY(@ignorar))
          AND (ativa OR id IN (SELECT area_original_id FROM divisao_area WHERE fazenda_id = @fazendaId AND desfeita_em IS NULL))
        UNION
        SELECT nome_original FROM area WHERE fazenda_id = @fazendaId AND NOT (id = ANY(@ignorar))
        """;

    /// <summary>A divisão que ainda vale e pode ser desfeita ou refeita a partir desta fazenda (nula: 404).</summary>
    public async Task<DivisaoArea?> EditavelAsync(Guid fazendaId, Guid divisaoId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var divisao = await conexao.QuerySingleOrDefaultAsync<DivisaoArea>(
            $"{ConsultaDivisao} WHERE d.id = @divisaoId AND d.fazenda_id = @fazendaId", new { fazendaId, divisaoId });
        return divisao is { Editavel: true } ? divisao : null;
    }

    /// <summary>
    /// Desfaz a divisão: a área original volta, as partes saem do painel (desativadas, com o histórico) e os lotes
    /// que estavam nelas voltam para a original, com o registro da mudança. Devolve o problema, ou nulo.
    /// </summary>
    public async Task<string?> DesfazerAsync(Guid fazendaId, Guid divisaoId, Guid usuarioId, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var erro = await DesfazerAsync(conexao, transacao, fazendaId, divisaoId, null, usuarioId, data, moverLotes: true);
            if (erro is not null) return erro;
            await transacao.CommitAsync(cancelamento);
            return null;
        }
        catch (PostgresException erro) when (erro.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return erro.SqlState == PostgresErrorCodes.UniqueViolation
                ? "Outra área ativa já usa o nome da área original. Peça ao suporte para trocar um dos nomes."
                : erro.MessageText;
        }
    }

    /// <param name="original">Quando a divisão é trocada ("mudar a linha"): a área original que a tela mostrou.</param>
    /// <param name="moverLotes">Desfazer só: os lotes voltam para a original. Na troca, eles vão direto para a parte nova.</param>
    private static async Task<string?> DesfazerAsync(NpgsqlConnection conexao, DbTransaction transacao, Guid fazendaId, Guid divisaoId,
        Guid? original, Guid usuarioId, DateOnly data, bool moverLotes)
    {
        var d = await conexao.QuerySingleOrDefaultAsync<DivisaoParaAprovar>("""
            SELECT d.fazenda_id, d.area_original_id AS original, d.area_a_id AS a, d.area_b_id AS b, d.processamento_id
            FROM divisao_area d
            WHERE d.id = @divisaoId AND d.fazenda_id = @fazendaId AND d.desfeita_em IS NULL
            FOR UPDATE
            """, new { divisaoId, fazendaId }, transacao);
        if (d is null || (original is { } o && o != d.Original))
            return "Esta divisão já foi desfeita ou mudou. Volte ao painel e confira.";
        var ativas = await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM (SELECT 1 FROM area WHERE id IN (@A, @B) AND ativa FOR UPDATE) x", new { d.A, d.B }, transacao);
        if (ativas != 2)
            return "Uma das partes já foi dividida de novo. Desfaça essa divisão primeiro.";

        // As partes saem; o nome original delas ganha um sufixo para o nome ficar livre numa nova divisão
        await conexao.ExecuteAsync("""
            UPDATE area SET ativa = false, nome_original = nome_original || ' · desfeita ' || left(id::text, 8)
            WHERE id IN (@A, @B)
            """, new { d.A, d.B }, transacao);
        await conexao.ExecuteAsync("UPDATE area SET ativa = true WHERE id = @Original", new { d.Original }, transacao);
        if (moverLotes)
        {
            var lotes = (await conexao.QueryAsync<Guid>("""
                SELECT l.id FROM lote l JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
                WHERE l.ativo AND ll.area_id IN (@A, @B)
                ORDER BY l.id
                FOR UPDATE OF l
                """, new { d.A, d.B }, transacao)).ToList();
            foreach (var lote in lotes)
            {
                await conexao.ExecuteAsync("UPDATE lote_local SET ate = @data WHERE lote_id = @lote AND ate IS NULL", new { lote, data }, transacao);
                await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @Original, @data)",
                    new { lote, d.Original, data }, transacao);
            }
        }
        await conexao.ExecuteAsync("""
            UPDATE divisao_area SET desfeita_em = now(), desfeita_data = @data, desfeita_por = @usuarioId WHERE id = @divisaoId
            """, new { divisaoId, data, usuarioId }, transacao);
        return null;
    }

    /// <summary>
    /// Grava a divisão numa transação. <paramref name="aprovarAgora"/>: a aprovação automática
    /// (<see cref="ConfiguracaoDivisao.AprovacaoAutomatica"/>), feita na mesma transação.
    /// </summary>
    public async Task<ResultadoDivisao> DividirAsync(PedidoDivisao pedido, bool aprovarAgora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);

        // "Mudar a linha": desfaz a divisão que vale hoje na mesma transação (a área original volta a ficar ativa)
        Guid[] lugaresDosLotes = [pedido.AreaId];
        if (pedido.Substitui is { } substitui)
        {
            var antigas = (await conexao.QueryAsync<(Guid A, Guid B)>(
                "SELECT area_a_id, area_b_id FROM divisao_area WHERE id = @substitui", new { substitui }, transacao)).ToList();
            if (antigas.Count == 1) lugaresDosLotes = [pedido.AreaId, antigas[0].A, antigas[0].B];
            try
            {
                if (await DesfazerAsync(conexao, transacao, pedido.FazendaId, substitui, pedido.AreaId, pedido.UsuarioId, pedido.Data, moverLotes: false) is { } erro)
                    return new ResultadoDivisao(ResultadoCorte.Ok, erro, null);
            }
            catch (PostgresException erro) when (erro.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
            {
                return new ResultadoDivisao(ResultadoCorte.Ok, erro.MessageText, null);
            }
        }

        // Trava a área: duas confirmações seguidas (dois toques) não dividem duas vezes
        var original = await conexao.QuerySingleOrDefaultAsync<Guid?>("""
            SELECT id FROM area WHERE id = @AreaId AND fazenda_id = @FazendaId AND ativa AND tipo <> 'represa' FOR UPDATE
            """, new { pedido.AreaId, pedido.FazendaId }, transacao);
        if (original is null)
            return new ResultadoDivisao(ResultadoCorte.Ok, "Esta área já foi dividida ou não está mais ativa. Volte ao painel e confira.", null);

        var (corte, partes) = await CortarAsync(conexao, transacao, pedido.AreaId, pedido.Linha);
        if (corte != ResultadoCorte.Ok)
            return new ResultadoDivisao(corte, regra.Mensagem(corte, [.. partes.Select(p => p.Tarefas)]), null);

        var nomesEmUso = await conexao.QueryAsync<string>(ConsultaNomesEmUso, new { fazendaId = pedido.FazendaId, ignorar = Array.Empty<Guid>() }, transacao);
        if (ServicoDivisao.ValidarNomes(pedido.NomeA, pedido.NomeB, nomesEmUso) is { Count: > 0 } errosNome)
            return new ResultadoDivisao(corte, errosNome.Values.First(), null);

        // Lotes que estão agora na área: cada um precisa ter a parte escolhida
        var lotes = (await conexao.QueryAsync<Guid>("""
            SELECT l.id FROM lote l JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
            WHERE l.ativo AND ll.area_id = ANY(@lugaresDosLotes)
            ORDER BY l.id
            FOR UPDATE OF l
            """, new { lugaresDosLotes }, transacao)).ToList();
        if (ServicoDivisao.LotesSemParte(lotes, pedido.ParteDoLote).Count > 0)
            return new ResultadoDivisao(corte, "Os lotes desta área mudaram enquanto você dividia. Confira de novo em qual parte fica cada lote.", null);

        try
        {
            await conexao.ExecuteAsync("UPDATE area SET ativa = false WHERE id = @AreaId", new { pedido.AreaId }, transacao);
            var ids = new List<Guid>();
            foreach (var (parte, nome) in new[] { (partes[0], pedido.NomeA.Trim()), (partes[1], pedido.NomeB.Trim()) })
                ids.Add(await conexao.ExecuteScalarAsync<Guid>("""
                    INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, reserva_legal, leitura_liberada)
                    SELECT fazenda_id, @nome, @nome, tipo, ST_Multi(ST_GeomFromText(@wkt, 4674)), reserva_legal, false
                    FROM area WHERE id = @AreaId
                    RETURNING id
                    """, new { nome, wkt = parte.Wkt, pedido.AreaId }, transacao));

            foreach (var lote in lotes)
            {
                var destino = pedido.ParteDoLote[lote] == 1 ? ids[0] : ids[1];
                await conexao.ExecuteAsync("UPDATE lote_local SET ate = @Data WHERE lote_id = @lote AND ate IS NULL",
                    new { lote, pedido.Data }, transacao);
                await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @destino, @Data)",
                    new { lote, destino, pedido.Data }, transacao);
            }

            var divisaoId = await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO divisao_area (fazenda_id, area_original_id, area_a_id, area_b_id, linha, data, usuario_id)
                VALUES (@FazendaId, @AreaId, @a, @b, ST_GeomFromText(@linha, 4674), @Data, @UsuarioId)
                RETURNING id
                """, new { pedido.FazendaId, pedido.AreaId, a = ids[0], b = ids[1], linha = ServicoDivisao.WktProlongado(pedido.Linha),
                    pedido.Data, pedido.UsuarioId }, transacao);

            if (aprovarAgora)
                await AprovarAsync(conexao, transacao, divisaoId, null, automatica: true);
            // A cerca virou divisão: o rascunho dela sai
            await conexao.ExecuteAsync("DELETE FROM rascunho_cerca WHERE area_id = @AreaId", new { pedido.AreaId }, transacao);

            await transacao.CommitAsync(cancelamento);
            return new ResultadoDivisao(corte, null, divisaoId);
        }
        catch (PostgresException erro) when (erro.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            // As travas do banco: parte fora da fazenda, por cima de outra área ou nome repetido
            return new ResultadoDivisao(corte, erro.SqlState == PostgresErrorCodes.UniqueViolation
                ? "Já existe uma área com esse nome nesta fazenda. Escolha outro nome."
                : erro.MessageText, null);
        }
    }

    /// <summary>
    /// Aprova a divisão: libera a leitura das partes e grava o pedido de processamento com o histórico desde
    /// 2018. Se já houver um pedido na fila (o banco aceita um só), usa o mesmo. Aprovar de novo não cria outro
    /// pedido. Nulo: divisão inexistente.
    /// </summary>
    public async Task<ResultadoAprovacao?> AprovarAsync(Guid divisaoId, Guid aprovadorId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var resultado = await AprovarAsync(conexao, transacao, divisaoId, aprovadorId, automatica: false);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    private static async Task<ResultadoAprovacao?> AprovarAsync(NpgsqlConnection conexao, DbTransaction transacao, Guid divisaoId,
        Guid? aprovadorId, bool automatica)
    {
        var d = await conexao.QuerySingleOrDefaultAsync<DivisaoParaAprovar>("""
            SELECT fazenda_id, area_a_id AS a, area_b_id AS b, processamento_id FROM divisao_area
            WHERE id = @divisaoId AND desfeita_em IS NULL
            FOR UPDATE
            """, new { divisaoId }, transacao);
        // Divisão inexistente ou já desfeita: nada a aprovar
        if (d is null) return null;
        if (d.ProcessamentoId is { } jaPedido) return new ResultadoAprovacao(jaPedido, false, true);

        await conexao.ExecuteAsync("UPDATE area SET leitura_liberada = true WHERE id IN (@A, @B)", new { d.A, d.B }, transacao);
        var (processamento, novo) = await PedirProcessamentoAsync(conexao, transacao, d.FazendaId, aprovadorId);

        await conexao.ExecuteAsync("""
            UPDATE divisao_area SET aprovada_em = now(), aprovada_por = @aprovadorId, aprovacao_automatica = @automatica,
                   processamento_id = @processamento
            WHERE id = @divisaoId
            """, new { divisaoId, aprovadorId, automatica, processamento }, transacao);
        return new ResultadoAprovacao(processamento, novo, false);
    }

    /// <summary>
    /// O pedido de processamento do satélite com o histórico desde 2018 (desenho novo feito pelo produtor). Se já
    /// houver um pedido na fila (o banco aceita um só), usa o mesmo.
    /// </summary>
    private static async Task<(long Id, bool Novo)> PedirProcessamentoAsync(NpgsqlConnection conexao, DbTransaction transacao,
        Guid fazendaId, Guid? pedidoPor)
    {
        // O job pode pegar o pedido da fila entre as duas consultas: tenta de novo
        for (var tentativa = 0; tentativa < 5; tentativa++)
        {
            var novo = await conexao.ExecuteScalarAsync<long?>("""
                INSERT INTO processamento (origem, status, pedido_por, fazenda_id, historico_desde)
                VALUES ('divisao', 'pendente', @pedidoPor, @fazendaId, @desde)
                ON CONFLICT DO NOTHING
                RETURNING id
                """, new { pedidoPor, fazendaId, desde = ServicoPainel.InicioDoHistorico }, transacao);
            if (novo is { } id) return (id, true);
            if (await conexao.ExecuteScalarAsync<long?>("SELECT id FROM processamento WHERE status = 'pendente' FOR UPDATE",
                    transaction: transacao) is { } naFila)
                return (naFila, false);
        }
        throw new InvalidOperationException("Não foi possível gravar o pedido de processamento.");
    }

    // ------------------------------------------------------------------ "Tirar cerca": juntar dois pastos

    private sealed class AreaParaJuntar
    {
        public Guid Id { get; init; }
        public string Nome { get; init; } = "";
        public TipoArea Tipo { get; init; }
        public bool ReservaLegal { get; init; }
        public decimal Tarefas { get; init; }
    }

    private sealed class DivisaoIrma
    {
        public Guid Id { get; init; }
        public string OriginalNome { get; init; } = "";
    }

    private sealed class Uniao
    {
        public double Metros { get; init; }
        public int Pedacos { get; init; }
        public string Wkt { get; init; } = "";
        public string GeoJson { get; init; } = "";
        public decimal Tarefas { get; init; }
        public string? Cerca { get; init; }
    }

    private sealed class CercaLida
    {
        public Guid A { get; init; }
        public string NomeA { get; init; } = "";
        public Guid B { get; init; }
        public string NomeB { get; init; } = "";
        public string GeoJson { get; init; } = "";
    }

    /// <summary>
    /// As cercas da fazenda que o produtor pode tirar ou mudar de lugar: a divisa entre cada par de pastos ativos
    /// vizinhos (a até <see cref="ServicoDivisao.FolgaJuncaoMetros"/>, do mesmo tipo e os dois dentro ou os dois fora
    /// da reserva legal), calculada como na prévia da junção. Pastos que só se tocam na ponta (menos de
    /// <see cref="ServicoDivisao.CercaMinimaMetros"/> de divisa) não contam.
    /// </summary>
    public async Task<IReadOnlyList<CercaEntrePastos>> CercasEntreVizinhosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var cercas = await conexao.QueryAsync<CercaLida>(new CommandDefinition("""
            WITH p AS (
              SELECT id, nome, tipo, reserva_legal, geom FROM area
              WHERE fazenda_id = @fazendaId AND ativa AND tipo <> 'represa'
            ), par AS (
              SELECT x.id AS a, x.nome AS nome_a, y.id AS b, y.nome AS nome_b, x.geom AS ga, y.geom AS gb,
                     ST_Distance(x.geom::geography, y.geom::geography) AS metros
              FROM p x JOIN p y ON x.id < y.id AND x.tipo = y.tipo AND x.reserva_legal = y.reserva_legal
               AND x.geom && ST_Expand(y.geom, 0.001)
               AND ST_DWithin(x.geom::geography, y.geom::geography, @folga)
            ), c AS (
              SELECT a, nome_a, b, nome_b, ST_CollectionExtract(ST_Intersection(ST_Boundary(ga),
                       ST_SetSRID(ST_Buffer(gb::geography, metros + 1)::geometry, 4674)), 2) AS g
              FROM par
            )
            SELECT a, nome_a, b, nome_b, ST_AsGeoJSON(ST_SimplifyPreserveTopology(g, 0.00001), 7) AS geojson
            FROM c WHERE NOT ST_IsEmpty(g) AND ST_Length(g::geography) >= @minimo
            """, new { fazendaId, folga = ServicoDivisao.FolgaJuncaoMetros, minimo = ServicoDivisao.CercaMinimaMetros },
            cancellationToken: cancelamento));
        var nomes = StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), ignoreCase: true);
        return [.. cercas
            .Select(c => nomes.Compare(c.NomeA, c.NomeB) <= 0
                ? new CercaEntrePastos(c.A, c.NomeA, c.B, c.NomeB, c.GeoJson)
                : new CercaEntrePastos(c.B, c.NomeB, c.A, c.NomeA, c.GeoJson))
            .OrderBy(c => c.NomeA, nomes).ThenBy(c => c.NomeB, nomes)];
    }

    /// <summary>Os dois pastos ativos que podem ser juntados (a tela mostra o nome e o tamanho de cada um).</summary>
    public async Task<PreviaJuncao> PreverJuncaoAsync(Guid fazendaId, Guid a, Guid b, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await JuntarDesenhoAsync(conexao, null, fazendaId, a, b)).Previa;
    }

    /// <summary>
    /// O desenho do pasto junto, feito pelo PostGIS: a união dos dois. Se eles não se encostam certinho (divisa
    /// traçada à mão em dois desenhos), a fresta de até <see cref="ServicoDivisao.FolgaJuncaoMetros"/> é fechada
    /// (aumenta e diminui o desenho pela mesma distância: os cantos de fora continuam onde estavam). Com
    /// <paramref name="transacao"/>, trava as duas áreas.
    /// </summary>
    private static async Task<(PreviaJuncao Previa, string? Wkt)> JuntarDesenhoAsync(NpgsqlConnection conexao, DbTransaction? transacao,
        Guid fazendaId, Guid a, Guid b)
    {
        if (a == b) return (new PreviaJuncao(ResultadoJuncao.MesmaArea), null);
        var areas = (await conexao.QueryAsync<AreaParaJuntar>($"""
            SELECT id, nome, tipo, reserva_legal, tarefas FROM area
            WHERE id IN (@a, @b) AND fazenda_id = @fazendaId AND ativa AND tipo <> 'represa'
            ORDER BY id {(transacao is null ? "" : "FOR UPDATE")}
            """, new { a, b, fazendaId }, transacao)).ToList();
        if (areas.Count != 2) return (new PreviaJuncao(ResultadoJuncao.Indisponivel), null);
        if (areas[0].Tipo != areas[1].Tipo)
            return (new PreviaJuncao(ResultadoJuncao.TiposDiferentes, TipoA: areas[0].Tipo.Nome().ToLowerInvariant(),
                TipoB: areas[1].Tipo.Nome().ToLowerInvariant()), null);
        if (areas[0].ReservaLegal != areas[1].ReservaLegal) return (new PreviaJuncao(ResultadoJuncao.ReservaDiferente), null);

        var u = await conexao.QuerySingleAsync<Uniao>("""
            WITH par AS (
              SELECT x.geom AS ga, y.geom AS gb FROM area x, area y WHERE x.id = @a AND y.id = @b
            ), u AS (
              SELECT ga, gb, ST_Union(ga, gb) AS g, ST_Distance(ga::geography, gb::geography) AS metros FROM par
            ), f AS (
              SELECT ga, gb, metros,
                CASE
                  -- Encostam: a união já é um pedaço só, sem buraco novo
                  WHEN ST_NumGeometries(g) = 1
                   AND ST_NRings(g) - 1 <= (ST_NRings(ga) - ST_NumGeometries(ga)) + (ST_NRings(gb) - ST_NumGeometries(gb)) THEN g
                  WHEN metros <= @folga THEN ST_SetSRID(ST_CollectionExtract(ST_MakeValid(
                    ST_Buffer(ST_Buffer(g::geography, metros + 1)::geometry::geography, -(metros + 1))::geometry), 3), 4674)
                  ELSE g
                END AS g
              FROM u
            )
            SELECT metros, ST_NumGeometries(g) AS pedacos, ST_AsText(ST_Multi(g)) AS wkt, ST_AsGeoJSON(g, 7) AS geojson,
                   area_em_tarefas(g) AS tarefas,
                   ST_AsGeoJSON(ST_CollectionExtract(ST_Intersection(ST_Boundary(ga),
                     ST_SetSRID(ST_Buffer(gb::geography, metros + 1)::geometry, 4674)), 2), 7) AS cerca
            FROM f
            """, new { a, b, folga = ServicoDivisao.FolgaJuncaoMetros }, transacao);
        if (u.Metros > ServicoDivisao.FolgaJuncaoMetros || u.Pedacos != 1) return (new PreviaJuncao(ResultadoJuncao.NaoEncostam), null);

        // As duas são as partes de uma divisão que vale hoje: tirar a cerca é desfazer a divisão
        var irma = await conexao.QuerySingleOrDefaultAsync<DivisaoIrma>("""
            SELECT d.id, o.nome AS original_nome FROM divisao_area d JOIN area o ON o.id = d.area_original_id
            WHERE d.fazenda_id = @fazendaId AND d.desfeita_em IS NULL
              AND ((d.area_a_id = @a AND d.area_b_id = @b) OR (d.area_a_id = @b AND d.area_b_id = @a))
            """, new { fazendaId, a, b }, transacao);
        return (new PreviaJuncao(ResultadoJuncao.Ok, u.GeoJson, u.Cerca, u.Tarefas, irma?.Id, irma?.OriginalNome), u.Wkt);
    }

    /// <summary>
    /// Tira a cerca entre dois pastos vizinhos, numa transação: as duas áreas saem do painel (desativadas, com o
    /// histórico), nasce o pasto junto com a leitura liberada e o pedido de processamento, e os lotes das duas
    /// passam para ele, com o registro da mudança. Se os dois são as partes de uma divisão que vale hoje, desfaz a
    /// divisão (a área original volta, com as leituras dela) e dá a ela o nome escolhido. Devolve o problema, ou o
    /// pasto que ficou.
    /// </summary>
    public async Task<(string? Erro, Guid? Area)> JuntarAsync(PedidoJuncao pedido, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var (previa, wkt) = await JuntarDesenhoAsync(conexao, transacao, pedido.FazendaId, pedido.AreaA, pedido.AreaB);
        if (previa.Resultado != ResultadoJuncao.Ok || wkt is null) return (regra.Mensagem(previa), null);

        var original = previa.Divisao is { } divisaoId
            ? await conexao.ExecuteScalarAsync<Guid>("SELECT area_original_id FROM divisao_area WHERE id = @divisaoId", new { divisaoId }, transacao)
            : (Guid?)null;
        Guid[] ignorar = original is { } o ? [pedido.AreaA, pedido.AreaB, o] : [pedido.AreaA, pedido.AreaB];
        var usados = new HashSet<string>(await conexao.QueryAsync<string>(ConsultaNomesEmUso, new { fazendaId = pedido.FazendaId, ignorar }, transacao),
            StringComparer.OrdinalIgnoreCase);
        if (ServicoDivisao.ValidarNome(pedido.Nome, usados, "Dê um nome ao pasto junto, ex.: Manga grande.") is { } erroNome) return (erroNome, null);
        var nome = pedido.Nome.Trim();

        try
        {
            Guid area;
            if (previa.Divisao is { } divisao && original is { } volta)
            {
                if (await DesfazerAsync(conexao, transacao, pedido.FazendaId, divisao, null, pedido.UsuarioId, pedido.Data, moverLotes: true) is { } erro)
                    return (erro, null);
                await conexao.ExecuteAsync("UPDATE area SET nome = @nome WHERE id = @volta", new { nome, volta }, transacao);
                area = volta;
            }
            else
            {
                // As duas saem; o nome original delas ganha um sufixo para o nome ficar livre
                await conexao.ExecuteAsync("""
                    UPDATE area SET ativa = false, nome_original = nome_original || ' · juntada ' || left(id::text, 8)
                    WHERE id IN (@AreaA, @AreaB)
                    """, new { pedido.AreaA, pedido.AreaB }, transacao);
                area = await conexao.ExecuteScalarAsync<Guid>("""
                    INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, reserva_legal, leitura_liberada)
                    SELECT fazenda_id, @nome, @nome, tipo, ST_Multi(ST_GeomFromText(@wkt, 4674)), reserva_legal, true
                    FROM area WHERE id = @AreaA
                    RETURNING id
                    """, new { nome, wkt, pedido.AreaA }, transacao);

                var lotes = (await conexao.QueryAsync<Guid>("""
                    SELECT l.id FROM lote l JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
                    WHERE l.ativo AND ll.area_id IN (@AreaA, @AreaB)
                    ORDER BY l.id
                    FOR UPDATE OF l
                    """, new { pedido.AreaA, pedido.AreaB }, transacao)).ToList();
                foreach (var lote in lotes)
                {
                    await conexao.ExecuteAsync("UPDATE lote_local SET ate = @Data WHERE lote_id = @lote AND ate IS NULL", new { lote, pedido.Data }, transacao);
                    await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @area, @Data)",
                        new { lote, area, pedido.Data }, transacao);
                }

                var (processamento, _) = await PedirProcessamentoAsync(conexao, transacao, pedido.FazendaId, pedido.UsuarioId);
                await conexao.ExecuteAsync("""
                    INSERT INTO juncao_area (fazenda_id, area_a_id, area_b_id, area_nova_id, cerca, data, usuario_id, processamento_id)
                    VALUES (@FazendaId, @AreaA, @AreaB, @area,
                            CASE WHEN @cerca IS NULL THEN NULL ELSE ST_SetSRID(ST_GeomFromGeoJSON(@cerca), 4674) END,
                            @Data, @UsuarioId, @processamento)
                    """, new { pedido.FazendaId, pedido.AreaA, pedido.AreaB, area, cerca = previa.Cerca, pedido.Data, pedido.UsuarioId, processamento },
                    transacao);
            }
            await transacao.CommitAsync(cancelamento);
            return (null, area);
        }
        catch (PostgresException erro) when (erro.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return (erro.SqlState == PostgresErrorCodes.UniqueViolation
                ? "Já existe uma área com esse nome nesta fazenda. Escolha outro nome."
                : erro.MessageText, null);
        }
    }

    // ------------------------------------------------------------------ "Mudar cerca de lugar"

    private sealed class ParteMudada
    {
        public string GeoJson { get; init; } = "";
        public string Wkt { get; init; } = "";
        public decimal Tarefas { get; init; }
        /// <summary>Quanto da parte cai onde era o pasto A (m²): a que tem mais fica com o nome e os lotes de A.</summary>
        public double ComA { get; init; }
    }

    /// <summary>
    /// A cerca de hoje entre os dois pastos, como pontos para o mapa ([[lon, lat], ...]): o trecho mais comprido da
    /// divisa, simplificado (cerca de 1 m). Nulo se eles não podem ter a cerca mudada (o motivo vem na prévia).
    /// </summary>
    public async Task<(PreviaJuncao Previa, string? Linha)> CercaAtualAsync(Guid fazendaId, Guid a, Guid b, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var (previa, _) = await JuntarDesenhoAsync(conexao, null, fazendaId, a, b);
        if (previa.Resultado != ResultadoJuncao.Ok || previa.Cerca is null) return (previa, null);
        var geojson = await conexao.ExecuteScalarAsync<string?>("""
            WITH c AS (SELECT ST_LineMerge(ST_SetSRID(ST_GeomFromGeoJSON(@cerca), 4674)) AS g),
                 l AS (SELECT (ST_Dump(g)).geom AS g FROM c)
            SELECT ST_AsGeoJSON(ST_SimplifyPreserveTopology(g, 0.00001), 7) FROM l
            WHERE GeometryType(g) = 'LINESTRING'
            ORDER BY ST_Length(g::geography) DESC LIMIT 1
            """, new { cerca = previa.Cerca });
        if (geojson is null) return (previa, null);
        using var documento = System.Text.Json.JsonDocument.Parse(geojson);
        var pontos = documento.RootElement.GetProperty("coordinates").EnumerateArray()
            .Select(c => new PontoDaLinha(Math.Round(c[0].GetDouble(), 7), Math.Round(c[1].GetDouble(), 7))).ToList();
        // Cerca muito recortada: fica com um a cada tantos pontos, sempre com as duas pontas
        if (pontos.Count > ServicoDivisao.MaximoDePontos)
        {
            var passo = (int)Math.Ceiling(pontos.Count / (double)(ServicoDivisao.MaximoDePontos - 1));
            pontos = [.. pontos.Where((_, i) => i % passo == 0), pontos[^1]];
        }
        return (previa, pontos.Count >= 2 ? ServicoDivisao.LinhaParaCampo(pontos) : null);
    }

    /// <summary>Como ficam os dois pastos com a cerca nova, sem gravar (a tela de conferir).</summary>
    public async Task<PreviaMudanca> PreverMudancaAsync(Guid fazendaId, Guid a, Guid b, IReadOnlyList<PontoDaLinha> linha,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var (previa, _) = await CortarMudancaAsync(conexao, null, fazendaId, a, b, linha);
        return previa;
    }

    // Junta os dois (o desenho do PostGIS, com a fresta fechada) e corta pela linha nova. A primeira parte é a de A.
    private async Task<(PreviaMudanca Previa, List<ParteMudada> Partes)> CortarMudancaAsync(NpgsqlConnection conexao, DbTransaction? transacao,
        Guid fazendaId, Guid a, Guid b, IReadOnlyList<PontoDaLinha> linha)
    {
        var (juncao, uniao) = await JuntarDesenhoAsync(conexao, transacao, fazendaId, a, b);
        if (juncao.Resultado != ResultadoJuncao.Ok || uniao is null)
            return (new PreviaMudanca(ResultadoCorte.Ok, [], regra.Mensagem(juncao)), []);
        var wkt = ServicoDivisao.WktProlongado(linha);
        if (!await conexao.ExecuteScalarAsync<bool>("SELECT ST_IsSimple(ST_GeomFromText(@wkt, 4674))", new { wkt }, transacao))
            return (new PreviaMudanca(ResultadoCorte.LinhaCruzada, []), []);
        List<ParteMudada> partes;
        try
        {
            partes = [.. await conexao.QueryAsync<ParteMudada>("""
                SELECT ST_AsGeoJSON(d.geom, 7) AS geojson, ST_AsText(d.geom) AS wkt, area_em_tarefas(d.geom) AS tarefas,
                       ST_Area(ST_Intersection(d.geom, (SELECT geom FROM area WHERE id = @a))::geography) AS com_a
                FROM ST_Dump(ST_Split(ST_GeomFromText(@uniao, 4674), ST_GeomFromText(@wkt, 4674))) d
                WHERE ST_Area(d.geom::geography) > 1
                ORDER BY ST_Area(d.geom::geography) DESC
                """, new { uniao, wkt, a }, transacao)];
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.InternalError)
        {
            return (new PreviaMudanca(ResultadoCorte.SobreACerca, []), []);
        }
        var corte = partes.Count <= 1 ? ResultadoCorte.NaoAtravessou : regra.Avaliar([.. partes.Select(p => p.Tarefas)]);
        if (corte == ResultadoCorte.Ok && partes[1].ComA > partes[0].ComA) partes.Reverse();
        return (new PreviaMudanca(corte, [.. partes.Select(p => new ParteDaArea(p.GeoJson, p.Tarefas))]), partes);
    }

    /// <summary>
    /// Muda de lugar a cerca entre dois pastos vizinhos, numa transação: os dois saem do painel (desativados, com o
    /// histórico) e entram os dois novos, com a cerca nova entre eles, a leitura liberada e o pedido de
    /// processamento. Os lotes de A vão para o novo A e os de B para o novo B. Devolve o problema, ou os novos.
    /// </summary>
    public async Task<(ResultadoCorte Corte, string? Erro, IReadOnlyList<Guid>? Novas)> MudarCercaAsync(PedidoMudanca pedido,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var (previa, partes) = await CortarMudancaAsync(conexao, transacao, pedido.FazendaId, pedido.AreaA, pedido.AreaB, pedido.Linha);
        if (previa.ErroJuncao is { } erroJuncao) return (ResultadoCorte.Ok, erroJuncao, null);
        if (previa.Corte != ResultadoCorte.Ok) return (previa.Corte, regra.Mensagem(previa.Corte, [.. partes.Select(p => p.Tarefas)]), null);

        Guid[] ignorar = [pedido.AreaA, pedido.AreaB];
        var nomesEmUso = await conexao.QueryAsync<string>(ConsultaNomesEmUso, new { fazendaId = pedido.FazendaId, ignorar }, transacao);
        if (ServicoDivisao.ValidarNomes(pedido.NomeA, pedido.NomeB, nomesEmUso) is { Count: > 0 } errosNome)
            return (ResultadoCorte.Ok, errosNome.Values.First(), null);

        try
        {
            await conexao.ExecuteAsync("""
                UPDATE area SET ativa = false, nome_original = nome_original || ' · cerca mudada ' || left(id::text, 8)
                WHERE id IN (@AreaA, @AreaB)
                """, new { pedido.AreaA, pedido.AreaB }, transacao);
            var novas = new List<Guid>();
            foreach (var (parte, nome, de) in new[] { (partes[0], pedido.NomeA.Trim(), pedido.AreaA), (partes[1], pedido.NomeB.Trim(), pedido.AreaB) })
            {
                var nova = await conexao.ExecuteScalarAsync<Guid>("""
                    INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, reserva_legal, leitura_liberada)
                    SELECT fazenda_id, @nome, @nome, tipo, ST_Multi(ST_GeomFromText(@wkt, 4674)), reserva_legal, true
                    FROM area WHERE id = @de
                    RETURNING id
                    """, new { nome, wkt = parte.Wkt, de }, transacao);
                novas.Add(nova);
                var lotes = (await conexao.QueryAsync<Guid>("""
                    SELECT l.id FROM lote l JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
                    WHERE l.ativo AND ll.area_id = @de ORDER BY l.id FOR UPDATE OF l
                    """, new { de }, transacao)).ToList();
                foreach (var lote in lotes)
                {
                    await conexao.ExecuteAsync("UPDATE lote_local SET ate = @Data WHERE lote_id = @lote AND ate IS NULL", new { lote, pedido.Data }, transacao);
                    await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @nova, @Data)",
                        new { lote, nova, pedido.Data }, transacao);
                }
            }
            var (processamento, _) = await PedirProcessamentoAsync(conexao, transacao, pedido.FazendaId, pedido.UsuarioId);
            await conexao.ExecuteAsync("""
                INSERT INTO cerca_mudada (fazenda_id, area_a_id, area_b_id, nova_a_id, nova_b_id, linha, data, usuario_id, processamento_id)
                VALUES (@FazendaId, @AreaA, @AreaB, @novaA, @novaB, ST_GeomFromText(@linha, 4674), @Data, @UsuarioId, @processamento)
                """, new { pedido.FazendaId, pedido.AreaA, pedido.AreaB, novaA = novas[0], novaB = novas[1],
                    linha = ServicoDivisao.WktProlongado(pedido.Linha), pedido.Data, pedido.UsuarioId, processamento }, transacao);
            await conexao.ExecuteAsync("DELETE FROM rascunho_cerca WHERE area_id IN (@AreaA, @AreaB)", new { pedido.AreaA, pedido.AreaB }, transacao);
            await transacao.CommitAsync(cancelamento);
            return (ResultadoCorte.Ok, null, novas);
        }
        catch (PostgresException erro) when (erro.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.UniqueViolation)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return (ResultadoCorte.Ok, erro.SqlState == PostgresErrorCodes.UniqueViolation
                ? "Já existe uma área com esse nome nesta fazenda. Escolha outro nome."
                : erro.MessageText, null);
        }
    }

    /// <summary>Cercas mudadas de lugar na fazenda (linha do tempo), com os pastos de antes (o histórico deles fica).</summary>
    public async Task<IReadOnlyList<CercaMudada>> CercasMudadasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<CercaMudada>("""
            SELECT c.id, c.area_a_id, c.area_b_id, a.nome AS nome_a, b.nome AS nome_b, c.data
            FROM cerca_mudada c JOIN area a ON a.id = c.nova_a_id JOIN area b ON b.id = c.nova_b_id
            WHERE c.fazenda_id = @fazendaId ORDER BY c.data DESC, c.criado_em DESC
            """, new { fazendaId })];
    }

    // ------------------------------------------------------------------ cerca começada (rascunho)

    private const string ConsultaRascunho = """
        SELECT r.area_id, a.nome AS area_nome, r.linha::text AS linha, r.atualizado_em, u.nome AS usuario_nome
        FROM rascunho_cerca r JOIN area a ON a.id = r.area_id JOIN usuario u ON u.id = r.usuario_id
        """;

    /// <summary>A cerca começada nesta área e não terminada (nula se não há).</summary>
    public async Task<RascunhoCerca?> RascunhoAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<RascunhoCerca>($"{ConsultaRascunho} WHERE r.area_id = @areaId AND a.ativa", new { areaId });
    }

    /// <summary>Cercas começadas nas áreas ativas da fazenda, da mais recente para a mais antiga.</summary>
    public async Task<IReadOnlyList<RascunhoCerca>> RascunhosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<RascunhoCerca>($"{ConsultaRascunho} WHERE r.fazenda_id = @fazendaId AND a.ativa ORDER BY r.atualizado_em DESC",
            new { fazendaId })];
    }

    /// <summary>
    /// Guarda a cerca começada na área (substitui a anterior). Sem pontos, apaga: "Recomeçar". Falso se a área não é
    /// desta fazenda ou não está ativa.
    /// </summary>
    public async Task<bool> GuardarRascunhoAsync(Guid fazendaId, Guid areaId, IReadOnlyList<PontoDaLinha>? linha, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        if (linha is null || linha.Count == 0)
        {
            await conexao.ExecuteAsync("DELETE FROM rascunho_cerca WHERE area_id = @areaId AND fazenda_id = @fazendaId", new { areaId, fazendaId });
            return true;
        }
        return await conexao.ExecuteAsync("""
            INSERT INTO rascunho_cerca (area_id, fazenda_id, linha, usuario_id)
            SELECT id, fazenda_id, @linha::jsonb, @usuarioId FROM area
            WHERE id = @areaId AND fazenda_id = @fazendaId AND ativa AND tipo <> 'represa'
            ON CONFLICT (area_id) DO UPDATE SET linha = excluded.linha, usuario_id = excluded.usuario_id, atualizado_em = now()
            """, new { areaId, fazendaId, linha = ServicoDivisao.LinhaParaCampo(linha), usuarioId }) == 1;
    }

    // ------------------------------------------------------------------ medição dos toques em "Terminar cerca"

    /// <param name="tela">"dividir" ou "mudar".</param>
    public async Task RegistrarTentativaAsync(Guid fazendaId, string tela, ResultadoTentativa resultado, string? motivo = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("INSERT INTO tentativa_cerca (fazenda_id, tela, resultado, motivo) VALUES (@fazendaId, @tela, @resultado, @motivo)",
            new { fazendaId, tela, resultado = resultado.Banco(), motivo });
    }

    /// <summary>As tentativas de todas as fazendas desde <paramref name="desde"/> (área técnica).</summary>
    public async Task<ResumoTentativas> ResumoTentativasAsync(DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<(string Resultado, string? Motivo, int Quantas)>("""
            SELECT resultado, motivo, count(*)::int FROM tentativa_cerca WHERE criado_em >= @desde GROUP BY resultado, motivo
            """, new { desde })).ToList();
        var porNome = Enum.GetValues<ResultadoTentativa>().ToDictionary(r => r.Banco());
        return new ResumoTentativas
        {
            PorResultado = linhas.Where(l => porNome.ContainsKey(l.Resultado)).GroupBy(l => porNome[l.Resultado])
                .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantas)),
            Recusas = linhas.Where(l => l.Resultado == ResultadoTentativa.Recusada.Banco())
                .GroupBy(l => l.Motivo ?? "").ToDictionary(g => g.Key, g => g.Sum(l => l.Quantas)),
        };
    }

    /// <summary>Cercas tiradas na fazenda, da mais nova para a mais antiga (linha do tempo).</summary>
    public async Task<IReadOnlyList<JuncaoArea>> JuncoesDaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<JuncaoArea>("""
            SELECT j.id, j.fazenda_id, j.area_a_id, a.nome AS nome_a, j.area_b_id, b.nome AS nome_b, j.area_nova_id, n.nome AS nome_nova, j.data
            FROM juncao_area j
            JOIN area a ON a.id = j.area_a_id
            JOIN area b ON b.id = j.area_b_id
            JOIN area n ON n.id = j.area_nova_id
            WHERE j.fazenda_id = @fazendaId
            ORDER BY j.data DESC, j.criado_em DESC
            """, new { fazendaId })];
    }

    public async Task<DivisaoArea?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<DivisaoArea>($"{ConsultaDivisao} WHERE d.id = @id", new { id });
    }

    /// <summary>Divisões da fazenda, da mais nova para a mais antiga (área técnica e linha do tempo).</summary>
    public async Task<IReadOnlyList<DivisaoArea>> DaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DivisaoArea>(
            $"{ConsultaDivisao} WHERE d.fazenda_id = @fazendaId ORDER BY d.data DESC, d.criado_em DESC", new { fazendaId })];
    }

    /// <summary>Divisões de todas as fazendas esperando a aprovação, da mais antiga para a mais nova.</summary>
    public async Task<IReadOnlyList<DivisaoArea>> AguardandoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DivisaoArea>($"{ConsultaDivisao} WHERE d.aprovada_em IS NULL AND d.desfeita_em IS NULL ORDER BY d.criado_em")];
    }

    /// <summary>Partes ativas da fazenda que ainda não têm nenhuma foto boa do satélite, com a área de onde vieram.</summary>
    public async Task<IReadOnlyList<ParteAguardando>> PartesAguardandoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<ParteAguardando>("""
            SELECT p.id AS parteid, d.area_original_id AS originalid, o.nome AS originalnome, d.data, d.aprovada_em IS NOT NULL AS aprovada
            FROM divisao_area d
            JOIN area o ON o.id = d.area_original_id
            JOIN area p ON p.id IN (d.area_a_id, d.area_b_id)
            WHERE d.fazenda_id = @fazendaId AND p.ativa AND d.desfeita_em IS NULL
              AND NOT EXISTS (SELECT 1 FROM leitura l WHERE l.area_id = p.id AND l.valida)
            """, new { fazendaId })];
    }
}
