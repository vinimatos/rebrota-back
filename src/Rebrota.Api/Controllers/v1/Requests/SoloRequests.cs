using Microsoft.AspNetCore.Http;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// Como é a terra do pasto. <c>terra</c>: areia, misturada ou barro; <c>pedra</c>: quase_nada, um_pouco ou muita; <c>rasa</c>,
/// <c>empoca</c> e <c>partesDiferentes</c>: sim ou nao; <c>capim</c>: buffel, corrente, andropogon, braquiaria, humidicola, panicum,
/// nativo ou outro. Em todas vale nao_sei. Precisa de pelo menos uma resposta.
/// </summary>
public sealed record SoloRequest(string? Terra, string? Pedra, string? Rasa, string? Empoca, string? PartesDiferentes, string? Capim, string? CapimOutro,
    Guid? Envio);

/// <summary>
/// O exame de solo (<c>multipart/form-data</c>): o dia da coleta, os pastos em que vale (ids separados por vírgula), a foto ou o PDF
/// do laudo e, opcionais, os números como digitados ("5,4"), cada um com a unidade do laudo. <c>texturaUnidade</c>: g_por_kg ou
/// por_cento; <c>phMedidoEm</c>: agua ou cloreto; <c>potassioUnidade</c>: mg_por_litro, cmolc_por_litro ou mmolc_por_litro;
/// <c>aluminioUnidade</c>: cmolc_por_litro ou mmolc_por_litro (litro é o dm³ do laudo). Precisa do arquivo ou de um número.
/// </summary>
public sealed class ExameSoloRequest
{
    public DateOnly? Data { get; init; }
    public string? Pastos { get; init; }
    public string? Laboratorio { get; init; }
    public string? Areia { get; init; }
    public string? Argila { get; init; }
    public string? TexturaUnidade { get; init; }
    public string? Ph { get; init; }
    public string? PhMedidoEm { get; init; }
    public string? Fosforo { get; init; }
    public string? Potassio { get; init; }
    public string? PotassioUnidade { get; init; }
    public string? Aluminio { get; init; }
    public string? AluminioUnidade { get; init; }
    public string? SaturacaoBases { get; init; }
    public string? Observacao { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Arquivo { get; init; }
}
