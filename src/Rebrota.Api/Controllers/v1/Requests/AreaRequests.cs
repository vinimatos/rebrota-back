using Microsoft.AspNetCore.Http;
using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A altura do capim (<c>multipart/form-data</c>): dia, altura (canela, joelho ou cintura), envio e foto opcional.</summary>
public sealed class MedidaCapimRequest
{
    public DateOnly? Data { get; init; }
    public AlturaCapim? Altura { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Foto { get; init; }
}

/// <summary>
/// O corte de 1 m² (<c>multipart/form-data</c>): dia, peso verde em kg (como digitado: "1,2"), observação e, opcional, o
/// peso seco em gramas (o metro quadrado seco, ou a amostra verde e seca).
/// </summary>
public sealed class CorteCapimRequest
{
    public DateOnly? Data { get; init; }
    public string? Peso { get; init; }
    public string? Observacao { get; init; }
    public string? SecoM2 { get; init; }
    public string? AmostraVerde { get; init; }
    public string? AmostraSeca { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Foto { get; init; }
}

/// <summary>O dia dos cortes que viram a medida do pasto.</summary>
public sealed record UsarCorteRequest(DateOnly Dia, Guid? Envio);

/// <summary>Vedar desde o dia e, se quiser, por quantos dias (como digitado).</summary>
public sealed record VedarRequest(DateOnly? Desde, string? Dias, Guid? Envio);

/// <summary>As três últimas saídas do gado (na ordem: a mais recente primeiro).</summary>
public sealed record SaidasRequest(List<SaidaContadaDto>? Respostas);
