using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Consultar o CAR pelo número; <paramref name="DeNovo"/>: não reaproveita a consulta das últimas horas.</summary>
public sealed record ConsultarCarCommand(string? Numero, bool DeNovo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// O ponto marcado na fazenda (botão GPS, com sinal na hora ou guardado sem sinal e enviado depois com o mesmo
/// <paramref name="Envio"/>): latitude e longitude com ponto decimal, precisão em metros, a hora do GPS em milissegundos e uma nota.
/// </summary>
public sealed record MarcarPontoCommand(string? Lat, string? Lon, string? Precisao, string? MarcadoEm, string? Nota, Guid Envio)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Buscar de novo o CAR do ponto (o SICAR estava fora do ar ou passou do limite por hora).</summary>
public sealed record BuscarPontoDeNovoCommand(Guid LocalId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Escolher um dos CARs achados em volta do ponto: faz a consulta dele.</summary>
public sealed record EscolherCarDoPontoCommand(Guid LocalId, string? Codigo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Enviar o relatório ao produtor: pelo celular dele (o login) ou por uma fazenda em que quem consultou está na equipe (o dono recebe).</summary>
public sealed record EnviarRelatorioCommand(Guid ConsultaId, string? Celular, Guid? FazendaId, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Agente de crédito: pedir para ver os dados da fazenda, pelo celular do produtor (ele escolhe a fazenda ao aceitar) ou por uma fazenda da equipe.</summary>
public sealed record PedirDadosCommand(Guid ConsultaId, string? Celular, Guid? FazendaId, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Anotar a visita: texto e foto (um dos dois), com o <c>envio</c> do celular sem sinal.</summary>
public sealed record AnotarVisitaCommand(Guid ConsultaId, string? Texto, Guid? Envio, FotoEnviada? Foto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Retirar um envio do relatório (o produtor deixa de ver).</summary>
public sealed record RetirarEnvioCommand(Guid ConsultaId, long EnvioId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>O agente desiste de um pedido ou autorização.</summary>
public sealed record DesistirDaAutorizacaoCommand(long AutorizacaoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Renovação: um pedido novo pela mesma fazenda, que vai para o dono e pede aceite novo (<c>envio</c>: o reenvio não grava dois).</summary>
public sealed record PedirDeNovoCommand(long AutorizacaoId, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;
