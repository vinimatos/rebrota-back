using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

public sealed class ObterFazendaQueryHandler(ContextoDaFazenda contexto) : IRequestHandler<ObterFazendaQuery, BaseResult<FazendaDto>>
{
    public Task<BaseResult<FazendaDto>> Handle(ObterFazendaQuery request, CancellationToken cancellationToken)
    {
        var f = contexto.Fazenda;
        return Task.FromResult(BaseResult<FazendaDto>.CreateSuccess(new FazendaDto(f.Id, f.Nome, f.Municipio, f.Uf, f.TarefasNaTela,
            f.TemDesenho, f.CarCodigo, f.AConferir, Acesso(f, contexto.Acesso)), "Fazenda."));
    }

    public static AcessoDto Acesso(Fazenda fazenda, AcessoNaFazenda acesso) => new(
        acesso.Dono,
        acesso.Papel?.Banco(),
        SoLeitura: !acesso.Grava,
        acesso.SemDinheiro,
        acesso.VeDadosDoProdutor,
        EmNomeDe: acesso.EmNomeDoDono ? fazenda.DonoNome ?? "o produtor" : null,
        DonoNome: fazenda.DonoNome);
}
