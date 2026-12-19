using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Compras, contagens e saídas de ração da fazenda, e o que os lotes comem (para a baixa estimada do estoque).
/// Lançamento não se apaga: corrige-se ou exclui-se (sai das contas e fica guardado); o banco grava o antes e o
/// depois no rastro (<see cref="RepositorioAlteracoes"/>).
/// </summary>
public sealed class RepositorioEstoque(FabricaConexao fabrica)
{
    /// <summary>As compras que valem (as excluídas ficam de fora), da mais antiga para a mais nova.</summary>
    public async Task<IReadOnlyList<CompraRacao>> ComprasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(long Id, string Tipo, string? Nome, decimal Kg, decimal Valor, DateOnly Data, decimal? KgSaco, DateOnly? VenceEm)>("""
            SELECT id, tipo, nome, kg, valor, data, kg_saco, vence_em FROM racao_compra
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY data, id
            """, new { fazendaId }))
            .Select(c => new CompraRacao(c.Id, new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(c.Tipo), c.Nome), c.Kg, c.Valor, c.Data, c.KgSaco,
                c.VenceEm))];
    }

    public async Task<IReadOnlyList<ContagemRacao>> ContagensAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(long Id, string Tipo, string? Nome, decimal Kg, DateOnly Data)>(
            "SELECT id, tipo, nome, kg, data FROM racao_contagem WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY data, id",
            new { fazendaId }))
            .Select(c => new ContagemRacao(c.Id, new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(c.Tipo), c.Nome), c.Kg, c.Data))];
    }

    public async Task<IReadOnlyList<SaidaRacao>> SaidasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(long Id, string Tipo, string? Nome, decimal Kg, DateOnly Data)>(
            "SELECT id, tipo, nome, kg, data FROM racao_saida WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY data, id",
            new { fazendaId }))
            .Select(c => new SaidaRacao(c.Id, new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(c.Tipo), c.Nome), c.Kg, c.Data))];
    }

    /// <summary>Os estoques mínimos valendo (um por produto).</summary>
    public async Task<IReadOnlyList<MinimoRacao>> MinimosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(long Id, string Tipo, string? Nome, decimal Kg)>(
            "SELECT id, tipo, nome, kg FROM racao_minimo WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL ORDER BY id",
            new { fazendaId }))
            .Select(m => new MinimoRacao(m.Id, new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(m.Tipo), m.Nome), m.Kg))];
    }

    /// <summary>Define o estoque mínimo do produto: muda o que vale no lugar ou cria o primeiro.</summary>
    public async Task DefinirMinimoAsync(Guid fazendaId, ProdutoRacao produto, decimal kg, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var parametros = new { fazendaId, tipo = produto.Tipo.Banco(), nome = string.IsNullOrWhiteSpace(produto.Nome) ? null : produto.Nome.Trim(), kg, usuarioId };
        // A trava evita que dois envios ao mesmo tempo criem dois mínimos (o índice único recusaria o segundo)
        await conexao.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtext('racao_minimo:' || @fazendaId::text))", parametros, transacao);
        var mudou = await conexao.ExecuteAsync("""
            UPDATE racao_minimo SET kg = @kg, atualizado_em = now(), atualizado_por = @usuarioId
            WHERE fazenda_id = @fazendaId AND tipo = @tipo AND lower(btrim(coalesce(nome, ''))) = lower(btrim(coalesce(@nome, ''))) AND cancelado_em IS NULL
            """, parametros, transacao);
        if (mudou == 0)
            await conexao.ExecuteAsync("""
                INSERT INTO racao_minimo (fazenda_id, tipo, nome, kg, usuario_id) VALUES (@fazendaId, @tipo, @nome, @kg, @usuarioId)
                """, parametros, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>Tira o estoque mínimo do produto (fica guardado com cancelado_em). Falso se não havia.</summary>
    public async Task<bool> TirarMinimoAsync(Guid fazendaId, ProdutoRacao produto, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE racao_minimo SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE fazenda_id = @fazendaId AND tipo = @tipo AND lower(btrim(coalesce(nome, ''))) = lower(btrim(coalesce(@nome, ''))) AND cancelado_em IS NULL
            """, new { fazendaId, tipo = produto.Tipo.Banco(), nome = produto.Nome, usuarioId }) > 0;
    }

    /// <summary>
    /// Todo o "O que ele come" dos lotes da fazenda (os corrigidos ficam de fora). O informado por animal sai do estoque
    /// com os animais que o lote tinha em cada dia: o registro vem dividido nos períodos do histórico do lote (venda de
    /// parte, morte, edição), e o último pedaço tem os animais de hoje (<see cref="ServicoEstoque.PeloTamanhoDoLote"/>). O
    /// informado pelo lote todo ("1 saco por dia") sai sempre igual, mesmo que o lote mude de tamanho: o kg por animal é o
    /// total do lote dividido pelos animais de hoje, num registro só.
    /// </summary>
    public async Task<IReadOnlyList<ConsumoRacao>> ConsumosAsync(Guid fazendaId, DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(string Tipo, string? Nome, decimal Kg, bool PeloLote, int Animais, DateOnly Desde, DateOnly? Ate, Guid LoteId,
            long Id)>("""
            SELECT s.tipo, s.nome,
                   CASE WHEN s.kg_dia_lote IS NOT NULL AND l.quantidade > 0 THEN s.kg_dia_lote / l.quantidade ELSE s.kg_dia_por_animal END,
                   s.kg_dia_lote IS NOT NULL AND l.quantidade > 0, l.quantidade, s.desde,
                   coalesce(s.ate, CASE WHEN NOT l.ativo THEN l.encerrado_em::date END), s.lote_id, s.id
            FROM suplemento s JOIN lote l ON l.id = s.lote_id
            WHERE l.fazenda_id = @fazendaId AND (s.ate IS NULL OR s.ate > s.desde)
            """, new { fazendaId });
        // O histórico do tamanho dos lotes: a edição grava "1.200" (com o ponto do milhar); a morte e a venda, "1200"
        var historico = (await conexao.QueryAsync<(Guid LoteId, DateOnly Data, string Antes, string Depois)>("""
            SELECT a.lote_id, a.data, a.antes, a.depois
            FROM lote_alteracao a JOIN lote l ON l.id = a.lote_id
            WHERE l.fazenda_id = @fazendaId AND a.campo = 'quantidade'
            ORDER BY a.lote_id, a.data, a.id
            """, new { fazendaId }))
            .Select(a => (a.LoteId, Mudanca: Animais(a.Antes) is { } antes && Animais(a.Depois) is { } depois ? new MudancaDeTamanho(a.Data, antes, depois) : null))
            .Where(a => a.Mudanca is not null)
            .GroupBy(a => a.LoteId).ToDictionary(g => g.Key, g => (IReadOnlyList<MudancaDeTamanho>)[.. g.Select(a => a.Mudanca!)]);
        return [.. linhas.SelectMany(c =>
        {
            var consumo = new ConsumoRacao(new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(c.Tipo), c.Nome), c.Kg, c.Animais, c.Desde, c.Ate, c.LoteId, c.Id);
            return c.PeloLote || !historico.TryGetValue(c.LoteId, out var mudancas)
                ? [consumo]
                : ServicoEstoque.PeloTamanhoDoLote(consumo, c.Animais, mudancas, hoje);
        })];
    }

    /// <summary>Os animais do histórico do lote, com ou sem o ponto do milhar (nulo: texto sem número).</summary>
    private static int? Animais(string texto) =>
        int.TryParse(new string([.. texto.Where(char.IsAsciiDigit)]), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
            out var n) ? n : null;

    /// <summary>
    /// Todos os lançamentos (compras, contagens e saídas, os excluídos também), do dia mais novo para o mais antigo,
    /// com quem lançou, corrigiu ou excluiu.
    /// </summary>
    public async Task<IReadOnlyList<MovimentoEstoque>> MovimentosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaMovimento>(SqlMovimentos("x.fazenda_id = @fazendaId") + " ORDER BY data DESC, \"CriadoEm\" DESC, id DESC",
            new { fazendaId });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    /// <summary>Um lançamento desta fazenda (nulo: não existe ou é de outra fazenda).</summary>
    public async Task<MovimentoEstoque?> ObterAsync(Guid fazendaId, TipoMovimento tipo, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaMovimento>(
            SqlMovimentos("x.fazenda_id = @fazendaId AND x.id = @id", tipo), new { fazendaId, id });
        return linha?.ParaDominio();
    }

    /// <summary>
    /// Grava a compra. Falso quando o mesmo formulário (<paramref name="envio"/>) já foi gravado: não duplica.
    /// <paramref name="detalhes"/>: o peso do saco, quando chegou em sacos (<paramref name="kg"/> é o total), e a validade.
    /// </summary>
    public async Task<bool> RegistrarCompraAsync(Guid fazendaId, ProdutoRacao produto, decimal kg, decimal valor, DateOnly data, Guid usuarioId,
        Guid? envio = null, DetalhesDaCompra? detalhes = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO racao_compra (fazenda_id, tipo, nome, kg, valor, data, usuario_id, envio, kg_saco, vence_em)
            VALUES (@fazendaId, @tipo, @nome, @kg, @valor, @data, @usuarioId, @envio, @kgSaco, @venceEm)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, tipo = produto.Tipo.Banco(), nome = Nome(produto), kg, valor, data, usuarioId, envio, detalhes?.KgSaco,
                detalhes?.VenceEm }) == 1;
    }

    public async Task<bool> RegistrarContagemAsync(Guid fazendaId, ProdutoRacao produto, decimal kg, DateOnly data, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO racao_contagem (fazenda_id, tipo, nome, kg, data, usuario_id, envio)
            VALUES (@fazendaId, @tipo, @nome, @kg, @data, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, tipo = produto.Tipo.Banco(), nome = Nome(produto), kg, data, usuarioId, envio }) == 1;
    }

    public async Task<bool> RegistrarSaidaAsync(Guid fazendaId, ProdutoRacao produto, decimal kg, MotivoSaida motivo, string? descricao, DateOnly data,
        Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO racao_saida (fazenda_id, tipo, nome, kg, motivo, descricao, data, usuario_id, envio)
            VALUES (@fazendaId, @tipo, @nome, @kg, @motivo, @descricao, @data, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, tipo = produto.Tipo.Banco(), nome = Nome(produto), kg, motivo = motivo.Banco(), descricao = Texto(descricao), data,
                usuarioId, envio }) == 1;
    }

    /// <summary>
    /// Corrige um lançamento no lugar (sem criar outro): o saldo é conta, então a próxima leitura já sai certa. O
    /// banco guarda o antes e o depois. Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o
    /// formulário abriu. <paramref name="valor"/> e <paramref name="detalhes"/> só
    /// valem na compra; <paramref name="motivo"/> e <paramref name="descricao"/>, só na saída.
    /// </summary>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, TipoMovimento tipo, long id, ProdutoRacao produto, decimal kg, decimal? valor,
        MotivoSaida? motivo, string? descricao, DateOnly data, Guid usuarioId, DateTimeOffset? versao = null, DetalhesDaCompra? detalhes = null,
        CancellationToken cancelamento = default)
    {
        var sql = tipo switch
        {
            TipoMovimento.Compra =>
                "UPDATE racao_compra SET tipo = @tipo, nome = @nome, kg = @kg, valor = @valor, data = @data, kg_saco = @kgSaco, vence_em = @venceEm",
            TipoMovimento.Contagem => "UPDATE racao_contagem SET tipo = @tipo, nome = @nome, kg = @kg, data = @data",
            _ => "UPDATE racao_saida SET tipo = @tipo, nome = @nome, kg = @kg, motivo = @motivo, descricao = @descricao, data = @data",
        } + $" WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}";
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync(sql, new
        {
            id, fazendaId, tipo = produto.Tipo.Banco(), nome = Nome(produto), kg, valor = valor ?? 0, motivo = motivo?.Banco(),
            descricao = Texto(descricao), data, versao, detalhes?.KgSaco, detalhes?.VenceEm,
        }, transacao) == 1;
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, Tabela(tipo), fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Exclui o lançamento: sai das contas, mas fica guardado e no rastro. Falso se não é desta fazenda ou já foi excluído.</summary>
    public async Task<bool> ExcluirAsync(Guid fazendaId, TipoMovimento tipo, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync(
            $"UPDATE {Tabela(tipo)} SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
            new { id, fazendaId }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    private static string Tabela(TipoMovimento tipo) => tipo.Registro().Banco();

    private static string? Nome(ProdutoRacao produto) => Texto(produto.Nome);

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>As três tabelas numa lista só, com o rastro; <paramref name="so"/> lê uma tabela só.</summary>
    private static string SqlMovimentos(string filtro, TipoMovimento? so = null)
    {
        string Parte(TipoMovimento tipo, string valor, string motivo, string descricao, string kgSaco = "NULL::numeric", string venceEm = "NULL::date") => $"""
            SELECT '{tipo.Banco()}' AS "Movimento", x.id, x.tipo, x.nome, x.kg, {valor} AS valor, {motivo} AS motivo, {descricao} AS descricao, x.data,
                   {kgSaco} AS kg_saco, {venceEm} AS vence_em, {Rastros.Colunas}
            FROM {Tabela(tipo)} x {Rastros.Juncoes}
            WHERE {filtro}
            """;
        var partes = new[]
        {
            (TipoMovimento.Compra, Parte(TipoMovimento.Compra, "x.valor", "NULL::text", "NULL::text", "x.kg_saco", "x.vence_em")),
            (TipoMovimento.Contagem, Parte(TipoMovimento.Contagem, "NULL::numeric", "NULL::text", "NULL::text")),
            (TipoMovimento.Saida, Parte(TipoMovimento.Saida, "NULL::numeric", "x.motivo", "x.descricao")),
        };
        return "SELECT * FROM (" + string.Join("\nUNION ALL\n", partes.Where(p => so is null || p.Item1 == so).Select(p => p.Item2)) + ") m";
    }

    private sealed class LinhaMovimento : LinhaComRastro
    {
        public string Movimento { get; set; } = "";
        public long Id { get; set; }
        public string Tipo { get; set; } = "";
        public string? Nome { get; set; }
        public decimal Kg { get; set; }
        public decimal? Valor { get; set; }
        public string? Motivo { get; set; }
        public string? Descricao { get; set; }
        public DateOnly Data { get; set; }
        public decimal? KgSaco { get; set; }
        public DateOnly? VenceEm { get; set; }

        public MovimentoEstoque ParaDominio() => new(ValoresBanco.DoBanco<TipoMovimento>(Movimento), Id,
            new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(Tipo), Nome), Kg, Valor,
            Motivo is null ? null : ValoresBanco.DoBanco<MotivoSaida>(Motivo), Descricao, Data, Rastro, KgSaco, VenceEm);
    }
}
