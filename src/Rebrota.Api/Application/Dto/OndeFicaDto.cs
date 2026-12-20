namespace Rebrota.Api.Application.Dto;

/// <summary>
/// A fazenda de uma área, lote ou animal, para as telas cujo endereço não tem a fazenda (<c>/area/{id}</c>,
/// <c>/lote/{id}</c>, <c>/animal/{id}</c>, como no protótipo) chamarem as rotas da fazenda.
/// </summary>
/// <param name="Represa">A área é uma represa: não tem tela de área, fica no cartão dela na tela Água.</param>
public sealed record OndeFicaDto(Guid FazendaId, bool Represa);
