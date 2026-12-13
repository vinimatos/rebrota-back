namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>
/// O token de renovação também num cookie HttpOnly, para o front web (ADR 0002): ele não pode guardar token no
/// navegador e, só em memória, recarregar a página pedia a senha de novo. O app nativo segue com o token no corpo.
/// <list type="bullet">
/// <item><c>HttpOnly; Secure; SameSite=None; Partitioned</c>: o front e a API ficam em sites diferentes (no Render,
/// <c>onrender.com</c> está na lista de sufixos públicos), então o cookie vai entre sites, só com https. Partitioned:
/// fica preso ao site do front, que é sempre quem abre a API.</item>
/// <item><c>Path=/api/v1/auth</c>: só entrar, renovar, sair e trocar a senha o recebem; as outras rotas, não.</item>
/// <item>"Lembrar de mim" desmarcado: cookie de sessão (some ao fechar o navegador), como o cookie do protótipo. O nome
/// diferente guarda a escolha entre uma renovação e outra.</item>
/// </list>
/// Pedido forjado de outro site não passa: renovar, sair e trocar a senha só aceitam JSON (o navegador pede licença ao
/// CORS antes) e só as origens de <c>Cors:Origens</c> recebem licença com credenciais.
/// </summary>
public static class CookieRenovacao
{
    public const string Lembrar = "rebrota_renovacao";
    public const string SoEstaSessao = "rebrota_renovacao_sessao";
    public const string Caminho = "/api/v1/auth";

    /// <summary>O token do cookie (o de "lembrar" primeiro) e se ele é o de "lembrar de mim".</summary>
    public static (string? Token, bool Lembrar) Ler(HttpRequest pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.Cookies[Lembrar] is { Length: > 0 } token) return (token, true);
        if (pedido.Cookies[SoEstaSessao] is { Length: > 0 } daSessao) return (daSessao, false);
        return (null, true);
    }

    /// <summary>Grava o token novo no cookie do tipo escolhido e apaga o do outro tipo.</summary>
    public static void Gravar(HttpResponse resposta, string token, DateTimeOffset expiraEm, bool lembrar)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        resposta.Cookies.Append(lembrar ? Lembrar : SoEstaSessao, token, Opcoes(lembrar ? expiraEm : null));
        resposta.Cookies.Delete(lembrar ? SoEstaSessao : Lembrar, Opcoes(null));
    }

    public static void Apagar(HttpResponse resposta)
    {
        ArgumentNullException.ThrowIfNull(resposta);
        resposta.Cookies.Delete(Lembrar, Opcoes(null));
        resposta.Cookies.Delete(SoEstaSessao, Opcoes(null));
    }

    private static CookieOptions Opcoes(DateTimeOffset? expiraEm)
    {
        var opcoes = new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.None,
            Path = Caminho,
            Expires = expiraEm,
            IsEssential = true,
        };
        opcoes.Extensions.Add("Partitioned");
        return opcoes;
    }
}
