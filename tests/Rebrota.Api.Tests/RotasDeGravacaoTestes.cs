using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Rebrota.Api.Application.Authorization;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// Toda rota que grava na fazenda, chamada por quem não pode: quem é de fora não acha (404), o administrador comum só lê
/// (403; 404 no que é dado do produtor) e o vaqueiro não chega ao dinheiro (404). Confere também que nada foi parar na
/// trilha do suporte. Rota nova de gravação entra aqui sozinha.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed partial class RotasDeGravacaoTestes(ApiDeTeste api)
{
    private static IEnumerable<(HttpMethod Metodo, string Rota, AcessoFazendaAttribute Regra, bool Formulario)> RotasDeGravacao() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .SelectMany(c => c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttribute<AcessoFazendaAttribute>() is not null && m.GetCustomAttribute<HttpGetAttribute>() is null)
                .Select(m =>
                {
                    var verbo = m.GetCustomAttribute<HttpMethodAttribute>()!;
                    return (new HttpMethod(verbo.HttpMethods.Single()), $"{c.GetCustomAttribute<RouteAttribute>()!.Template}/{verbo.Template}".TrimEnd('/'),
                        m.GetCustomAttribute<AcessoFazendaAttribute>()!,
                        m.GetCustomAttribute<ConsumesAttribute>()?.ContentTypes.Contains("multipart/form-data") == true);
                }));

    [GeneratedRegex(@"\{(\w+)(:[^}]*)?\}")]
    private static partial Regex Parametro();

    [FatoComApi]
    public async Task QuemNaoPode_NaoGrava()
    {
        var cenario = await Cenario.MontarAsync(api);
        var (_, estranho) = await api.PessoaAsync();
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var (vaqueiro, loginVaqueiro) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(cenario.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, cenario.Dono);
        var clientes = new Dictionary<string, HttpClient>
        {
            ["estranho"] = await api.EntrarAsync(estranho),
            ["admin"] = await api.EntrarAsync(admin),
            ["vaqueiro"] = await api.EntrarAsync(loginVaqueiro),
        };
        var erros = new List<string>();
        var rotas = RotasDeGravacao().ToList();
        Assert.NotEmpty(rotas);
        foreach (var (metodo, modelo, regra, formulario) in rotas)
        {
            var rota = "/" + Parametro().Replace(modelo, m => cenario.Valor(m.Groups[1].Value));
            var esperado = new Dictionary<string, HttpStatusCode?>
            {
                ["estranho"] = HttpStatusCode.NotFound,
                ["admin"] = regra.DadosDoProdutor || regra.SoQuemEDaFazenda || regra.Uso == UsoDaFazenda.SoDono ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden,
                // O vaqueiro grava o que não é dinheiro (a rota decide o resto): aqui só se confere o que ele não alcança
                ["vaqueiro"] = regra.Dinheiro || regra.SemVaqueiro || regra.Uso == UsoDaFazenda.SoDono ? HttpStatusCode.NotFound : null,
            };
            foreach (var (perfil, cliente) in clientes)
            {
                if (esperado[perfil] is not { } status) continue;
                using var pedido = new HttpRequestMessage(metodo, rota)
                {
                    Content = formulario ? new MultipartFormDataContent { { new StringContent("x"), "campo" } } : JsonContent.Create(new { }),
                };
                var resposta = await cliente.SendAsync(pedido);
                if (resposta.StatusCode != status)
                    erros.Add($"{perfil} {metodo} {modelo}: {(int)resposta.StatusCode}, esperado {(int)status}. {await resposta.Content.ReadAsStringAsync()}");
            }
        }
        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM evento_suporte WHERE usuario_id = @dono", new { dono = cenario.Dono }));
        Assert.True(erros.Count == 0, string.Join("\n", erros));
    }
}
