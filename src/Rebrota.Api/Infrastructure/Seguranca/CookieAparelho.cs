namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>
/// "Não pedir o código neste aparelho": o token do aparelho lembrado num cookie HttpOnly, com as mesmas regras do de
/// renovação (<see cref="CookieRenovacao"/>: <c>Secure; SameSite=None; Partitioned; Path=/api/v1/auth</c>). Sair não o
/// apaga: o aparelho continua lembrado até vencer, a senha mudar ou as sessões serem encerradas.
/// </summary>
public static class CookieAparelho
{
    public const string Nome = "rebrota_aparelho";

    public static string? Ler(HttpRequest pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return pedido.Cookies[Nome] is { Length: > 0 } token ? token : null;
    }

    public static void Gravar(HttpResponse resposta, string token, DateTimeOffset expiraEm)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        var opcoes = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.None,
            Path = CookieRenovacao.Caminho,
            Expires = expiraEm,
            IsEssential = true,
        };
        opcoes.Extensions.Add("Partitioned");
        resposta.Cookies.Append(Nome, token, opcoes);
    }
}
