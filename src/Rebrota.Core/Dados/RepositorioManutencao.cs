using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Estruturas da fazenda e o que acontece com elas (problema, reparo, revisão). Nada se apaga: sai com cancelado_em.</summary>
public sealed class RepositorioManutencao(FabricaConexao fabrica)
{
    /// <summary>As estruturas ativas, pelo nome.</summary>
    public async Task<IReadOnlyList<Estrutura>> EstruturasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaEstrutura>("""
            SELECT e.id, e.tipo, e.nome, e.area_id AS AreaId, a.nome AS AreaNome, ST_Y(e.ponto) AS Latitude, ST_X(e.ponto) AS Longitude,
                   e.capacidade_litros AS CapacidadeLitros, e.nivel_pct AS NivelPct, e.nivel_em AS NivelEm,
                   e.fundo_pct AS FundoPct, e.quantidade, e.comprimento_m AS ComprimentoM, e.litros_cada AS LitrosCada, e.extensao_m AS ExtensaoM
            FROM estrutura e LEFT JOIN area a ON a.id = e.area_id
            WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL
            ORDER BY lower(e.nome)
            """, new { fazendaId });
        return [.. linhas.Select(l => new Estrutura(l.Id, ValoresBanco.DoBanco<TipoEstrutura>(l.Tipo), l.Nome, l.AreaId, l.AreaNome, l.Latitude, l.Longitude,
            l.CapacidadeLitros, l.NivelPct, l.NivelEm, l.FundoPct, new MedidasEstrutura(l.Quantidade, l.ComprimentoM, l.LitrosCada, l.ExtensaoM)))];
    }

    /// <summary>As ocorrências que valem das estruturas ativas, da mais nova para a mais antiga.</summary>
    public async Task<IReadOnlyList<Ocorrencia>> OcorrenciasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaOcorrencia>("""
            SELECT o.id, o.estrutura_id AS EstruturaId, o.tipo, o.data, o.descricao, o.custo, o.proxima_revisao AS ProximaRevisao, o.foto IS NOT NULL AS TemFoto,
                   o.quantidade
            FROM ocorrencia_estrutura o JOIN estrutura e ON e.id = o.estrutura_id
            WHERE o.fazenda_id = @fazendaId AND o.cancelado_em IS NULL AND e.cancelado_em IS NULL
            ORDER BY o.data DESC, o.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new Ocorrencia(l.Id, l.EstruturaId, ValoresBanco.DoBanco<TipoOcorrencia>(l.Tipo), l.Data, l.Descricao, l.Custo,
            l.ProximaRevisao, l.TemFoto, l.Quantidade))];
    }

    /// <summary>
    /// Cadastra a estrutura e devolve o número dela (o mesmo envio de novo devolve a já cadastrada). Sem medidas, vale uma,
    /// sem medida.
    /// </summary>
    public async Task<long> CriarEstruturaAsync(Guid fazendaId, TipoEstrutura tipo, string nome, Guid? areaId, double? latitude, double? longitude,
        Guid usuarioId, Guid? envio = null, MedidasEstrutura? medidas = null, CancellationToken cancelamento = default)
    {
        var m = medidas ?? MedidasEstrutura.Uma;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO estrutura (fazenda_id, tipo, nome, area_id, ponto, usuario_id, envio, quantidade, comprimento_m, litros_cada, extensao_m)
            VALUES (@fazendaId, @tipo, @nome, @areaId,
                    CASE WHEN @latitude::double precision IS NULL THEN NULL ELSE ST_SetSRID(ST_MakePoint(@longitude, @latitude), 4674) END,
                    @usuarioId, @envio, @quantidade, @comprimento, @litros, @extensao)
            ON CONFLICT DO NOTHING RETURNING id
            """, new
        {
            fazendaId, tipo = tipo.Banco(), nome = nome.Trim(), areaId, latitude, longitude, usuarioId, envio, quantidade = m.Quantidade,
            comprimento = m.ComprimentoM, litros = m.LitrosCada, extensao = m.ExtensaoM,
        });
        return id ?? await conexao.ExecuteScalarAsync<long>("SELECT id FROM estrutura WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio });
    }

    /// <summary>
    /// A água da fonte (cisterna, caixa d'água, poço, água encanada): quanto cabe, a medição do nível (como o produtor viu,
    /// guardada no histórico) e os lotes que bebem nela. Os marcados passam a beber aqui também (sem sair de onde já bebiam);
    /// os desmarcados saem daqui. Sem nível, nenhuma medição é gravada. Devolve falso quando a medição deste envio já
    /// estava gravada (reenvio sem sinal); capacidade e lotes são salvos de novo, sem efeito.
    /// </summary>
    public async Task<bool> SalvarAguaAsync(Guid fazendaId, long estruturaId, int? capacidadeLitros, MedicaoNova? medicao,
        IReadOnlyCollection<Guid> lotes, int? fundoPct = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE estrutura SET capacidade_litros = @capacidadeLitros, fundo_pct = @fundoPct
            WHERE id = @estruturaId AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { fazendaId, estruturaId, capacidadeLitros, fundoPct = (short?)fundoPct }, transacao);
        var gravou = medicao is not null && await conexao.ExecuteAsync("""
            INSERT INTO medicao_agua (fazenda_id, estrutura_id, nivel_pct, data, metodo, usuario_id, envio)
            SELECT @fazendaId, @estruturaId, @nivelPct, @data, @metodo, @usuarioId, @envio
            WHERE EXISTS (SELECT 1 FROM estrutura WHERE id = @estruturaId AND fazenda_id = @fazendaId AND cancelado_em IS NULL)
            ON CONFLICT DO NOTHING
            """, new
        {
            fazendaId, estruturaId, nivelPct = (short)medicao.NivelPct, data = medicao.Data, metodo = medicao.Metodo.Banco(),
            usuarioId = medicao.UsuarioId, envio = medicao.Envio,
        }, transacao) == 1;
        // Os lotes: os marcados passam a beber aqui também (sem sair de onde já bebiam); os desmarcados saem daqui (a
        // primeira das outras águas do lote toma o lugar da principal, no banco)
        var parametros = new { fazendaId, estruturaId, lotes = lotes.ToArray() };
        await conexao.ExecuteAsync("""
            UPDATE lote SET estrutura_agua_id = NULL WHERE fazenda_id = @fazendaId AND estrutura_agua_id = @estruturaId AND NOT (id = ANY(@lotes))
            """, parametros, transacao);
        await conexao.ExecuteAsync("""
            DELETE FROM lote_agua_outra o USING lote l
            WHERE l.id = o.lote_id AND l.fazenda_id = @fazendaId AND o.estrutura_id = @estruturaId AND NOT (o.lote_id = ANY(@lotes))
            """, parametros, transacao);
        await conexao.ExecuteAsync("""
            INSERT INTO lote_agua_outra (lote_id, estrutura_id)
            SELECT id, @estruturaId FROM lote WHERE fazenda_id = @fazendaId AND ativo AND id = ANY(@lotes)
              AND EXISTS (SELECT 1 FROM estrutura WHERE id = @estruturaId AND fazenda_id = @fazendaId AND cancelado_em IS NULL)
            ON CONFLICT DO NOTHING
            """, parametros, transacao);
        await transacao.CommitAsync(cancelamento);
        return gravou;
    }

    /// <summary>As medições do nível da fonte, da mais recente para a mais antiga.</summary>
    public async Task<IReadOnlyList<MedicaoAgua>> MedicoesAsync(Guid fazendaId, long estruturaId, int limite = 20,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaMedicao>("""
            SELECT m.id, m.estrutura_id AS EstruturaId, m.nivel_pct AS NivelPct, m.data, m.metodo, u.nome AS Quem
            FROM medicao_agua m LEFT JOIN usuario u ON u.id = m.usuario_id
            WHERE m.fazenda_id = @fazendaId AND m.estrutura_id = @estruturaId
            ORDER BY m.data DESC, m.id DESC
            LIMIT @limite
            """, new { fazendaId, estruturaId, limite });
        return [.. linhas.Select(l => new MedicaoAgua(l.Id, l.EstruturaId, l.NivelPct, l.Data, ValoresBanco.DoBanco<MetodoMedicao>(l.Metodo), l.Quem))];
    }

    /// <summary>
    /// Grava o carro-pipa que encheu a cisterna ou a caixa d'água e, quando veio <see cref="CarroPipaNovo.NivelDepois"/>,
    /// a medição de como ela ficou (no mesmo dia, olhada), numa transação. Falso quando este envio já tinha sido gravado
    /// (reenvio sem sinal): nada muda.
    /// </summary>
    public async Task<bool> RegistrarCarroPipaAsync(Guid fazendaId, long estruturaId, CarroPipaNovo pipa, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var gravou = await conexao.ExecuteAsync("""
            INSERT INTO carro_pipa (fazenda_id, estrutura_id, data, litros, valor, usuario_id, envio)
            SELECT @fazendaId, @estruturaId, @data, @litros, @valor, @usuarioId, @envio
            WHERE EXISTS (SELECT 1 FROM estrutura WHERE id = @estruturaId AND fazenda_id = @fazendaId AND cancelado_em IS NULL)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, estruturaId, data = pipa.Data, litros = pipa.Litros, valor = pipa.Valor, usuarioId = pipa.UsuarioId, envio = pipa.Envio },
            transacao) == 1;
        if (gravou && pipa.NivelDepois is { } nivel)
            await conexao.ExecuteAsync("""
                INSERT INTO medicao_agua (fazenda_id, estrutura_id, nivel_pct, data, metodo, usuario_id, envio)
                VALUES (@fazendaId, @estruturaId, @nivel, @data, 'olhado', @usuarioId, @envio)
                ON CONFLICT DO NOTHING
                """, new { fazendaId, estruturaId, nivel = (short)nivel, data = pipa.Data, usuarioId = pipa.UsuarioId, envio = pipa.Envio }, transacao);
        await transacao.CommitAsync(cancelamento);
        return gravou;
    }

    /// <summary>
    /// Os carros-pipa que valem (sem os excluídos) das estruturas ativas, do mais recente para o mais antigo: de uma
    /// estrutura (<paramref name="estruturaId"/>) ou da fazenda toda (nulo, para os gastos).
    /// </summary>
    public async Task<IReadOnlyList<CarroPipa>> CarrosPipaAsync(Guid fazendaId, long? estruturaId = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<CarroPipa>("""
            SELECT p.id, p.estrutura_id, p.data, p.litros, p.valor, u.nome AS quem
            FROM carro_pipa p
            JOIN estrutura e ON e.id = p.estrutura_id
            LEFT JOIN usuario u ON u.id = p.usuario_id
            WHERE p.fazenda_id = @fazendaId AND p.cancelado_em IS NULL AND e.cancelado_em IS NULL
              AND (@estruturaId::bigint IS NULL OR p.estrutura_id = @estruturaId)
            ORDER BY p.data DESC, p.id DESC
            """, new { fazendaId, estruturaId })];
    }

    /// <summary>Exclui o carro-pipa lançado por engano (sai das contas, fica guardado). A medição do nível que veio junto fica.</summary>
    public async Task<bool> ExcluirCarroPipaAsync(Guid fazendaId, long estruturaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE carro_pipa SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND estrutura_id = @estruturaId AND cancelado_em IS NULL
            """, new { id, fazendaId, estruturaId, usuarioId }) == 1;
    }

    /// <summary>Corrige o nome, quantos são e as medidas (comprou mais, quebrou um, mediu). Falso se a estrutura não está ativa.</summary>
    public async Task<bool> AtualizarEstruturaAsync(Guid fazendaId, long id, string nome, MedidasEstrutura medidas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE estrutura SET nome = @nome, quantidade = @quantidade, comprimento_m = @comprimento, litros_cada = @litros, extensao_m = @extensao
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new
        {
            id, fazendaId, nome = nome.Trim(), quantidade = medidas.Quantidade, comprimento = medidas.ComprimentoM, litros = medidas.LitrosCada,
            extensao = medidas.ExtensaoM,
        }) == 1;
    }

    /// <summary>Tira a estrutura da lista (desmanchada, trocada). O histórico fica guardado.</summary>
    public async Task<bool> DesativarEstruturaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE estrutura SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>
    /// Grava o problema, reparo ou revisão; num grupo, <paramref name="quantidade"/> diz quantos ele pegou. Falso quando
    /// este envio já tinha sido gravado.
    /// </summary>
    public async Task<bool> RegistrarOcorrenciaAsync(Guid fazendaId, long estruturaId, TipoOcorrencia tipo, DateOnly data, string descricao, decimal? custo,
        DateOnly? proximaRevisao, FotoRetorno? foto, Guid usuarioId, Guid? envio = null, int? quantidade = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO ocorrencia_estrutura (fazenda_id, estrutura_id, tipo, data, descricao, custo, proxima_revisao, foto_tipo, foto, usuario_id, envio, quantidade)
            VALUES (@fazendaId, @estruturaId, @tipo, @data, @descricao, @custo, @proximaRevisao, @fotoTipo, @foto, @usuarioId, @envio, @quantidade)
            ON CONFLICT DO NOTHING
            """, new
        {
            fazendaId, estruturaId, tipo = tipo.Banco(), data, descricao = descricao.Trim(), custo, proximaRevisao,
            fotoTipo = foto?.Tipo, foto = foto?.Conteudo, usuarioId, envio, quantidade,
        }) == 1;
    }

    /// <summary>
    /// Os lotes ativos que estão agora num pasto, com quantos animais e os suplementos em uso, para o cocho por cabeça.
    /// </summary>
    public async Task<IReadOnlyList<GadoNoCocho>> GadoNosPastosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid AreaId, int Animais, string[] Comendo)>("""
            SELECT ll.area_id, l.quantidade, coalesce(array_agg(s.tipo) FILTER (WHERE s.id IS NOT NULL), '{}')
            FROM lote l
            JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL AND ll.area_id IS NOT NULL
            LEFT JOIN suplemento s ON s.lote_id = l.id AND s.ate IS NULL
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            GROUP BY l.id, ll.area_id, l.quantidade
            """, new { fazendaId });
        return [.. linhas.Select(l => new GadoNoCocho(l.AreaId, l.Animais, [.. l.Comendo.Select(ValoresBanco.DoBanco<TipoSuplemento>)]))];
    }

    /// <summary>As mudanças de pasto em que a estrutura entrou (saindo ou chegando), da mais nova para a mais antiga.</summary>
    public async Task<IReadOnlyList<MudancaDeEstrutura>> MudancasAsync(Guid fazendaId, long estruturaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<MudancaDeEstrutura>("""
            SELECT m.id, m.de_estrutura_id, m.para_estrutura_id, ad.nome AS de_area, ap.nome AS para_area, m.quantidade, m.data, u.nome AS quem
            FROM estrutura_mudanca m
            LEFT JOIN area ad ON ad.id = m.de_area_id
            LEFT JOIN area ap ON ap.id = m.para_area_id
            LEFT JOIN usuario u ON u.id = m.usuario_id
            WHERE m.fazenda_id = @fazendaId AND (m.de_estrutura_id = @estruturaId OR m.para_estrutura_id = @estruturaId)
            ORDER BY m.data DESC, m.id DESC
            """, new { fazendaId, estruturaId })];
    }

    /// <summary>
    /// Leva <paramref name="quantidade"/> do grupo para outro pasto, numa transação, com o grupo travado: juntando com
    /// <paramref name="juntarCom"/> (do mesmo tipo e com as mesmas medidas; o de origem que fica sem nenhum sai da lista)
    /// ou começando um grupo no pasto <paramref name="paraArea"/> com o nome <paramref name="nomeNovo"/> (indo todos, o
    /// próprio grupo muda de pasto e o ponto no mapa, que era do pasto de antes, sai). A mudança fica guardada; o mesmo
    /// envio de novo não faz nada.
    /// </summary>
    public async Task<ResultadoMudanca> MudarAsync(Guid fazendaId, long deId, int quantidade, long? juntarCom, Guid? paraArea, string? nomeNovo,
        DateOnly data, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (envio is not null && await conexao.ExecuteScalarAsync<long?>(
                "SELECT para_estrutura_id FROM estrutura_mudanca WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio }, transacao) is { } jaFeita)
            return new(DesfechoMudanca.JaFeita, jaFeita);
        var origem = await conexao.QuerySingleOrDefaultAsync<(string? Tipo, int Quantidade, Guid? AreaId, decimal? Comprimento, int? Litros)>("""
            SELECT tipo, quantidade, area_id, comprimento_m, litros_cada FROM estrutura
            WHERE id = @deId AND fazenda_id = @fazendaId AND cancelado_em IS NULL FOR UPDATE
            """, new { deId, fazendaId }, transacao);
        if (origem.Tipo is null) return new(DesfechoMudanca.DestinoInvalido);
        if (quantidade < 1 || quantidade > origem.Quantidade) return new(DesfechoMudanca.NaoTemTantos);
        var todos = quantidade == origem.Quantidade;
        long paraId;
        Guid? areaDestino;
        if (juntarCom is { } comId)
        {
            var destino = await conexao.QuerySingleOrDefaultAsync<(long Id, Guid? AreaId)>("""
                SELECT id, area_id FROM estrutura
                WHERE id = @comId AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND id <> @deId AND tipo = @tipo
                  AND tipo IN ('cocho', 'bebedouro', 'porteira', 'colchete', 'outro')
                  AND comprimento_m IS NOT DISTINCT FROM @comprimento AND litros_cada IS NOT DISTINCT FROM @litros
                FOR UPDATE
                """, new { comId, fazendaId, deId, tipo = origem.Tipo, comprimento = origem.Comprimento, litros = origem.Litros }, transacao);
            if (destino.Id == 0) return new(DesfechoMudanca.DestinoInvalido);
            (paraId, areaDestino) = (destino.Id, destino.AreaId);
            await conexao.ExecuteAsync("UPDATE estrutura SET quantidade = quantidade + @quantidade WHERE id = @paraId", new { quantidade, paraId }, transacao);
            await conexao.ExecuteAsync(todos
                ? "UPDATE estrutura SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @deId"
                : "UPDATE estrutura SET quantidade = quantidade - @quantidade WHERE id = @deId", new { quantidade, deId, usuarioId }, transacao);
        }
        else
        {
            if (paraArea is not { } area || string.IsNullOrWhiteSpace(nomeNovo) || !await conexao.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS (SELECT 1 FROM area WHERE id = @area AND fazenda_id = @fazendaId AND ativa)", new { area, fazendaId }, transacao))
                return new(DesfechoMudanca.DestinoInvalido);
            areaDestino = area;
            if (todos)
            {
                paraId = deId;
                await conexao.ExecuteAsync("UPDATE estrutura SET area_id = @area, nome = @nome, ponto = NULL WHERE id = @deId",
                    new { area, nome = nomeNovo.Trim(), deId }, transacao);
            }
            else
            {
                await conexao.ExecuteAsync("UPDATE estrutura SET quantidade = quantidade - @quantidade WHERE id = @deId", new { quantidade, deId }, transacao);
                paraId = await conexao.ExecuteScalarAsync<long>("""
                    INSERT INTO estrutura (fazenda_id, tipo, nome, area_id, usuario_id, quantidade, comprimento_m, litros_cada)
                    SELECT fazenda_id, tipo, @nome, @area, @usuarioId, @quantidade, comprimento_m, litros_cada FROM estrutura WHERE id = @deId
                    RETURNING id
                    """, new { nome = nomeNovo.Trim(), area, usuarioId, quantidade, deId }, transacao);
            }
        }
        await conexao.ExecuteAsync("""
            INSERT INTO estrutura_mudanca (fazenda_id, de_estrutura_id, para_estrutura_id, de_area_id, para_area_id, quantidade, data, usuario_id, envio)
            VALUES (@fazendaId, @deId, @paraId, @deArea, @paraArea, @quantidade, @data, @usuarioId, @envio)
            """, new { fazendaId, deId, paraId, deArea = origem.AreaId, paraArea = areaDestino, quantidade, data, usuarioId, envio }, transacao);
        await transacao.CommitAsync(cancelamento);
        return new(DesfechoMudanca.Feita, paraId);
    }

    /// <summary>Exclui a ocorrência lançada por engano (sai das contas, fica guardada).</summary>
    public async Task<bool> ExcluirOcorrenciaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE ocorrencia_estrutura SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>A foto de uma ocorrência desta fazenda (nula: 404).</summary>
    public async Task<FotoRetorno?> FotoAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<(string? Tipo, byte[]? Conteudo)>(
            "SELECT foto_tipo, foto FROM ocorrencia_estrutura WHERE id = @id AND fazenda_id = @fazendaId", new { id, fazendaId });
        return linha is { Tipo: { } tipo, Conteudo: { } conteudo } ? new FotoRetorno(tipo, conteudo) : null;
    }

    private sealed class LinhaEstrutura
    {
        public long Id { get; init; }
        public string Tipo { get; init; } = "";
        public string Nome { get; init; } = "";
        public Guid? AreaId { get; init; }
        public string? AreaNome { get; init; }
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public int? CapacidadeLitros { get; init; }
        public short? NivelPct { get; init; }
        public DateOnly? NivelEm { get; init; }
        public short? FundoPct { get; init; }
        public int Quantidade { get; init; } = 1;
        public decimal? ComprimentoM { get; init; }
        public int? LitrosCada { get; init; }
        public int? ExtensaoM { get; init; }
    }

    private sealed class LinhaMedicao
    {
        public long Id { get; init; }
        public long EstruturaId { get; init; }
        public short NivelPct { get; init; }
        public DateOnly Data { get; init; }
        public string Metodo { get; init; } = "";
        public string? Quem { get; init; }
    }

    private sealed class LinhaOcorrencia
    {
        public long Id { get; init; }
        public long EstruturaId { get; init; }
        public string Tipo { get; init; } = "";
        public DateOnly Data { get; init; }
        public string Descricao { get; init; } = "";
        public decimal? Custo { get; init; }
        public DateOnly? ProximaRevisao { get; init; }
        public bool TemFoto { get; init; }
        public int? Quantidade { get; init; }
    }
}
