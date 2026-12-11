using MediatR;
using Microsoft.AspNetCore.Mvc;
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

    /// <summary>O arquivo de frases inteiro, como está no Core (sem o envelope: é o próprio JSON).</summary>
    [HttpGet]
    public ContentResult Obter() => Content(Json.Value, "application/json; charset=utf-8");
}
