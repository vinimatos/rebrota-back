using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Custos fixos da fazenda e os lotes ativos com o peso (para a divisão pela UA). Lançamento não se apaga:
/// corrige-se, para-se (o que se repete) ou exclui-se (sai das contas e fica guardado), com rastro no banco.
/// </summary>
public sealed class RepositorioCustos(FabricaConexao fabrica)
{
    /// <summary>Os custos que valem (os excluídos ficam de fora), para as contas.</summary>
    public async Task<IReadOnlyList<CustoFixo>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default) =>
        [.. (await LancamentosAsync(fazendaId, cancelamento)).Where(c => !c.Rastro.Excluido).Select(c => c.Custo)];

    /// <summary>Todos os lançamentos, os excluídos também, com quem lançou, corrigiu ou excluiu (do mês mais novo para o mais antigo).</summary>
    public async Task<IReadOnlyList<CustoLancado>> LancamentosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaCusto>(Sql("x.fazenda_id = @fazendaId") + " ORDER BY x.mes DESC, x.id DESC", new { fazendaId }))
            .Select(l => l.ParaDominio())];
    }

    /// <summary>Um lançamento desta fazenda (nulo: não existe ou é de outra fazenda).</summary>
    public async Task<CustoLancado?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaCusto>(Sql("x.fazenda_id = @fazendaId AND x.id = @id"), new { fazendaId, id }))?.ParaDominio();
    }

    /// <summary>Grava o custo. Falso quando o mesmo formulário (<paramref name="envio"/>) já foi gravado: não duplica.</summary>
    public async Task<bool> LancarAsync(Guid fazendaId, CategoriaCusto categoria, string? descricao, decimal valor, DateOnly mes, bool todoMes, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO custo_fixo (fazenda_id, categoria, descricao, valor, mes, todo_mes, usuario_id, envio)
            VALUES (@fazendaId, @categoria, @descricao, @valor, @mes, @todoMes, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, categoria = categoria.Banco(), descricao = Texto(descricao), valor, mes, todoMes, usuarioId, envio }) == 1;
    }

    /// <summary>
    /// Corrige o lançamento no lugar (não cria outro): os totais do mês e a parte dos lotes já saem certos na próxima
    /// leitura. O custo parado continua parado (no mesmo mês, ou no de início se este passou dele); o que deixa de se
    /// repetir perde o "até". Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu.
    /// </summary>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, long id, CategoriaCusto categoria, string? descricao, decimal valor, DateOnly mes,
        bool todoMes, Guid usuarioId, DateTimeOffset? versao = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync($"""
            UPDATE custo_fixo SET categoria = @categoria, descricao = @descricao, valor = @valor, mes = @mes, todo_mes = @todoMes,
                   ate_mes = CASE WHEN @todoMes AND ate_mes IS NOT NULL THEN greatest(ate_mes, @mes) END
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
            """, new { id, fazendaId, categoria = categoria.Banco(), descricao = Texto(descricao), valor, mes, todoMes, versao }, transacao) == 1;
        var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "custo_fixo", fazendaId, id);
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Para o custo que se repete: vale até <paramref name="ateMes"/>. Falso se não é desta fazenda, não se repete, já parou ou foi excluído.</summary>
    public async Task<bool> PararAsync(Guid fazendaId, long id, DateOnly ateMes, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync("""
            UPDATE custo_fixo SET ate_mes = greatest(@ateMes, mes)
            WHERE id = @id AND fazenda_id = @fazendaId AND todo_mes AND ate_mes IS NULL AND cancelado_em IS NULL
            """, new { fazendaId, id, ateMes }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    /// <summary>Exclui o lançamento: sai dos totais e da divisão entre os lotes, mas fica guardado e no rastro.</summary>
    public async Task<bool> ExcluirAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        var feito = await conexao.ExecuteAsync(
            "UPDATE custo_fixo SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
            new { id, fazendaId }, transacao) == 1;
        await transacao.CommitAsync(cancelamento);
        return feito;
    }

    /// <summary>Lotes ativos da fazenda com o peso mais recente (pesagem ou cadastro).</summary>
    public async Task<IReadOnlyList<LoteNoCusto>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LoteNoCusto>("""
            SELECT l.id, l.nome, l.quantidade,
                   CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.peso_medio_kg ELSE l.peso_medio_kg END AS "PesoKg"
            FROM lote l
            LEFT JOIN LATERAL (
              SELECT data, peso_medio_kg FROM pesagem pp
              WHERE pp.lote_id = l.id AND NOT pp.anula AND NOT EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = pp.id)
              ORDER BY data DESC, id DESC LIMIT 1
            ) p ON true
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY lower(l.nome)
            """, new { fazendaId })];
    }

    private static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string Sql(string filtro) => $"""
        SELECT x.id, x.categoria, x.descricao, x.valor, x.mes, x.todo_mes AS "TodoMes", x.ate_mes AS "AteMes", {Rastros.Colunas}
        FROM custo_fixo x {Rastros.Juncoes}
        WHERE {filtro}
        """;

    private sealed class LinhaCusto : LinhaComRastro
    {
        public long Id { get; set; }
        public string Categoria { get; set; } = "";
        public string? Descricao { get; set; }
        public decimal Valor { get; set; }
        public DateOnly Mes { get; set; }
        public bool TodoMes { get; set; }
        public DateOnly? AteMes { get; set; }

        public CustoLancado ParaDominio() =>
            new(new CustoFixo(Id, ValoresBanco.DoBanco<CategoriaCusto>(Categoria), Descricao, Valor, Mes, TodoMes, AteMes), Rastro);
    }
}
