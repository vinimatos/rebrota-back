using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Uma melhoria nova: o tipo, o nome (opcional), a represa (limpeza) e o envio.</summary>
public sealed record NovaMelhoriaRequest(TipoMelhoria? Tipo, string? Nome, Guid? Represa, Guid? Envio);

/// <summary>O desenho (FeatureCollection das peças) e a versão que o editor abriu.</summary>
public sealed record DesenhoDaMelhoriaRequest(JsonNode? Desenho, DateTimeOffset? Versao);

/// <summary>O nome, a situação, a previsão ("2027-03"), a descrição e a represa (limpeza).</summary>
public sealed record SituacaoDaMelhoriaRequest(string? Nome, SituacaoMelhoria? Situacao, string? Previsao, string? Descricao, Guid? Represa);

/// <summary>Um item do orçamento (números como digitados).</summary>
public sealed record ItemDaMelhoriaRequest(string? Item, string? Quantidade, string? Unidade, string? ValorUnitario, Guid? Envio);

/// <summary>Uma foto da obra (<c>multipart/form-data</c>).</summary>
public sealed class FotoDaMelhoriaRequest
{
    public string? Legenda { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Foto { get; init; }
}

/// <summary>Arquivar (verdadeiro) ou voltar para a lista (falso).</summary>
public sealed record ArquivarMelhoriaRequest(bool Arquivar);

/// <summary>A planta do projeto (foto ou PDF), com o <c>envio</c>.</summary>
public sealed class PlantaDaObraRequest
{
    public Guid? Envio { get; init; }
    public IFormFile? Arquivo { get; init; }
}
