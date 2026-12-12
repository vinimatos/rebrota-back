using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// O pluviômetro (porta dos POST de <c>Chuva/Index</c>): lançar (o mesmo dia de novo corrige o valor, por isso o reenvio
/// do celular não duplica) e apagar o lançamento de um dia.
/// </summary>
public sealed class ChuvaCommandHandlers(ContextoDaFazenda contexto, RepositorioChuva chuva, Relogio relogio) :
    IRequestHandler<LancarChuvaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarChuvaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(LancarChuvaCommand request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var mm = Numeros.Ler(request.Mm);
        var (erroMm, erroData) = ServicoChuva.ValidarPluviometro(mm is null ? null : (double)mm.Value, request.Data, hoje);
        var erros = new Erros().Se(erroMm is not null, "mm", erroMm!).Se(erroData is not null, "data", erroData!);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await chuva.GravarPluviometroAsync(contexto.Id, request.Data!.Value, (double)mm!.Value, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new("Chuva lançada.", $"{Numeros.UmaCasa(mm.Value)} mm em {Formatos.Data(request.Data.Value, hoje)}."),
            "Chuva lançada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ApagarChuvaCommand request, CancellationToken cancelamento)
    {
        if (!await chuva.ApagarPluviometroAsync(contexto.Id, request.Data, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Esse lançamento já não existia.");
        return BaseResult<AvisoDto>.CreateSuccess(new("Lançamento apagado.", $"Chuva de {Formatos.Data(request.Data, relogio.Hoje)}."), "Lançamento apagado.");
    }
}
