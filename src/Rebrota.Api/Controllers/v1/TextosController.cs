using System.Reflection;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Rebrota.Api.Shared;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Controllers.v1;

/// <summary>
/// Os textos do produtor (<c>frases.pt-BR.json</c> do Core), os mesmos que as respostas usam: o front lê daqui os
/// rótulos, as explicações e os avisos fixos, sem copiar o arquivo. Muda só com uma versão nova da API.
/// </summary>
[Route("api/v1/textos")]
public sealed class TextosController(IMediator mediator) : RebrotaControllerBase(mediator)
{
    private static readonly Lazy<string> Json = new(() =>
    {
        using var leitor = new StreamReader(typeof(Frases).Assembly.GetManifestResourceStream("Rebrota.Core.Textos.frases.pt-BR.json")!);
        return leitor.ReadToEnd();
    });

    /// <summary>
    /// O texto de cada código que as respostas trazem (o JSON leva o nome do valor: "BemMaisSeco", "Critico"), tirado das
    /// mesmas funções do Core que o protótipo usava na tela: tipo → valor → função → texto. Ex.:
    /// <c>Mudanca.BemMaisSeco.nome = "Ficou bem mais seco"</c>, <c>Mudanca.BemMaisSeco.seta = "▼▼"</c>.
    /// </summary>
    [HttpGet("rotulos")]
    public ActionResult<BaseResult<IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>>>> Rotulos() =>
        Ok(BaseResult<IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>>>.CreateSuccess(RotulosDoCore.Value, "Rótulos."));

    private static readonly Lazy<IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>>> RotulosDoCore = new(() =>
    {
        var rotulos = new SortedDictionary<string, Dictionary<string, Dictionary<string, string>>>(StringComparer.Ordinal);
        var funcoes = typeof(Frases).Assembly.GetTypes().Where(t => t is { IsAbstract: true, IsSealed: true })
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.ReturnType == typeof(string) && m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false)
                && m.GetParameters() is [{ ParameterType.IsEnum: true }]);
        foreach (var funcao in funcoes)
        {
            var tipo = funcao.GetParameters()[0].ParameterType;
            var doTipo = rotulos.TryGetValue(tipo.Name, out var t) ? t : rotulos[tipo.Name] = [];
            var nome = char.ToLowerInvariant(funcao.Name[0]) + funcao.Name[1..];
            foreach (var valor in Enum.GetValues(tipo))
            {
                string? texto;
                try { texto = (string?)funcao.Invoke(null, [valor]); }
                catch (TargetInvocationException) { continue; }
                if (texto is null) continue;
                var doValor = doTipo.TryGetValue(valor.ToString()!, out var v) ? v : doTipo[valor.ToString()!] = [];
                doValor[nome] = texto;
            }
        }
        return rotulos;
    });

    /// <summary>O arquivo de frases inteiro, como está no Core (sem o envelope: é o próprio JSON).</summary>
    [HttpGet]
    public ContentResult Obter() => Content(Json.Value, "application/json; charset=utf-8");
}
