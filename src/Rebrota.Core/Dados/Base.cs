using Npgsql;

namespace Rebrota.Core.Dados;

/// <summary>Abre conexões a partir do pool do Npgsql. Cada operação abre, usa e descarta a sua.</summary>
public sealed class FabricaConexao(NpgsqlDataSource fonte)
{
    public ValueTask<NpgsqlConnection> AbrirAsync(CancellationToken cancelamento = default) => fonte.OpenConnectionAsync(cancelamento);
}

/// <summary>Uma página de uma lista, com o total de registros do conjunto inteiro.</summary>
public sealed record Pagina<T>(IReadOnlyList<T> Itens, int Total, int Numero, int Tamanho)
{
    public int TotalPaginas => Math.Max(1, (Total + Tamanho - 1) / Tamanho);
}

public static class Paginas
{
    public const int Tamanho = 50;

    public static int Normalizar(int pagina) => Math.Max(1, pagina);

    public static int Deslocamento(int pagina, int tamanho = Tamanho) => (Normalizar(pagina) - 1) * tamanho;
}
