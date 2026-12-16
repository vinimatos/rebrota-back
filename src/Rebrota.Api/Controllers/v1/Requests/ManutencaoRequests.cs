using Microsoft.AspNetCore.Http;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Uma estrutura nova (ver <see cref="Application.Commands.NovaEstruturaCommand"/>); o ponto em graus, com ponto.</summary>
public sealed record EstruturaRequest(TipoEstrutura? Tipo, string? Nome, Guid? Area, double? Latitude, double? Longitude, string? Quantidade, string? Comprimento,
    string? Litros, string? Extensao, string? Compra, DateOnly? CompraDia, long? Parecida, string? EscolhaCompra, Guid? Envio);

/// <summary>Um problema, reparo ou revisão (<c>multipart/form-data</c>), com foto opcional.</summary>
public sealed class OcorrenciaRequest
{
    public TipoOcorrencia? Tipo { get; init; }
    public string? Descricao { get; init; }
    public string? Custo { get; init; }
    public DateOnly? Data { get; init; }
    public DateOnly? ProximaRevisao { get; init; }
    public string? Afetados { get; init; }
    public bool OutroGasto { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Foto { get; init; }
}

/// <summary>A água da fonte: litros que cabem (texto), o nível (0 a 100), o fundo, o dia e como mediu, e os lotes que bebem nela.</summary>
public sealed record AguaDaFonteRequest(string? Capacidade, int? Nivel, int? Fundo, DateOnly? DataNivel, MetodoMedicao? Metodo, List<Guid>? Lotes, Guid? Envio);

/// <summary>O carro-pipa: o dia, os litros e o valor (texto, como a pessoa digitou), o nível de depois (0 a 100) e o "É outro gasto".</summary>
public sealed record CarroPipaRequest(DateOnly? Data, string? Litros, string? Valor, int? Nivel, bool OutroGasto, Guid? Envio);

/// <summary>Quantos são e as medidas do tipo.</summary>
public sealed record MedidasDaEstruturaRequest(string? Quantidade, string? Comprimento, string? Litros, string? Extensao);

/// <summary>Levar para outro pasto: quantos, o destino ("g{número}" ou "p{pasto}"), o nome do grupo novo e o dia.</summary>
public sealed record LevarEstruturaRequest(string? Quantos, string? Destino, string? NomeNovo, DateOnly? Dia, Guid? Envio);

/// <summary>Um equipamento: nome, tipo, combustível e quantos km faz com 1 litro (texto, opcional).</summary>
public sealed record EquipamentoRequest(string? Nome, TipoEquipamento? Tipo, Combustivel? Combustivel, string? Consumo);

/// <summary>Tirar da lista (falso) ou pôr de volta (verdadeiro).</summary>
public sealed record NaListaRequest(bool Ativo);
