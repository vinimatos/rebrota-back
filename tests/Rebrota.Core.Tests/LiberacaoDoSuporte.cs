using Npgsql;

namespace Rebrota.Core.Tests;

/// <summary>
/// A marca de suporte só entra no banco com a liberação do console na mesma transação (migração 0118). Os testes que
/// criam um suporte passam por aqui, como a pessoa faria no console.
/// </summary>
internal static class LiberacaoDoSuporte
{
    public static async Task<T> ComAsync<T>(NpgsqlConnection c, bool liberar, Func<NpgsqlTransaction, Task<T>> acao)
    {
        await using var t = await c.BeginTransactionAsync();
        if (liberar)
        {
            await using var liberacao = new NpgsqlCommand("SET LOCAL rebrota.mudar_suporte = 'sim'", c, t);
            await liberacao.ExecuteNonQueryAsync();
        }
        var resultado = await acao(t);
        await t.CommitAsync();
        return resultado;
    }
}
