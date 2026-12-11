using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Controllers.v1;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Regras que valem para toda rota nova, conferidas por reflexão (como o teste de posse do ClinicCloud): ninguém
/// esquece a conferência da fazenda, a trilha do suporte ou abre uma rota sem login por engano.
/// </summary>
public class ArquiteturaTestes
{
    private static readonly Type[] Controllers = [.. typeof(Program).Assembly.GetTypes()
        .Where(t => t is { IsAbstract: false, IsClass: true } && typeof(ControllerBase).IsAssignableFrom(t))];

    private static IEnumerable<(Type Controller, MethodInfo Acao)> Acoes() =>
        Controllers.SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Select(m => (c, m)));

    private static string Rota((Type Controller, MethodInfo Acao) a) =>
        $"{a.Controller.GetCustomAttribute<RouteAttribute>()?.Template}/{a.Acao.GetCustomAttribute<HttpMethodAttribute>()?.Template}";

    /// <summary>Rotas sem login: só as da entrada. Rota nova sem login entra aqui com o motivo.</summary>
    private static readonly HashSet<string> SemLogin = ["AuthController.Entrar", "AuthController.Renovar", "AuthController.Sair"];

    [Fact]
    public void TodoController_HerdaDaBase_QueExigeLogin()
    {
        Assert.NotEmpty(Controllers);
        Assert.All(Controllers, c => Assert.True(typeof(RebrotaControllerBase).IsAssignableFrom(c), $"{c.Name} não herda de RebrotaControllerBase."));
        Assert.NotNull(typeof(RebrotaControllerBase).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void RotaSemLogin_SoAsDaEntrada()
    {
        var anonimas = Acoes().Where(a => a.Acao.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(a => $"{a.Controller.Name}.{a.Acao.Name}").ToHashSet();
        Assert.Equal(SemLogin.Order(), anonimas.Order());
    }

    [Fact]
    public void RotaComFazenda_TemAcessoFazenda()
    {
        var semConferencia = Acoes()
            .Where(a => Rota(a).Contains("{" + AcessoFazendaAttribute.ParametroDaRota, StringComparison.Ordinal))
            .Where(a => a.Acao.GetCustomAttribute<AcessoFazendaAttribute>() is null && a.Controller.GetCustomAttribute<AcessoFazendaAttribute>() is null)
            .Select(Rota).ToList();
        Assert.True(semConferencia.Count == 0, "Rotas com {fazendaId} sem [AcessoFazenda]: " + string.Join(", ", semConferencia));
    }

    [Fact]
    public void GravacaoNaFazenda_DizOUsoETemTrilha()
    {
        foreach (var a in Acoes())
        {
            var regra = a.Acao.GetCustomAttribute<AcessoFazendaAttribute>();
            if (regra is null) continue;
            var grava = a.Acao.GetCustomAttribute<HttpGetAttribute>() is null;
            if (grava)
            {
                Assert.True(regra.Uso != UsoDaFazenda.Ler, $"{Rota(a)} grava com Uso = Ler.");
                Assert.False(string.IsNullOrWhiteSpace(regra.Trilha), $"{Rota(a)} grava sem a Trilha do suporte.");
            }
            else
                Assert.True(regra.Uso != UsoDaFazenda.Gravar, $"{Rota(a)} só lê, mas pede Uso = Gravar.");
        }
    }
}
