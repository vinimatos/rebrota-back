using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>O formulário de uma engorda: nova (<paramref name="CicloId"/> nulo) ou a planejada, preenchida para corrigir.</summary>
public sealed record EngordaFormQuery(Guid? CicloId) : IRequest<BaseResult<EngordaFormDto>>;

/// <summary>O plano de uma engorda (a conta, o cocho, o peso do lote, como foi e os alertas).</summary>
public sealed record PlanoDaEngordaQuery(Guid CicloId) : IRequest<BaseResult<PlanoDaEngordaDto>>;

/// <summary>O formulário para começar a engorda planejada.</summary>
public sealed record ComecarEngordaQuery(Guid CicloId) : IRequest<BaseResult<ComecarEngordaDto>>;

/// <summary>O trato do dia de uma engorda em andamento; <paramref name="Data"/>: outro dia já passado (nulo: hoje).</summary>
public sealed record TratoDoDiaQuery(Guid CicloId, DateOnly? Data) : IRequest<BaseResult<TratoDoDiaDto>>;

/// <summary>
/// "Vender, segurar ou confinar?" de uma engorda planejada. <paramref name="LoteEnviado"/> sem <paramref name="Lote"/>
/// (<c>lote=</c> vazio): um lote como o do plano; sem enviar: o lote do plano.
/// </summary>
public sealed record CompararEngordaQuery(Guid CicloId, Guid? Lote, bool LoteEnviado) : IRequest<BaseResult<CompararEngordaDto>>;
