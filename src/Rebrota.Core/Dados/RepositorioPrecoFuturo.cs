using Dapper;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// O boi gordo na bolsa (<c>preco_futuro</c>): o ajuste de cada mês de entrega em cada pregão, lido no Boletim Diário da
/// B3 (<see cref="BuscaDoBoiNaBolsa"/>). O Rebrota guarda o histórico (o boletim só mostra uns 21 pregões).
/// </summary>
public sealed class RepositorioPrecoFuturo(FabricaConexao fabrica)
{
    private const string Produto = "boi_gordo";

    /// <summary>Os (mês de entrega, pregão) já gravados desde <paramref name="desde"/>, para a busca não pedir de novo.</summary>
    public async Task<HashSet<(DateOnly Vencimento, DateOnly Pregao)>> GravadosAsync(DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(DateOnly Vencimento, DateOnly Pregao)>(
            "SELECT vencimento, pregao FROM preco_futuro WHERE produto = @Produto AND pregao >= @desde", new { Produto, desde });
        return [.. linhas];
    }

    /// <summary>Grava os que ainda não existem. Devolve quantos entraram.</summary>
    public async Task<int> GravarAsync(IEnumerable<PrecoFuturo> precos, string fonte, CancellationToken cancelamento = default)
    {
        var lista = precos.ToList();
        if (lista.Count == 0) return 0;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var novas = 0;
        foreach (var p in lista)
            novas += await conexao.ExecuteAsync("""
                INSERT INTO preco_futuro (produto, contrato, vencimento, pregao, ajuste, fonte)
                VALUES (@Produto, @contrato, @vencimento, @pregao, @ajuste, @fonte)
                ON CONFLICT (produto, vencimento, pregao) DO NOTHING
                """, new { Produto, contrato = LeitorB3.Contrato(p.Vencimento), vencimento = p.Vencimento, pregao = p.Pregao, ajuste = p.Ajuste, fonte },
                transacao);
        await transacao.CommitAsync(cancelamento);
        return novas;
    }

    /// <summary>A curva do último pregão gravado (até <paramref name="hoje"/>), do mês mais perto para o mais longe.</summary>
    public async Task<IReadOnlyList<PrecoFuturo>> UltimaCurvaAsync(DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PrecoFuturo>("""
            SELECT vencimento, pregao, ajuste FROM preco_futuro
            WHERE produto = @Produto
              AND pregao = (SELECT max(pregao) FROM preco_futuro WHERE produto = @Produto AND pregao <= @hoje)
            ORDER BY vencimento
            """, new { Produto, hoje })];
    }

    /// <summary>O ajuste do mês de cada pregão (o contrato que vence no próprio mês), de <paramref name="desde"/> a <paramref name="hoje"/>.</summary>
    public async Task<IReadOnlyList<PrecoDoDia>> MesDoPregaoAsync(DateOnly desde, DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<PrecoDoDia>("""
            SELECT pregao AS data, ajuste AS preco FROM preco_futuro
            WHERE produto = @Produto AND vencimento = date_trunc('month', pregao)::date AND pregao BETWEEN @desde AND @hoje
            ORDER BY pregao
            """, new { Produto, desde, hoje })];
    }
}
