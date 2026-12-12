using MediatR;
using Rebrota.Api.Application;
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
/// Consultar pelo número do CAR (porta do OnPost do <c>Consulta/Index</c>; a regra fica em <see cref="ConsultaPorCar"/>):
/// feita ou reaproveitada (a das últimas horas), com o link do relatório; número errado, limite por hora, não achado ou
/// SICAR fora do ar voltam no campo <c>numero</c>, como a tela mostrava.
/// </summary>
public sealed class ConsultarCarCommandHandler(ConsultaPorCar consulta, ServicoConsultaCar regras, IUsuarioAtual usuario, Relogio relogio)
    : IRequestHandler<ConsultarCarCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(ConsultarCarCommand request, CancellationToken cancellationToken)
    {
        var t = regras.Textos;
        var r = await consulta.ConsultarAsync(usuario.Id, request.Numero, request.DeNovo, relogio.Agora, cancellationToken);
        return r.Desfecho switch
        {
            DesfechoConsulta.Feita => Aviso(t.Feita, false, r.Id!.Value),
            DesfechoConsulta.Reaproveitada => Aviso(Frases.Preencher(t.Reaproveitada,
                ("quando", "em " + Formatos.Quando(r.Quando!.Value, relogio.Fuso, relogio.Hoje))), true, r.Id!.Value),
            _ => Erros.Campo<AvisoDto>("numero", r.Mensagem ?? t.ErroFormato),
        };

        BaseResult<AvisoDto> Aviso(string titulo, bool reaproveitada, Guid id) => BaseResult<AvisoDto>.CreateSuccess(
            new AvisoDto(titulo, JaRegistrado: reaproveitada, Id: id.ToString(), Link: new LinkDoAvisoDto(t.Titulo, $"/consulta/{id}")), titulo);
    }
}

/// <summary>
/// A consulta pela localização (porta dos POSTs do <c>Consulta/Local</c>, regra em <see cref="ConsultaPorLocal"/>): marcar o
/// ponto (grava sempre e busca o CAR; o mesmo <c>envio</c> de novo volta com <c>jaRegistrado</c>), buscar de novo e escolher
/// um dos CARs. O aviso leva ao relatório, quando a consulta saiu, ou ao ponto. Ponto de outra pessoa: 404 (o
/// administrador só vê).
/// </summary>
public sealed class ConsultaPeloLocalCommandHandlers(ConsultaPorLocal local, RepositorioConsultaLocal repositorio, ServicoConsultaLocal regras,
    IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<MarcarPontoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<BuscarPontoDeNovoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EscolherCarDoPontoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(MarcarPontoCommand request, CancellationToken cancellationToken)
    {
        var (ponto, erros) = regras.Ler(request.Lat, request.Lon, request.Precisao, request.MarcadoEm, request.Nota, request.Envio, relogio.Agora);
        if (ponto is null) return new Erros().Juntar(erros).Falha<AvisoDto>();
        var r = await local.MarcarAsync(usuario.Id, ponto, relogio.Agora, cancellationToken);
        var t = regras.Textos;
        var titulo = !r.Novo ? t.AvisoRepetido : r.Situacao switch
        {
            SituacaoLocal.Consultado => t.AvisoConsultado,
            SituacaoLocal.Escolher => t.AvisoEscolher,
            SituacaoLocal.Nenhum => t.AvisoNenhum,
            _ => t.AvisoEsperando,
        };
        return Resposta(r, titulo, r.Novo && r.Situacao == SituacaoLocal.Esperando ? r.Motivo : null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(BuscarPontoDeNovoCommand request, CancellationToken cancellationToken)
    {
        if (await DoUsuarioAsync(request.LocalId, cancellationToken) is not { } ponto) return NaoEncontrado();
        var r = await local.BuscarAsync(ponto, relogio.Agora, cancellationToken);
        var t = regras.Textos;
        return r.Situacao switch
        {
            SituacaoLocal.Consultado => Resposta(r, t.AvisoConsultado, null),
            SituacaoLocal.Esperando => Resposta(r, t.AvisoEsperando, r.Motivo),
            _ => Resposta(r, regras.NomeSituacao(r.Situacao), null),
        };
    }

    public async Task<BaseResult<AvisoDto>> Handle(EscolherCarDoPontoCommand request, CancellationToken cancellationToken)
    {
        if (await DoUsuarioAsync(request.LocalId, cancellationToken) is not { } ponto) return NaoEncontrado();
        var t = regras.Textos;
        if (ponto.Situacao == SituacaoLocal.Consultado)
            return Resposta(new ResultadoLocal(ponto.Id, ponto.Situacao, ponto.ConsultaId, Novo: false), t.AvisoConsultado, null);
        if (await local.EscolherAsync(ponto, request.Codigo, relogio.Agora, cancellationToken) is not { } r)
            return Erros.Campo<AvisoDto>("codigo", t.ErroEscolha);
        return r.Situacao == SituacaoLocal.Consultado ? Resposta(r, t.AvisoConsultado, null) : Resposta(r, t.AvisoEsperando, r.Motivo);
    }

    private async Task<ConsultaLocal?> DoUsuarioAsync(Guid id, CancellationToken cancelamento) =>
        await repositorio.ObterAsync(id, cancelamento) is { } p && p.UsuarioId == usuario.Id ? p : null;

    private static BaseResult<AvisoDto> NaoEncontrado() => BaseResult<AvisoDto>.NaoEncontrado("Ponto não encontrado.");

    private BaseResult<AvisoDto> Resposta(ResultadoLocal r, string titulo, string? detalhe)
    {
        var consultou = r.Situacao == SituacaoLocal.Consultado && r.ConsultaId is not null;
        var link = consultou ? new LinkDoAvisoDto(regras.Textos.AvisoConsultado, $"/consulta/{r.ConsultaId}")
            : new LinkDoAvisoDto(regras.Textos.DetalheTitulo, PontoLink(r.LocalId));
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe, JaRegistrado: !r.Novo,
            Id: (consultou ? r.ConsultaId!.Value : r.LocalId).ToString(), Link: link), titulo);
    }

    private static string PontoLink(Guid id) => $"/consulta/local/{id}";
}
