using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Rebrota.Api.Application.Authorization;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Toda rota de leitura da fazenda, chamada de verdade numa fazenda com dados (<see cref="Cenario"/>), por cada perfil:
/// o dono abre (200), quem é de fora não acha (404), o administrador comum abre o que não é dado do produtor, o vaqueiro
/// abre o que não é dinheiro e o suporte abre tudo, menos as telas do pasto (só quem é da fazenda). Pega rota que quebra
/// com dado de verdade (exceção, JSON que não sai) e rota que esqueceu a regra de acesso. Rota nova de leitura entra aqui sozinha; parâmetro novo na rota entra em
/// <see cref="Cenario.Valor"/>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class RotasDeLeituraTestes(ApiDeTeste api)
{
    private static IEnumerable<(string Rota, AcessoFazendaAttribute Regra)> RotasDeLeitura() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttribute<HttpGetAttribute>() is not null && m.GetCustomAttribute<AcessoFazendaAttribute>() is not null)
                .Select(m => ($"{c.GetCustomAttribute<RouteAttribute>()!.Template}/{m.GetCustomAttribute<HttpGetAttribute>()!.Template}",
                    m.GetCustomAttribute<AcessoFazendaAttribute>()!)));

    [GeneratedRegex(@"\{(\w+)(:[^}]*)?\}")]
    private static partial Regex Parametro();

    [FatoComApi]
    public async Task CadaPerfil_AbreSoOQuePode()
    {
        var cenario = await Cenario.MontarAsync(api);
        var (_, estranho) = await api.PessoaAsync();
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var (vaqueiro, loginVaqueiro) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(cenario.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, cenario.Dono);

        var clientes = new Dictionary<string, HttpClient>
        {
            ["dono"] = await api.EntrarAsync(cenario.LoginDono),
            ["estranho"] = await api.EntrarAsync(estranho),
            ["admin"] = await api.EntrarAsync(admin),
            ["suporte"] = await api.EntrarAsync(suporte),
            ["vaqueiro"] = await api.EntrarAsync(loginVaqueiro),
        };
        var erros = new List<string>();
        var rotas = RotasDeLeitura().ToList();
        Assert.NotEmpty(rotas);
        foreach (var (modelo, regra) in rotas)
        {
            var rota = "/" + Parametro().Replace(modelo, m => cenario.Valor(m.Groups[1].Value));
            var esperado = new Dictionary<string, HttpStatusCode>
            {
                ["dono"] = HttpStatusCode.OK,
                ["estranho"] = HttpStatusCode.NotFound,
                ["admin"] = regra.DadosDoProdutor || regra.SoQuemEDaFazenda || regra.Uso == UsoDaFazenda.SoDono ? HttpStatusCode.NotFound : HttpStatusCode.OK,
                ["suporte"] = regra.SoQuemEDaFazenda ? HttpStatusCode.NotFound : HttpStatusCode.OK,
                ["vaqueiro"] = regra.Dinheiro || regra.SemVaqueiro || regra.Uso == UsoDaFazenda.SoDono ? HttpStatusCode.NotFound : HttpStatusCode.OK,
            };
            foreach (var (perfil, cliente) in clientes)
            {
                var resposta = await cliente.GetAsync(rota);
                if (resposta.StatusCode != esperado[perfil])
                    erros.Add($"{perfil} GET {modelo}: {(int)resposta.StatusCode}, esperado {(int)esperado[perfil]}. {Corte(await resposta.Content.ReadAsStringAsync())}");
            }
        }
        Assert.True(erros.Count == 0, string.Join("\n", erros));
    }

    private static string Corte(string texto) => texto.Length > 300 ? texto[..300] : texto;
}
