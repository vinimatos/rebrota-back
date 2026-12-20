using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;
using static Rebrota.Api.Application.Servicos.DadosMapa;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>"Separar pastos", a escolha (porta do <c>OnGet</c> de <c>Fazenda/Dividir</c> sem área).</summary>
public sealed class DividirQueryHandler(ContextoDaFazenda contexto, CercasDaFazenda cercas, RepositorioAreas areas, RepositorioDivisao divisao,
    ServicoDivisao regra, Relogio relogio) : IRequestHandler<DividirQuery, BaseResult<DividirDto>>
{
    public async Task<BaseResult<DividirDto>> Handle(DividirQuery request, CancellationToken cancelamento)
    {
        var feitas = (await divisao.DaFazendaAsync(contexto.Id, cancelamento)).Where(d => d.Editavel).ToList();
        var divisiveis = (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Where(a => a.Tipo != Core.Dominio.TipoArea.Represa).ToList();
        var comecadas = await divisao.RascunhosAsync(contexto.Id, cancelamento);
        var desenhos = await areas.DesenhosAsync(divisiveis.Select(a => a.Id), cancelamento);
        var mapa = await cercas.MapaAsync(desenhos.Select(d => new AreaNoMapa(d.Nome, Formatos.Tarefas(divisiveis.First(a => a.Id == d.Id).TarefasNaTela),
            CorAlvo, d.GeoJson, $"/fazenda/{contexto.Id}/dividir/{d.Id}", RotuloLink: "Separar esta área")), linha: null, marcar: false,
            cancelamento: cancelamento);
        return BaseResult<DividirDto>.CreateSuccess(new(
            [.. divisiveis.Select(CercasDaFazenda.Pasto)],
            [.. feitas.Select(CercasDaFazenda.Divisao)],
            [.. comecadas.Select(c => new CercaComecadaDto(c.AreaId, c.AreaNome, cercas.Dia(c.AtualizadoEm), c.UsuarioNome))],
            mapa, regra.Configuracao.TarefasMinimas, regra.Configuracao.AprovacaoAutomatica,
            divisiveis.Count == 1 && feitas.Count == 0 ? divisiveis[0].Id : null, contexto.EmNomeDe, relogio.Hoje), "Separar pastos.");
    }
}

/// <summary>
/// "Separar pastos", a marcação (porta do <c>MontarMarcacao</c> de <c>Fazenda/Dividir</c>): começando do zero, a cerca
/// começada que estiver guardada volta.
/// </summary>
public sealed class MarcarDivisaoQueryHandler(ContextoDaFazenda contexto, CercasDaFazenda cercas, RepositorioDivisao divisao, ServicoDivisao regra)
    : IRequestHandler<MarcarDivisaoQuery, BaseResult<MarcarDivisaoDto>>
{
    public async Task<BaseResult<MarcarDivisaoDto>> Handle(MarcarDivisaoQuery request, CancellationToken cancelamento)
    {
        if (await cercas.AlvoDaDivisaoAsync(request.AreaId, request.Refazer, cancelamento) is not { } achado)
            return BaseResult<MarcarDivisaoDto>.NaoEncontrado("Área não encontrada.");
        var (alvo, substituida) = achado;
        string? linha = null, retomada = null;
        if (substituida is null && await divisao.RascunhoAsync(alvo.Id, cancelamento) is { } rascunho
            && ServicoDivisao.LerRascunho(rascunho.Linha) is { } pontos)
        {
            linha = ServicoDivisao.LinhaParaCampo(pontos);
            retomada = $"Continuando a cerca começada em {cercas.Quando(rascunho.AtualizadoEm)} por {rascunho.UsuarioNome}. Para marcar do zero, toque em Recomeçar.";
        }
        var mapa = await cercas.MapaAsync(await cercas.ReferenciaDaDivisaoAsync(alvo, substituida, cancelamento), linha, marcar: true,
            cancelamento: cancelamento);
        return BaseResult<MarcarDivisaoDto>.CreateSuccess(new(CercasDaFazenda.Pasto(alvo), mapa, linha, retomada,
            substituida is null ? null : CercasDaFazenda.Divisao(substituida), regra.Configuracao.TarefasMinimas, regra.Configuracao.AprovacaoAutomatica,
            contexto.EmNomeDe), alvo.Nome);
    }
}

/// <summary>"Tirar cerca" e "Mudar cerca de lugar", a escolha dos dois pastos (porta do <c>MontarEscolha</c>).</summary>
public sealed class EscolherCercaQueryHandler(CercasDaFazenda cercas, ServicoDivisao regra)
    : IRequestHandler<EscolherCercaQuery, BaseResult<EscolherCercaDto>>
{
    public async Task<BaseResult<EscolherCercaDto>> Handle(EscolherCercaQuery request, CancellationToken cancelamento)
    {
        var pastos = await cercas.PastosAsync(cancelamento);
        var escolhidos = CercasDaFazenda.LerPar(request.Cerca) ?? [.. request.Areas];
        return BaseResult<EscolherCercaDto>.CreateSuccess(
            await cercas.EscolhaAsync(pastos, escolhidos, regra.Configuracao.TarefasMinimas, cancelamento), "Escolha a cerca.");
    }
}
