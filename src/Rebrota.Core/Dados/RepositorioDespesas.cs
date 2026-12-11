using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Despesas da fazenda (remédio, diária, conserto...). Como os outros lançamentos: corrige-se ou exclui-se (sai das
/// contas e fica guardada), com o antes e o depois no rastro, e o mesmo formulário enviado duas vezes grava uma só.
/// </summary>
public sealed class RepositorioDespesas(FabricaConexao fabrica)
{
    /// <summary>Todas as despesas, as excluídas também, do dia mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<DespesaLancada>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaDespesa>(Sql("x.fazenda_id = @fazendaId") + " ORDER BY x.data DESC, x.id DESC", new { fazendaId }))
            .Select(l => l.ParaDominio())];
    }

    /// <summary>As despesas que valem (sem as excluídas), para as contas.</summary>
    public async Task<IReadOnlyList<Despesa>> ValendoAsync(Guid fazendaId, CancellationToken cancelamento = default) =>
        [.. (await ListarAsync(fazendaId, cancelamento)).Where(d => !d.Rastro.Excluido).Select(d => d.Despesa)];

    public async Task<DespesaLancada?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaDespesa>(Sql("x.fazenda_id = @fazendaId AND x.id = @id"), new { fazendaId, id }))?.ParaDominio();
    }

    /// <summary>Grava a despesa. Falso quando o mesmo formulário (<paramref name="envio"/>) já foi gravado: não duplica.</summary>
    /// <param name="cicloId">A engorda a que a despesa fica ligada (a compra do gado magro, o frete...).</param>
    /// <param name="estruturaId">A estrutura da manutenção que foi comprada (a ficha mostra a compra lançada).</param>
    /// <param name="melhoriaId">A obra de "Melhorias e obras" de que o gasto foi.</param>
    public async Task<bool> LancarAsync(Guid fazendaId, CategoriaDespesa categoria, string? descricao, decimal valor, DateOnly data, Guid? loteId,
        Guid usuarioId, Guid? envio = null, Guid? cicloId = null, long? estruturaId = null, long? melhoriaId = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO despesa (fazenda_id, categoria, descricao, valor, data, lote_id, usuario_id, envio, ciclo_id, estrutura_id, melhoria_id)
            VALUES (@fazendaId, @categoria, @descricao, @valor, @data, @loteId, @usuarioId, @envio, @cicloId, @estruturaId, @melhoriaId)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, categoria = categoria.Banco(), descricao = Texto(descricao), valor, data, loteId, usuarioId, envio, cicloId, estruturaId, melhoriaId }) == 1;
    }

    /// <summary>A ida à fazenda (categoria deslocamento), com a "foto" da viagem. Falso quando o mesmo formulário já foi gravado.</summary>
    public async Task<bool> LancarViagemAsync(Guid fazendaId, ViagemPronta viagem, DateOnly data, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync($"""
            INSERT INTO despesa (fazenda_id, categoria, descricao, valor, data, usuario_id, envio, {ColunasViagem})
            VALUES (@fazendaId, 'deslocamento', @descricao, @valor, @data, @usuarioId, @envio, {ValoresViagem})
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, ParametrosViagem(viagem, new { fazendaId, data, usuarioId, envio })) == 1;
    }

    /// <summary>Corrige a ida à fazenda no lugar, com a mesma regra de versão das outras despesas.</summary>
    public async Task<ResultadoCorrecao> CorrigirViagemAsync(Guid fazendaId, long id, ViagemPronta viagem, DateOnly data, Guid usuarioId,
        DateTimeOffset? versao, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync($"""
            UPDATE despesa SET descricao = @descricao, valor = @valor, data = @data, ({ColunasViagem}) = ROW({ValoresViagem})
            WHERE id = @id AND fazenda_id = @fazendaId AND categoria = 'deslocamento' AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
            """, ParametrosViagem(viagem, new { id, fazendaId, data, versao }), transacao) == 1;
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "despesa", fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    private const string ColunasViagem = "meio, equipamento_id, trajeto_id, origem, km, so_ida, consumo_km_l, combustivel, preco_litro, desgaste_km, "
        + "pedagio, alimentacao, custo_calculado, valor_declarado";
    private const string ValoresViagem = "@meio, @equipamentoId, @trajetoId, @origem, @km, @soIda, @consumoKmL, @combustivel, @precoLitro, @desgasteKm, "
        + "@pedagio, @alimentacao, @custoCalculado, @valorDeclarado";

    private static DynamicParameters ParametrosViagem(ViagemPronta p, object outros)
    {
        var v = p.Viagem;
        var parametros = new DynamicParameters(outros);
        parametros.AddDynamicParams(new
        {
            descricao = Texto(p.Descricao), valor = p.Valor, meio = v.Meio?.Banco(), equipamentoId = v.EquipamentoId, trajetoId = v.TrajetoId,
            origem = Texto(v.Origem), km = v.Km, soIda = v.Km is null ? (bool?)null : v.SoIda, consumoKmL = v.ConsumoKmL, combustivel = v.Combustivel?.Banco(),
            precoLitro = v.PrecoLitro, desgasteKm = v.DesgasteKm, pedagio = v.Pedagio, alimentacao = v.Alimentacao, custoCalculado = v.CustoCalculado,
            valorDeclarado = v.ValorDeclarado,
        });
        return parametros;
    }

    /// <summary>
    /// Liga uma despesa já lançada à estrutura que ela comprou ("é esta mesma"), sem lançar de novo. Só a que vale e ainda
    /// não tem estrutura; a ligação vai para o rastro. Falso se não ligou.
    /// </summary>
    public async Task<bool> LigarAEstruturaAsync(Guid fazendaId, long id, long estruturaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync("""
            UPDATE despesa SET estrutura_id = @estruturaId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND estrutura_id IS NULL
            """, new { id, fazendaId, estruturaId }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    /// <summary>Corrige no lugar (não cria outra). Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu.</summary>
    /// <param name="obra">A obra do gasto (<c>Id</c> nulo: de nenhuma); sem ele, a obra fica como estava.</param>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, long id, CategoriaDespesa categoria, string? descricao, decimal valor, DateOnly data,
        Guid? loteId, Guid usuarioId, DateTimeOffset? versao = null, Guid? cicloId = null, (long? Id, bool Mudar) obra = default,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync($"""
            UPDATE despesa SET categoria = @categoria, descricao = @descricao, valor = @valor, data = @data, lote_id = @loteId, ciclo_id = @cicloId,
                               melhoria_id = CASE WHEN @mudarObra THEN @melhoriaId ELSE melhoria_id END
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
            """, new { id, fazendaId, categoria = categoria.Banco(), descricao = Texto(descricao), valor, data, loteId, versao, cicloId,
                mudarObra = obra.Mudar, melhoriaId = obra.Id }, transacao) == 1;
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "despesa", fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Exclui: sai das contas e do relatório, mas fica guardada e no rastro.</summary>
    public async Task<bool> ExcluirAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync(
            "UPDATE despesa SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
            new { id, fazendaId }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    /// <summary>Os lotes da fazenda para ligar a despesa (os ativos e, na correção, o que ela já tem, mesmo encerrado).</summary>
    public async Task<IReadOnlyList<(Guid Id, string Nome, bool Ativo)>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<(Guid, string, bool)>(
            "SELECT id, nome, ativo FROM lote WHERE fazenda_id = @fazendaId ORDER BY NOT ativo, lower(nome)", new { fazendaId })];
    }

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string Sql(string filtro) => $"""
        SELECT x.id, x.categoria, x.descricao, x.valor, x.data, x.lote_id AS "LoteId", l.nome AS "LoteNome", x.ciclo_id AS "CicloId", x.estrutura_id AS "EstruturaId",
               x.melhoria_id AS "MelhoriaId", x.meio, x.equipamento_id AS "EquipamentoId", eq.nome AS "EquipamentoNome", x.trajeto_id AS "TrajetoId", x.origem, x.km, x.so_ida AS "SoIda",
               x.consumo_km_l AS "ConsumoKmL", x.combustivel, x.preco_litro AS "PrecoLitro", x.desgaste_km AS "DesgasteKm", x.pedagio, x.alimentacao,
               x.custo_calculado AS "CustoCalculado", x.valor_declarado AS "ValorDeclarado",
               {Rastros.Colunas}
        FROM despesa x {Rastros.Juncoes}
        LEFT JOIN lote l ON l.id = x.lote_id
        LEFT JOIN equipamento eq ON eq.id = x.equipamento_id
        WHERE {filtro}
        """;

    private sealed class LinhaDespesa : LinhaComRastro
    {
        public long Id { get; set; }
        public string Categoria { get; set; } = "";
        public string? Descricao { get; set; }
        public decimal Valor { get; set; }
        public DateOnly Data { get; set; }
        public Guid? LoteId { get; set; }
        public string? LoteNome { get; set; }
        public Guid? CicloId { get; set; }
        public long? EstruturaId { get; set; }
        public long? MelhoriaId { get; set; }
        public string? Meio { get; set; }
        public long? EquipamentoId { get; set; }
        public string? EquipamentoNome { get; set; }
        public long? TrajetoId { get; set; }
        public string? Origem { get; set; }
        public decimal? Km { get; set; }
        public bool? SoIda { get; set; }
        public decimal? ConsumoKmL { get; set; }
        public string? Combustivel { get; set; }
        public decimal? PrecoLitro { get; set; }
        public decimal? DesgasteKm { get; set; }
        public decimal? Pedagio { get; set; }
        public decimal? Alimentacao { get; set; }
        public decimal? CustoCalculado { get; set; }
        public bool? ValorDeclarado { get; set; }

        public DespesaLancada ParaDominio()
        {
            var categoria = ValoresBanco.DoBanco<CategoriaDespesa>(Categoria);
            var viagem = categoria != CategoriaDespesa.Deslocamento ? null : new Viagem(
                Meio is null ? null : ValoresBanco.DoBanco<MeioDaViagem>(Meio), EquipamentoId, EquipamentoNome, TrajetoId, Origem, Km, SoIda ?? false,
                ConsumoKmL, Combustivel is null ? null : ValoresBanco.DoBanco<Dominio.Combustivel>(Combustivel), PrecoLitro, DesgasteKm, Pedagio, Alimentacao,
                CustoCalculado, ValorDeclarado ?? false);
            return new(new Despesa(Id, categoria, Descricao, Valor, Data, LoteId, LoteNome)
                { CicloId = CicloId, EstruturaId = EstruturaId, MelhoriaId = MelhoriaId, Viagem = viagem }, Rastro);
        }
    }
}
