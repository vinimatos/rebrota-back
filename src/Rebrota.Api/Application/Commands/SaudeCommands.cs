using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Lança na saúde: o lote, o que foi feito ou visto, o produto, a dose, quantos animais e o custo (como digitados), o dia,
/// quando repetir e os dias de carência. A morte baixa a quantidade do lote. O reenvio do celular não grava de novo.
/// </summary>
public sealed record RegistrarSaudeCommand(Guid? Lote, TipoSaude? Tipo, string? Produto, string? Dose, string? Animais, string? Custo, DateOnly? Data,
    DateOnly? ProximaDose, string? Carencia, string? Observacao, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui um registro lançado por engano (sai das listas e fica guardado; a morte não se exclui).</summary>
public sealed record ExcluirSaudeCommand(long Evento) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda um remédio ou vacina na lista, com a validade.</summary>
public sealed record GuardarRemedioCommand(string? Nome, string? Quantidade, DateOnly? Validade, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Acabou" ou "joguei fora": o remédio sai da lista.</summary>
public sealed record RemedioAcabouCommand(long Remedio) : IRequest<BaseResult<AvisoDto>>;
