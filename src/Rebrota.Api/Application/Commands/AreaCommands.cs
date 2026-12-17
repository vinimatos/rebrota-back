using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Uma foto enviada (opcional): o tipo e o tamanho que vieram, e o conteúdo quando cabe no limite.</summary>
public sealed record FotoEnviada(string? Tipo, long Tamanho, byte[]? Conteudo);

/// <summary>
/// A medida do capim na escala única (altura, cobertura e estado, como o banco grava), com foto opcional do mesmo ponto.
/// Vale também para a lotação. <c>Envio</c>: o reenvio não grava de novo.
/// </summary>
public sealed record RegistrarMedidaCapimCommand(Guid AreaId, DateOnly? Data, string? Altura, string? Cobertura, string? Estado, Guid? Envio,
    FotoEnviada? Foto)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>O corte de 1 m² (peso verde em kg, como digitado) e, opcional, o peso seco em gramas.</summary>
public sealed record RegistrarCorteCapimCommand(Guid AreaId, DateOnly? Data, string? Peso, string? Observacao, string? SecoM2, string? AmostraVerde,
    string? AmostraSeca, Guid? Envio, FotoEnviada? Foto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Usar como medida do pasto": o capim seco pelos cortes do dia vira a medida (a conta é refeita com os cortes gravados).</summary>
public sealed record UsarCorteCommand(Guid AreaId, DateOnly Dia, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Vedar o pasto desde um dia e, se quiser, por quantos dias (como digitado).</summary>
public sealed record VedarCommand(Guid AreaId, DateOnly? Desde, string? Dias, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Liberar o pasto vedado.</summary>
public sealed record LiberarVedacaoCommand(Guid AreaId, long VedacaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Lançado por engano": a vedação sai.</summary>
public sealed record CancelarVedacaoCommand(Guid AreaId, long VedacaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>As últimas três saídas do gado deste pasto (mês, ano e parte do mês, ou "não lembro desta").</summary>
public sealed record SalvarSaidasCommand(Guid AreaId, IReadOnlyList<SaidaContadaDto> Respostas) : IRequest<BaseResult<AvisoDto>>;
