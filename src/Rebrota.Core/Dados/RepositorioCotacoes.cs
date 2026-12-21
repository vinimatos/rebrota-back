using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Cotações da arroba (<c>cotacao_arroba</c>) e as rodadas da busca automática (<c>cotacao_busca</c>). Cotação não se
/// edita nem se apaga: a lançada por engano sai com a exclusão lógica (fica no histórico); a da busca automática não se
/// exclui (a fonte corrige).
/// </summary>
public sealed class RepositorioCotacoes(FabricaConexao fabrica)
{
    private const string Colunas = """
        c.id, c.fazenda_id, c.categoria, c.unidade, c.peso_referencia_kg, c.praca, c.praca_chave, c.uf, c.data, c.preco, c.origem,
        c.fonte, c.url, u.nome AS usuario, c.criado_em, c.cancelado_em
        """;

    private const string Juncoes = "LEFT JOIN usuario u ON u.id = c.usuario_id";

    /// <summary>
    /// As cotações que entram nas contas da fazenda: as públicas e as que ofereceram ao produtor dela (sem fazenda: só as
    /// públicas), sem as excluídas, das mais novas para as mais velhas. Para <see cref="ServicoCotacao.Referencia"/>. A
    /// média de outro estado (<see cref="LeitorAgroDoc"/>, todo dia) fica fora: sem praça escolhida, a conta usa a cotação
    /// mais nova, e ela seria quase sempre essa.
    /// </summary>
    public async Task<IReadOnlyList<Cotacao>> ParaContasAsync(Guid? fazendaId, CategoriaCotacao categoria, UnidadeCotacao unidade,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} FROM cotacao_arroba c {Juncoes}
            WHERE c.cancelado_em IS NULL AND c.categoria = @categoria AND c.unidade = @unidade
              AND (c.fazenda_id IS NULL OR c.fazenda_id = @fazendaId)
              AND (c.fonte <> @mediaDosEstados OR c.uf = (SELECT f.uf FROM fazenda f WHERE f.id = @fazendaId))
            ORDER BY c.data DESC, c.id DESC
            LIMIT 300
            """, new { fazendaId, categoria = categoria.Banco(), unidade = unidade.Banco(), mediaDosEstados = LeitorAgroDoc.Fonte });
        return [.. linhas.Select(l => l.Cotacao())];
    }

    /// <summary>A mais nova de cada praça, categoria e unidade, entre as públicas que valem (área técnica).</summary>
    public async Task<IReadOnlyList<Cotacao>> UltimasPorPracaAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT * FROM (
                SELECT DISTINCT ON (c.uf, c.praca_chave, c.categoria, c.unidade) {Colunas}
                FROM cotacao_arroba c {Juncoes}
                WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL
                ORDER BY c.uf, c.praca_chave, c.categoria, c.unidade, c.data DESC, c.id DESC
            ) x
            ORDER BY x.categoria, x.data DESC, x.praca
            """);
        return [.. linhas.Select(l => l.Cotacao())];
    }

    /// <summary>
    /// Para o produtor: a cotação mais nova de cada praça, por arroba, na categoria, só as públicas da busca automática e
    /// as lançadas à mão (as do documento técnico ficam na área técnica), até <paramref name="hoje"/>. Com a distância em
    /// km do centro da cidade da praça até o centro da fazenda (nula: praça sem ponto ou fazenda sem desenho). A ordem fica
    /// com <see cref="ServicoCotacao.PracasPerto"/>.
    /// </summary>
    public async Task<IReadOnlyList<PrecoNaPraca>> PrecosNasPracasAsync(Guid fazendaId, CategoriaCotacao categoria, DateOnly hoje,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PrecoNaPraca>("""
            SELECT x.praca, x.praca_chave, x.uf, x.data, x.preco,
                   CASE WHEN f.geom IS NOT NULL AND p.geom IS NOT NULL
                        THEN round(ST_Distance(ST_Centroid(f.geom)::geography, p.geom::geography) / 1000)::int END AS distancia_km,
                   x.fonte
            FROM (
                SELECT DISTINCT ON (c.uf, c.praca_chave) c.praca, c.praca_chave, c.uf, c.data, c.preco, c.fonte
                FROM cotacao_arroba c
                WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.origem IN ('automatica', 'manual')
                  AND c.categoria = @categoria AND c.unidade = 'arroba' AND c.data <= @hoje
                ORDER BY c.uf, c.praca_chave, c.data DESC, c.origem, c.id DESC
            ) x
            LEFT JOIN praca_localizacao p ON p.uf = x.uf AND p.praca_chave = x.praca_chave
            LEFT JOIN fazenda f ON f.id = @fazendaId
            """, new { fazendaId, categoria = categoria.Banco(), hoje })];
    }

    /// <summary>
    /// Para o "Mercado do boi": um preço por dia de uma praça, por arroba, na categoria, de <paramref name="desde"/> até
    /// <paramref name="hoje"/>, do dia mais velho para o mais novo. Só as públicas da busca automática e as lançadas à mão
    /// (como na lista das praças); no mesmo dia, a da busca automática vem antes.
    /// </summary>
    public async Task<IReadOnlyList<PrecoDoDia>> HistoricoDaPracaAsync(string uf, string pracaChave, CategoriaCotacao categoria, DateOnly desde,
        DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PrecoDoDia>("""
            SELECT DISTINCT ON (c.data) c.data, c.preco
            FROM cotacao_arroba c
            WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.origem IN ('automatica', 'manual')
              AND c.categoria = @categoria AND c.unidade = 'arroba' AND c.uf = @uf AND c.praca_chave = @pracaChave
              AND c.data BETWEEN @desde AND @hoje
            ORDER BY c.data, c.origem, c.id DESC
            """, new { uf, pracaChave, categoria = categoria.Banco(), desde, hoje })];
    }

    /// <summary>
    /// Para o "Mercado do boi": a média da arroba de cada mês no estado (<c>media_mensal_estado</c>), na categoria, até o
    /// mês de <paramref name="hoje"/>, do mês mais velho para o mais novo.
    /// </summary>
    public async Task<IReadOnlyList<MediaDoMes>> MediasDoEstadoAsync(string uf, CategoriaCotacao categoria, DateOnly hoje,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<MediaDoMes>("""
            SELECT m.ano::int AS ano, m.mes::int AS mes, m.preco, m.fonte
            FROM media_mensal_estado m
            WHERE m.uf = @uf AND m.categoria = @categoria AND (m.ano, m.mes) <= (@ano, @mes)
            ORDER BY m.ano, m.mes
            """, new { uf = uf.Trim().ToUpperInvariant(), categoria = categoria.Banco(), ano = hoje.Year, mes = hoje.Month })];
    }

    /// <summary>
    /// A média de cada mês do boi magro por cabeça no estado, com o mesmo peso de referência (o boi de 12 arrobas custa
    /// outro preço que o de 8), de <paramref name="desde"/> a <paramref name="hoje"/>. Só as públicas (a oferta feita a
    /// uma fazenda é de uma vez, não é o preço do mês).
    /// </summary>
    public async Task<IReadOnlyList<(int Ano, int Mes, decimal Media)>> MagroPorMesAsync(string uf, decimal pesoReferenciaKg, DateOnly desde,
        DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(int Ano, int Mes, decimal Media)>("""
            SELECT extract(year FROM c.data)::int AS ano, extract(month FROM c.data)::int AS mes, round(avg(c.preco), 2) AS media
            FROM cotacao_arroba c
            WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.origem IN ('automatica', 'manual')
              AND c.categoria = 'boi_magro' AND c.unidade = 'cabeca' AND c.uf = @uf AND c.peso_referencia_kg = @pesoReferenciaKg
              AND c.data BETWEEN @desde AND @hoje
            GROUP BY 1, 2
            ORDER BY 1, 2
            """, new { uf, pesoReferenciaKg, desde, hoje });
        return [.. linhas];
    }

    /// <summary>
    /// As praças acompanhadas (<c>praca_monitorada</c>) sem cotação pública do boi gordo, por arroba, há mais de
    /// <paramref name="limiteDias"/> dias contados de <paramref name="hoje"/> (o "hoje" da Bahia, não o do servidor do
    /// banco), as nunca lançadas primeiro e depois das mais atrasadas para as menos. A cotação oferecida a uma fazenda não
    /// conta: não é o preço da praça.
    /// </summary>
    public async Task<IReadOnlyList<PracaSemAtualizacao>> PracasSemAtualizacaoAsync(DateOnly hoje, int limiteDias,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PracaSemAtualizacao>("""
            SELECT m.uf, m.praca_chave, m.praca, u.data AS ultima_cotacao,
                   @hoje - u.data AS dias_sem_atualizar
            FROM praca_monitorada m
            LEFT JOIN LATERAL (
                SELECT c.data
                FROM cotacao_arroba c
                WHERE c.uf = m.uf AND c.praca_chave = m.praca_chave AND c.categoria = 'boi_gordo' AND c.unidade = 'arroba'
                  AND c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.data <= @hoje
                ORDER BY c.data DESC, c.id DESC
                LIMIT 1
            ) u ON true
            WHERE u.data IS NULL OR @hoje - u.data > @limiteDias
            ORDER BY dias_sem_atualizar DESC NULLS FIRST, m.uf, m.praca_chave
            """, new { hoje, limiteDias })];
    }

    /// <summary>
    /// As praças com cotação pública e se já têm ponto no mapa (área técnica: as sem ponto aparecem sem distância ao
    /// produtor). A média de um estado (<see cref="LeitorAgroDoc"/>) não é uma cidade: fica de fora, sem ponto para sempre.
    /// </summary>
    public async Task<IReadOnlyList<PracaNoMapa>> PracasAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PracaNoMapa>("""
            SELECT x.uf, x.praca_chave, x.praca, ST_Y(p.geom) AS latitude, ST_X(p.geom) AS longitude
            FROM (
                SELECT DISTINCT ON (c.uf, c.praca_chave) c.uf, c.praca_chave, c.praca
                FROM cotacao_arroba c
                WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.fonte <> @mediaDosEstados
                ORDER BY c.uf, c.praca_chave, c.data DESC, c.id DESC
            ) x
            LEFT JOIN praca_localizacao p ON p.uf = x.uf AND p.praca_chave = x.praca_chave
            ORDER BY p.geom IS NOT NULL, x.uf, x.praca_chave
            """, new { mediaDosEstados = LeitorAgroDoc.Fonte })];
    }

    /// <summary>Grava (ou corrige) o ponto da praça, com quem fez. O banco recusa ponto fora do Brasil.</summary>
    public async Task GravarPontoDaPracaAsync(string uf, string pracaChave, double latitude, double longitude, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO praca_localizacao (uf, praca_chave, geom, atualizado_por)
            VALUES (@uf, @pracaChave, ST_SetSRID(ST_MakePoint(@longitude, @latitude), 4674), @usuarioId)
            ON CONFLICT (uf, praca_chave) DO UPDATE
              SET geom = EXCLUDED.geom, atualizado_em = now(), atualizado_por = EXCLUDED.atualizado_por
            """, new { uf, pracaChave, latitude, longitude, usuarioId });
    }

    /// <summary>
    /// O histórico, com as excluídas, do dia mais novo para o mais velho. Sem fazenda: as públicas; com fazenda: as que
    /// ofereceram ao produtor dela.
    /// </summary>
    public async Task<Pagina<Cotacao>> HistoricoAsync(Guid? fazendaId, int pagina, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        const string filtro = "c.fazenda_id IS NOT DISTINCT FROM @fazendaId";
        var total = await conexao.ExecuteScalarAsync<int>($"SELECT count(*) FROM cotacao_arroba c WHERE {filtro}", new { fazendaId });
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} FROM cotacao_arroba c {Juncoes}
            WHERE {filtro}
            ORDER BY c.data DESC, c.id DESC
            LIMIT @tamanho OFFSET @deslocamento
            """, new { fazendaId, tamanho = Paginas.Tamanho, deslocamento = Paginas.Deslocamento(pagina) });
        return new Pagina<Cotacao>([.. linhas.Select(l => l.Cotacao())], total, Paginas.Normalizar(pagina), Paginas.Tamanho);
    }

    public async Task<Cotacao?> ObterAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<Linha>($"SELECT {Colunas} FROM cotacao_arroba c {Juncoes} WHERE c.id = @id", new { id }))
            ?.Cotacao();
    }

    /// <summary>
    /// Grava a cotação lançada à mão (com fazenda: o preço que ofereceram ao produtor). Falso quando o mesmo formulário
    /// (<paramref name="envio"/>) já foi gravado: não duplica.
    /// </summary>
    public async Task<bool> LancarAsync(Guid? fazendaId, CategoriaCotacao categoria, UnidadeCotacao unidade, decimal? pesoReferenciaKg, string praca,
        string uf, DateOnly data, decimal preco, string fonte, string? url, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO cotacao_arroba (fazenda_id, categoria, unidade, peso_referencia_kg, praca, praca_chave, uf, data, preco, origem, fonte, url,
                                        usuario_id, envio)
            VALUES (@fazendaId, @categoria, @unidade, @peso, @praca, @chave, @uf, @data, @preco, 'manual', @fonte, @url, @usuarioId, @envio)
            ON CONFLICT (usuario_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new
        {
            fazendaId,
            categoria = categoria.Banco(),
            unidade = unidade.Banco(),
            peso = unidade == UnidadeCotacao.Cabeca ? pesoReferenciaKg : null,
            praca = praca.Trim(),
            chave = ServicoCotacao.ChavePraca(praca),
            uf = uf.Trim().ToUpperInvariant(),
            data,
            preco,
            fonte = fonte.Trim(),
            url = string.IsNullOrWhiteSpace(url) ? null : url.Trim(),
            usuarioId,
            envio,
        }) == 1;
    }

    /// <summary>
    /// "Lançar o dia": várias praças do mesmo dia e da mesma fonte, numa transação só (ou todas, ou nenhuma). Cada praça
    /// tem o seu código de envio: o reenvio do formulário não grava de novo. Devolve quantas foram gravadas agora.
    /// </summary>
    public Task<int> LancarDiaAsync(CategoriaCotacao categoria, DateOnly data, string fonte, string? url, IReadOnlyList<CotacaoDoDia> cotacoes,
        Guid usuarioId, CancellationToken cancelamento = default) =>
        LancarVariasAsync(categoria, fonte, url, [.. cotacoes.Select(c => new CotacaoDoArquivo(data, c.Praca, c.Uf, c.Preco, c.Envio))], usuarioId,
            cancelamento);

    /// <summary>
    /// Várias cotações públicas por arroba numa transação só, como lançamento à mão de quem mandou, cada uma no seu dia
    /// ("Lançar o dia" e o arquivo de cotações, <see cref="ArquivoDeCotacoes"/>). A que já foi gravada com o mesmo código
    /// de envio fica como está: o reenvio (do formulário ou do mesmo arquivo) não duplica. Devolve quantas foram gravadas.
    /// </summary>
    public async Task<int> LancarVariasAsync(CategoriaCotacao categoria, string fonte, string? url, IReadOnlyList<CotacaoDoArquivo> cotacoes, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var gravadas = 0;
        foreach (var c in cotacoes)
            gravadas += await conexao.ExecuteAsync("""
                INSERT INTO cotacao_arroba (fazenda_id, categoria, unidade, peso_referencia_kg, praca, praca_chave, uf, data, preco, origem, fonte, url,
                                            usuario_id, envio)
                VALUES (NULL, @categoria, 'arroba', NULL, @praca, @chave, @uf, @data, @preco, 'manual', @fonte, @url, @usuarioId, @envio)
                ON CONFLICT (usuario_id, envio) WHERE envio IS NOT NULL DO NOTHING
                """, new
            {
                categoria = categoria.Banco(),
                praca = c.Praca,
                chave = ServicoCotacao.ChavePraca(c.Praca),
                uf = c.Uf,
                data = c.Data,
                preco = c.Preco,
                fonte = fonte.Trim(),
                url = string.IsNullOrWhiteSpace(url) ? null : url.Trim(),
                usuarioId,
                envio = c.Envio,
            }, transacao);
        await transacao.CommitAsync(cancelamento);
        return gravadas;
    }

    /// <summary>As cotações públicas da categoria, por arroba, de <paramref name="de"/> a <paramref name="ate"/>, sem as excluídas.</summary>
    public async Task<IReadOnlyList<Cotacao>> PublicasNoPeriodoAsync(CategoriaCotacao categoria, DateOnly de, DateOnly ate,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} FROM cotacao_arroba c {Juncoes}
            WHERE c.fazenda_id IS NULL AND c.cancelado_em IS NULL AND c.categoria = @categoria AND c.unidade = 'arroba'
              AND c.data BETWEEN @de AND @ate
            ORDER BY c.data, c.id
            """, new { categoria = categoria.Banco(), de, ate });
        return [.. linhas.Select(l => l.Cotacao())];
    }

    /// <summary>
    /// Exclui a cotação lançada por engano: sai das contas e fica no histórico. Falso se não existe, é de outra fazenda
    /// (sem fazenda: só as públicas), já foi excluída ou veio da busca automática.
    /// </summary>
    public async Task<bool> ExcluirAsync(long id, Guid? fazendaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE cotacao_arroba SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id IS NOT DISTINCT FROM @fazendaId AND cancelado_em IS NULL AND origem <> 'automatica'
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>
    /// Grava as cotações lidas pela busca automática. A que já está gravada (mesma fonte, praça, categoria, unidade e dia)
    /// fica como está. Devolve quantas eram novas.
    /// </summary>
    public async Task<int> GravarAutomaticasAsync(IReadOnlyList<CotacaoLida> lidas, string fonte, string? url, CancellationToken cancelamento = default)
    {
        if (lidas.Count == 0) return 0;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO cotacao_arroba (categoria, unidade, praca, praca_chave, uf, data, preco, origem, fonte, url)
            SELECT l.categoria, l.unidade, l.praca, l.chave, l.uf, l.data, l.preco, 'automatica', @fonte, @url
            FROM unnest(@categorias, @unidades, @pracas, @chaves, @ufs, @datas, @precos) AS l (categoria, unidade, praca, chave, uf, data, preco)
            ON CONFLICT (fonte, uf, praca_chave, categoria, unidade, data) WHERE origem = 'automatica' DO NOTHING
            """, new
        {
            fonte,
            url,
            categorias = lidas.Select(l => l.Categoria.Banco()).ToArray(),
            unidades = lidas.Select(l => l.Unidade.Banco()).ToArray(),
            pracas = lidas.Select(l => l.Praca.Trim()).ToArray(),
            chaves = lidas.Select(l => ServicoCotacao.ChavePraca(l.Praca)).ToArray(),
            ufs = lidas.Select(l => l.Uf.Trim().ToUpperInvariant()).ToArray(),
            datas = lidas.Select(l => l.Data).ToArray(),
            precos = lidas.Select(l => l.Preco).ToArray(),
        });
    }

    /// <summary>O dia da cotação automática mais nova já gravada da fonte (nulo: nenhuma ainda).</summary>
    public async Task<DateOnly?> UltimaAutomaticaAsync(string fonte, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<DateOnly?>(
            "SELECT max(data) FROM cotacao_arroba WHERE origem = 'automatica' AND fonte = @fonte", new { fonte });
    }

    // Buscas automáticas ----------------------------------------------------------------------------------------------

    /// <summary>Rodada "executando" há mais que isso parou no meio (o sistema reiniciou): vira "fora do ar".</summary>
    public static readonly TimeSpan BuscaPresa = TimeSpan.FromHours(1);

    public const string MotivoBuscaPresa = "a busca parou no meio (o sistema reiniciou)";

    /// <summary>
    /// Abre uma rodada da busca. Antes, a rodada presa vira "fora do ar". Nulo quando outra rodada da mesma fonte ainda
    /// está executando (não roda duas ao mesmo tempo).
    /// </summary>
    public async Task<long?> IniciarBuscaAsync(string fonte, DateOnly desde, DateOnly ate, Guid? usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        // Uma rodada por vez: a trava vale até o fim da transação
        await conexao.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext('cotacao_busca:' || @fonte))", new { fonte }, transacao);
        await conexao.ExecuteAsync("""
            UPDATE cotacao_busca SET status = 'fora_do_ar', fim = now(), mensagem = @motivo
            WHERE fonte = @fonte AND status = 'executando' AND inicio < now() - @presa
            """, new { fonte, motivo = MotivoBuscaPresa, presa = BuscaPresa }, transacao);
        var ocupada = await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM cotacao_busca WHERE fonte = @fonte AND status = 'executando')", new { fonte }, transacao);
        long? id = ocupada ? null : await conexao.ExecuteScalarAsync<long>("""
            INSERT INTO cotacao_busca (fonte, desde, ate, status, usuario_id) VALUES (@fonte, @desde, @ate, 'executando', @usuarioId) RETURNING id
            """, new { fonte, desde, ate, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>Fecha a rodada: concluída (sem <paramref name="motivo"/>) ou "fora do ar" com o motivo.</summary>
    public async Task FecharBuscaAsync(long id, int lidas, int novas, DateOnly? ultimaData, string? motivo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE cotacao_busca SET status = @status, fim = now(), lidas = @lidas, novas = @novas, ultima_data = @ultimaData, mensagem = @motivo
            WHERE id = @id AND status = 'executando'
            """, new
        {
            id,
            status = (motivo is null ? StatusBuscaCotacao.Concluida : StatusBuscaCotacao.ForaDoAr).Banco(),
            lidas,
            novas,
            ultimaData,
            motivo = motivo is { Length: > 1000 } ? motivo[..1000] : motivo,
        });
    }

    /// <summary>As rodadas mais novas da fonte.</summary>
    public async Task<IReadOnlyList<BuscaCotacao>> BuscasAsync(string fonte, int quantas = 20, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaBusca>("""
            SELECT b.id, b.fonte, b.inicio, b.fim, b.desde, b.ate, b.status, b.lidas, b.novas, b.ultima_data, b.mensagem, u.nome AS usuario
            FROM cotacao_busca b LEFT JOIN usuario u ON u.id = b.usuario_id
            WHERE b.fonte = @fonte
            ORDER BY b.inicio DESC, b.id DESC
            LIMIT @quantas
            """, new { fonte, quantas });
        return [.. linhas.Select(l => l.Busca())];
    }

    private sealed class Linha
    {
        public long Id { get; init; }
        public Guid? FazendaId { get; init; }
        public string Categoria { get; init; } = "";
        public string Unidade { get; init; } = "";
        public decimal? PesoReferenciaKg { get; init; }
        public string Praca { get; init; } = "";
        public string PracaChave { get; init; } = "";
        public string Uf { get; init; } = "";
        public DateOnly Data { get; init; }
        public decimal Preco { get; init; }
        public string Origem { get; init; } = "";
        public string Fonte { get; init; } = "";
        public string? Url { get; init; }
        public string? Usuario { get; init; }
        public DateTimeOffset CriadoEm { get; init; }
        public DateTimeOffset? CanceladoEm { get; init; }

        public Cotacao Cotacao() => new(Id, FazendaId, ValoresBanco.DoBanco<CategoriaCotacao>(Categoria), ValoresBanco.DoBanco<UnidadeCotacao>(Unidade),
            PesoReferenciaKg, Praca, PracaChave, Uf.Trim(), Data, Preco, ValoresBanco.DoBanco<OrigemCotacao>(Origem), Fonte, Url, Usuario, CriadoEm,
            CanceladoEm);
    }

    private sealed class LinhaBusca
    {
        public long Id { get; init; }
        public string Fonte { get; init; } = "";
        public DateTimeOffset Inicio { get; init; }
        public DateTimeOffset? Fim { get; init; }
        public DateOnly Desde { get; init; }
        public DateOnly Ate { get; init; }
        public string Status { get; init; } = "";
        public int Lidas { get; init; }
        public int Novas { get; init; }
        public DateOnly? UltimaData { get; init; }
        public string? Mensagem { get; init; }
        public string? Usuario { get; init; }

        public BuscaCotacao Busca() => new(Id, Fonte, Inicio, Fim, Desde, Ate, ValoresBanco.DoBanco<StatusBuscaCotacao>(Status), Lidas, Novas,
            UltimaData, Mensagem, Usuario);
    }
}
