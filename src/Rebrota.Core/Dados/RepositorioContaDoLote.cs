using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>O que aconteceu ao salvar a conta do lote.</summary>
public enum ResultadoConta { Gravada, Corrigida, JaRegistrada, AlteradaPorOutro, NaoEncontrado }

/// <summary>Os campos da conta do lote, como vêm do formulário (já validados).</summary>
public sealed record DadosDaConta(decimal ValorCompra, int AnimaisCompra, decimal PesoEntradaKg, DateOnly DataEntrada, decimal? MetaRecriaArrobas,
    decimal MetaVendaArrobas, decimal? GanhoRecria, decimal? GanhoEngorda, decimal? Suplemento, decimal? CustoMesCabeca);

/// <summary>
/// A compra e as metas de cada lote (<c>lote_conta</c>, 0080). Uma por lote; corrige-se no lugar, com rastro no banco, e
/// não se apaga.
/// </summary>
public sealed class RepositorioContaDoLote(FabricaConexao fabrica)
{
    /// <summary>A conta do lote, com o rastro (nula: o produtor ainda não informou a compra).</summary>
    public async Task<ContaLancada?> DoLoteAsync(Guid fazendaId, Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaConta>(Sql("x.fazenda_id = @fazendaId AND x.lote_id = @loteId"), new { fazendaId, loteId }))
            ?.ParaDominio();
    }

    /// <summary>As contas dos lotes da fazenda (lote → conta).</summary>
    public async Task<IReadOnlyDictionary<Guid, ContaDoLote>> DaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QueryAsync<LinhaConta>(Sql("x.fazenda_id = @fazendaId"), new { fazendaId }))
            .Select(l => l.ParaDominio().Conta).ToDictionary(c => c.LoteId);
    }

    /// <summary>
    /// Grava a conta do lote: a primeira vez cria (o mesmo <paramref name="envio"/> não grava duas vezes); depois corrige no
    /// lugar, e com <paramref name="versao"/> recusa se outra pessoa corrigiu depois que o formulário abriu.
    /// </summary>
    public async Task<ResultadoConta> SalvarAsync(Guid fazendaId, Guid loteId, DadosDaConta d, Guid usuarioId, Guid? envio, DateTimeOffset? versao,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        // O lote travado: duas pessoas salvando a primeira conta ao mesmo tempo não brigam no índice único
        if (await conexao.ExecuteScalarAsync<int?>("SELECT 1 FROM lote WHERE id = @loteId AND fazenda_id = @fazendaId FOR UPDATE",
                new { loteId, fazendaId }, transacao) is null)
            return ResultadoConta.NaoEncontrado;
        var parametros = new
        {
            fazendaId, loteId, d.ValorCompra, d.AnimaisCompra, d.PesoEntradaKg, d.DataEntrada, d.MetaRecriaArrobas, d.MetaVendaArrobas,
            d.GanhoRecria, d.GanhoEngorda, d.Suplemento, d.CustoMesCabeca, usuarioId, envio, versao,
        };
        if (envio is not null && await conexao.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM lote_conta WHERE fazenda_id = @fazendaId AND envio = @envio)", parametros, transacao))
            return ResultadoConta.JaRegistrada;

        var existe = await conexao.ExecuteScalarAsync<long?>(
            "SELECT id FROM lote_conta WHERE lote_id = @loteId AND cancelado_em IS NULL", parametros, transacao);
        ResultadoConta resultado;
        if (existe is null)
        {
            await conexao.ExecuteAsync("""
                INSERT INTO lote_conta (fazenda_id, lote_id, valor_compra, animais_compra, peso_entrada_kg, data_entrada, meta_recria_arrobas,
                                        meta_venda_arrobas, ganho_recria_kg_dia, ganho_engorda_kg_dia, suplemento, custo_mes_cabeca, usuario_id, envio)
                VALUES (@fazendaId, @loteId, @ValorCompra, @AnimaisCompra, @PesoEntradaKg, @DataEntrada, @MetaRecriaArrobas,
                        @MetaVendaArrobas, @GanhoRecria, @GanhoEngorda, @Suplemento, @CustoMesCabeca, @usuarioId, @envio)
                """, parametros, transacao);
            resultado = ResultadoConta.Gravada;
        }
        else
        {
            await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
            var feito = await conexao.ExecuteAsync($"""
                UPDATE lote_conta SET valor_compra = @ValorCompra, animais_compra = @AnimaisCompra, peso_entrada_kg = @PesoEntradaKg,
                       data_entrada = @DataEntrada, meta_recria_arrobas = @MetaRecriaArrobas, meta_venda_arrobas = @MetaVendaArrobas,
                       ganho_recria_kg_dia = @GanhoRecria, ganho_engorda_kg_dia = @GanhoEngorda, suplemento = @Suplemento,
                       custo_mes_cabeca = @CustoMesCabeca
                WHERE lote_id = @loteId AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
                """, parametros, transacao) == 1;
            resultado = feito ? ResultadoConta.Corrigida : ResultadoConta.AlteradaPorOutro;
        }
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    private static string Sql(string filtro) => $"""
        SELECT x.id, x.lote_id AS "LoteId", x.valor_compra AS "ValorCompra", x.animais_compra AS "AnimaisCompra", x.peso_entrada_kg AS "PesoEntradaKg",
               x.data_entrada AS "DataEntrada", x.meta_recria_arrobas AS "MetaRecriaArrobas", x.meta_venda_arrobas AS "MetaVendaArrobas",
               x.ganho_recria_kg_dia AS "GanhoRecria", x.ganho_engorda_kg_dia AS "GanhoEngorda", x.suplemento AS "Suplemento",
               x.custo_mes_cabeca AS "CustoMesCabeca", {Rastros.Colunas}
        FROM lote_conta x {Rastros.Juncoes}
        WHERE {filtro} AND x.cancelado_em IS NULL
        """;

    private sealed class LinhaConta : LinhaComRastro
    {
        public long Id { get; set; }
        public Guid LoteId { get; set; }
        public decimal ValorCompra { get; set; }
        public int AnimaisCompra { get; set; }
        public decimal PesoEntradaKg { get; set; }
        public DateOnly DataEntrada { get; set; }
        public decimal? MetaRecriaArrobas { get; set; }
        public decimal MetaVendaArrobas { get; set; }
        public decimal? GanhoRecria { get; set; }
        public decimal? GanhoEngorda { get; set; }
        public decimal? Suplemento { get; set; }
        public decimal? CustoMesCabeca { get; set; }

        public ContaLancada ParaDominio() => new(new ContaDoLote(Id, LoteId, ValorCompra, AnimaisCompra, PesoEntradaKg, DataEntrada, MetaRecriaArrobas,
            MetaVendaArrobas, GanhoRecria, GanhoEngorda, Suplemento, CustoMesCabeca), Rastro);
    }
}
