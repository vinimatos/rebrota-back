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
/// A medida do capim na tela da lotação (porta de <c>OnPost</c> e <c>OnPostTirar</c> de <c>Autonomia/Lotacao</c>): grava a
/// medida de um pasto, pela altura do produtor (a mesma do "Medir o capim" do pasto, gravada nos dois lugares; convertida em kg pelos parâmetros do pasto, <see cref="ServicoCapimPelaAltura"/>)
/// ou pelos kg de capim seco por tarefa do técnico (o reenvio do mesmo <c>envio</c> não grava de novo), e tira a lançada por engano.
/// </summary>
public sealed class LotacaoCommandHandlers(ContextoDaFazenda contexto, RepositorioAreas areas, RepositorioLotacao repositorio, Frases frases,
    IUsuarioAtual usuario, Relogio relogio, RepositorioParametrosPasto parametros, RepositorioCapim capim, RepositorioHoraDeMudar mudanca) :
    IRequestHandler<MedirCapimDaLotacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarMedidaDaLotacaoCommand, BaseResult<AvisoDto>>
{
    /// <summary>A tela da lotação, com a mesma data, no bloco do capim.</summary>
    private string Volta(DateOnly? ate) => $"/fazenda/{contexto.Id}/lotacao{(ate is { } a ? $"?ate={a:yyyy-MM-dd}" : "")}#capim";

    public async Task<BaseResult<AvisoDto>> Handle(MedirCapimDaLotacaoCommand request, CancellationToken cancelamento)
    {
        var t = frases.Lotacao;
        var pastos = (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa).ToList();
        // Com os kg digitados vale a medida do técnico; sem eles, a do produtor pela altura
        var doTecnico = !string.IsNullOrWhiteSpace(request.Kg);
        var kg = Numeros.Ler(request.Kg);
        var erros = new Erros()
            .Se(request.Pasto is not { } pasto || pastos.All(p => p.Id != pasto), "pasto", t.ErroPasto)
            .Se(doTecnico && (kg is not { } valor || valor < 0 || valor > 100000), "kg", t.ErroKg)
            .Se(request.Data is null || request.Data > relogio.Hoje, "data", t.ErroData)
            .Se(request.Observacao?.Length > 300, "observacao", "Use até 300 letras.");
        // A medida do produtor: as mesmas três perguntas do "Medir o capim" do pasto (escala única)
        var respostas = doTecnico ? null : RespostasDoCapim.Ler(request.Altura, request.Cobertura, request.Estado, frases.Capim, erros);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var link = new LinkDoAvisoDto(t.Titulo, Volta(request.Ate));
        bool gravou;
        if (respostas is var (altura, cobertura, estado))
        {
            // Grava também a medida do pasto (o lembrete de 15 dias da tela do pasto), com o lote que está nele
            var lotes = await mudanca.LotesNoPastoAsync(request.Pasto!.Value, cancelamento);
            gravou = await capim.RegistrarMedidaDoCapimAsync(contexto.Id, request.Pasto!.Value, request.Data!.Value, altura, cobertura, estado,
                ServicoCapimPelaAltura.Estimar(altura, cobertura, await parametros.ParametrosAsync(cancelamento)), lotes.Count > 0 ? lotes[0].Id : null,
                null, request.Observacao, usuario.Id, request.Envio, cancelamento) is not null;
        }
        else
            gravou = await repositorio.RegistrarMedidaAsync(contexto.Id, request.Pasto!.Value, request.Data!.Value, Math.Round(kg!.Value, 1),
                request.Observacao, usuario.Id, request.Envio, cancelamento);
        if (!gravou)
            return BaseResult<AvisoDto>.CreateSuccess(new(t.MedidaJaGravada, JaRegistrado: true, Link: link), t.MedidaJaGravada);
        return BaseResult<AvisoDto>.CreateSuccess(new(t.MedidaGravada, Destaque: t.MedidaGravada, Link: link), t.MedidaGravada);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarMedidaDaLotacaoCommand request, CancellationToken cancelamento)
    {
        if (!await repositorio.CancelarMedidaAsync(contexto.Id, request.Medida, usuario.Id, cancelamento))
            return BaseResult<AvisoDto>.NaoEncontrado("Medida não encontrada.");
        var t = frases.Lotacao;
        return BaseResult<AvisoDto>.CreateSuccess(new(t.MedidaTirada, Link: new(t.Titulo, Volta(request.Ate))), t.MedidaTirada);
    }
}

/// <summary>Os cenários guardados do simulador (porta de <c>OnPostGuardar</c> e <c>OnPostTirar</c> de <c>Simulador/Index</c>).</summary>
public sealed class SimuladorCommandHandlers(ContextoDaFazenda contexto, SimuladorDaFazenda simulador, RepositorioCenarios cenarios, IUsuarioAtual usuario) :
    IRequestHandler<GuardarCenarioCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarCenarioCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(GuardarCenarioCommand request, CancellationToken cancelamento)
    {
        var s = await simulador.MontarAsync(contexto.Fazenda, request.Premissas, cancelamento);
        await cenarios.GuardarAsync(contexto.Id, s.Consulta, s.Resumo, usuario.Id, cancelamento);
        const string titulo = "Cenário guardado.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, "Ele fica na lista abaixo para comparar depois com o que aconteceu.",
            Link: new("Ver os cenários guardados", $"/fazenda/{contexto.Id}/simulador?{s.Consulta}#guardados")), titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarCenarioCommand request, CancellationToken cancelamento)
    {
        if (!await cenarios.TirarAsync(contexto.Id, request.Cenario, cancelamento)) return BaseResult<AvisoDto>.NaoEncontrado("Cenário não encontrado.");
        const string titulo = "Cenário tirado da lista.";
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo), titulo);
    }
}

/// <summary>
/// Os avisos do mercado (porta de <c>OnPostPedirAvisos</c> e <c>OnPostPararAvisos</c> de <c>Mercado/Index</c>): cada pessoa
/// pede para si; só o dono e a equipe da fazenda (o suporte não pede em nome de ninguém: 404).
/// </summary>
public sealed class AvisosDoMercadoCommandHandlers(ContextoDaFazenda contexto, RepositorioAvisosDoMercado avisos, Frases frases, IUsuarioAtual usuario) :
    IRequestHandler<PedirAvisosDoMercadoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PararAvisosDoMercadoCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Fazenda não encontrada.";

    public async Task<BaseResult<AvisoDto>> Handle(PedirAvisosDoMercadoCommand request, CancellationToken cancelamento)
    {
        if (!contexto.Fazenda.EhDaFazenda(usuario.Id)) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var t = frases.Mercado.Avisos;
        return await avisos.PedirAsync(contexto.Id, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new(t.Pedido), t.Pedido)
            : BaseResult<AvisoDto>.CreateSuccess(new(t.JaPedido, JaRegistrado: true), t.JaPedido);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PararAvisosDoMercadoCommand request, CancellationToken cancelamento)
    {
        if (!contexto.Fazenda.EhDaFazenda(usuario.Id)) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        await avisos.PararAsync(contexto.Id, usuario.Id, cancelamento);
        var t = frases.Mercado.Avisos;
        return BaseResult<AvisoDto>.CreateSuccess(new(t.Parado), t.Parado);
    }
}
