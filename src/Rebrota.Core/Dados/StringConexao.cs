using System.Globalization;
using Npgsql;

namespace Rebrota.Core.Dados;

/// <summary>
/// Aceita a conexão no formato do Npgsql (Host=…;Database=…) ou no formato de URL usado por
/// o Neon (postgresql://usuario:senha@ep-xxx.sa-east-1.aws.neon.tech/neondb?sslmode=require&amp;channel_binding=require).
/// Ignora espaços, caracteres invisíveis e aspas em volta, comuns ao copiar a conexão do
/// painel do provedor.
/// </summary>
public static class StringConexao
{
    private static readonly (char Abre, char Fecha)[] Aspas = [('"', '"'), ('\'', '\''), ('“', '”'), ('‘', '’')];

    public static string Normalizar(string valor)
    {
        valor = Limpar(valor);
        if (!valor.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !valor.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            return Validar(valor);

        var url = new Uri(valor);
        var credenciais = url.UserInfo.Split(':', 2);
        var construtor = new NpgsqlConnectionStringBuilder
        {
            Host = url.Host,
            Port = url.IsDefaultPort || url.Port <= 0 ? 5432 : url.Port,
            Database = Uri.UnescapeDataString(url.AbsolutePath.TrimStart('/')),
            Username = Uri.UnescapeDataString(credenciais[0]),
            Password = credenciais.Length > 1 ? Uri.UnescapeDataString(credenciais[1]) : null,
            // Usa TLS quando o servidor oferece; o Neon exige (sslmode=require vem na URL dele)
            SslMode = SslMode.Prefer,
            // O Neon desliga o banco parado; a primeira conexão do dia pode levar alguns segundos para acordá-lo
            Timeout = 30,
        };

        foreach (var parametro in url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var partes = parametro.Split('=', 2);
            if (partes.Length != 2) continue;
            if (partes[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<SslMode>(partes[1], ignoreCase: true, out var modo))
                construtor.SslMode = modo;
            else if (partes[0].Equals("channel_binding", StringComparison.OrdinalIgnoreCase) &&
                Enum.TryParse<ChannelBinding>(partes[1], ignoreCase: true, out var vinculo))
                construtor.ChannelBinding = vinculo;
        }

        return construtor.ConnectionString;
    }

    private static string Limpar(string valor)
    {
        valor = RemoverBordas(valor);
        foreach (var (abre, fecha) in Aspas)
        {
            if (valor.Length == 0 || valor[0] != abre)
                continue;
            // Copiada de um trecho de código ("Host=…";), descarta o que vem depois da aspa que fecha
            var fim = valor.LastIndexOf(fecha);
            return RemoverBordas(fim > 0 ? valor[1..fim] : valor[1..]);
        }
        return valor;
    }

    // Espaços e caracteres invisíveis (como o BOM e o espaço de largura zero) nas pontas
    private static string RemoverBordas(string valor)
    {
        static bool Descartavel(char c) => char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format;

        var inicio = 0;
        var fim = valor.Length;
        while (inicio < fim && Descartavel(valor[inicio])) inicio++;
        while (fim > inicio && Descartavel(valor[fim - 1])) fim--;
        return valor[inicio..fim];
    }

    // Falha com uma mensagem que aponta o problema sem expor a senha
    private static string Validar(string valor)
    {
        try
        {
            _ = new NpgsqlConnectionStringBuilder(valor);
            return valor;
        }
        catch (ArgumentException erro)
        {
            var chave = erro.ParamName ?? "";
            var codigos = string.Join(' ', chave.Select(c => $"U+{(int)c:X4}"));
            var posicao = valor.IndexOf(chave, StringComparison.OrdinalIgnoreCase);
            // Só o primeiro e o último caractere: o suficiente para achar aspas e pontuação sobrando
            throw new InvalidOperationException(
                $"A conexão ConnectionStrings:Rebrota não é válida: a chave '{chave}' ({codigos}), na posição " +
                $"{posicao} de {valor.Length}, não é reconhecida. O valor começa com U+{(int)valor[0]:X4} e termina com " +
                $"U+{(int)valor[^1]:X4}. Use o formato Host=…;Database=…;Username=…;Password=… ou postgresql://…, sem aspas.", erro);
        }
    }
}
