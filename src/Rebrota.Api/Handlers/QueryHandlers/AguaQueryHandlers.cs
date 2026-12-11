using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// "Água": uma ficha por represa, com como está a água, até quando deve durar sem chuva (sempre com faixa), o histórico
/// mês a mês, a comparação com o ano anterior e o que o produtor informa (porta do <c>Fazenda/Agua</c>).
/// </summary>
public sealed class AguaQueryHandler(ContextoDaFazenda contexto, Relogio relogio, ServicoPainel painel, ServicoRepresa regraAgua,
    RepositorioAgua agua, RepositorioMelhorias melhorias, RepositorioLotacao lotacao) : IRequestHandler<AguaQuery, BaseResult<AguaDto>>
{
    public async Task<BaseResult<AguaDto>> Handle(AguaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var (represas, lotes) = await painel.RepresasAsync(id, hoje, contexto.VeGado, cancelamento);
        var pastos = await agua.PastosDasRepresasAsync(id, cancelamento);
        var ordenadas = represas.Select(r => r with { Pasto = pastos.GetValueOrDefault(r.AreaId) })
            .OrderBy(r => OrdemDaAgua(r.Nivel)).ThenBy(r => r.Nome).ToList();
        var noMeio = await agua.RepresasNoMeioDoPastoAsync(id, cancelamento);
        var limpezas = await melhorias.LimpezasAsync(id, cancelamento);
        var dto = new AguaDto(hoje, ObterFazendaQueryHandler.Acesso(contexto.Fazenda, contexto.Acesso), contexto.VeGado,
            ordenadas.Count(r => r.Nivel is NivelAgua.Acabando or NivelAgua.Seca or NivelAgua.Atencao),
            [.. ordenadas.Select(r => new RepresaNaAguaDto(r, r.Selo(), regraAgua.CompararComAnoPassado(r.Espelho), noMeio.Contains(r.AreaId),
                limpezas.GetValueOrDefault(r.AreaId)))],
            lotes, await agua.TiradasAsync(id, cancelamento), await lotacao.AguaSalobraAsync(id, cancelamento));
        return BaseResult<AguaDto>.CreateSuccess(dto, "Água da fazenda.");
    }

    /// <summary>A que pede mais atenção primeiro.</summary>
    public static int OrdemDaAgua(NivelAgua nivel) => nivel switch
    {
        NivelAgua.Acabando => 0, NivelAgua.Seca => 1, NivelAgua.Atencao => 2, NivelAgua.Boa => 3, _ => 4,
    };
}

public sealed class NovaRepresaQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas)
    : IRequestHandler<NovaRepresaQuery, BaseResult<NovaRepresaDto>>
{
    public async Task<BaseResult<NovaRepresaDto>> Handle(NovaRepresaQuery request, CancellationToken cancelamento)
    {
        var pastos = await PastosAsync(areas, contexto.Id, cancelamento);
        var mapa = await MapaDaFazenda.MontarAsync(fazendas, areas, contexto.Id, [], cancelamento);
        return BaseResult<NovaRepresaDto>.CreateSuccess(new NovaRepresaDto(
            [.. pastos.Select(p => new PastoDaRepresaDto(p.Id, p.Nome, p.Numero))], mapa, Guid.NewGuid(), contexto.EmNomeDe), "Represa nova.");
    }

    /// <summary>Os pastos (e caatinga, piquete) ativos, onde a represa pode ficar, pelo número e pelo nome.</summary>
    public static async Task<IReadOnlyList<Area>> PastosAsync(RepositorioAreas areas, Guid fazendaId, CancellationToken cancelamento) =>
        [.. (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo != TipoArea.Represa)
            .OrderBy(a => a.Numero ?? int.MaxValue).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase)];
}

public sealed class MarcarRepresaQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioAgua agua)
    : IRequestHandler<MarcarRepresaQuery, BaseResult<MarcarRepresaDto>>
{
    public async Task<BaseResult<MarcarRepresaDto>> Handle(MarcarRepresaQuery request, CancellationToken cancelamento)
    {
        // A represa do satélite tem o desenho de verdade e não passa por aqui
        if (await agua.RepresaInformadaAsync(contexto.Id, request.RepresaId, cancelamento) is not { } informada)
            return BaseResult<MarcarRepresaDto>.NaoEncontrado("Represa não encontrada.");
        var mapa = await MapaDaFazenda.MontarAsync(fazendas, areas, contexto.Id, [], cancelamento);
        return BaseResult<MarcarRepresaDto>.CreateSuccess(
            new MarcarRepresaDto(request.RepresaId, informada.Nome, informada.Ponto, mapa, contexto.EmNomeDe), "Marcar a represa.");
    }
}

public sealed class QualidadeAguaQueryHandler(ContextoDaFazenda contexto, Relogio relogio, RepositorioVendaEComida analises,
    RepositorioAreas areas, RepositorioManutencao manutencao) : IRequestHandler<QualidadeAguaQuery, BaseResult<QualidadeAguaDto>>
{
    public async Task<BaseResult<QualidadeAguaDto>> Handle(QualidadeAguaQuery request, CancellationToken cancelamento) =>
        BaseResult<QualidadeAguaDto>.CreateSuccess(new QualidadeAguaDto(relogio.Hoje, contexto.SoLeitura,
            await analises.AnalisesAsync(contexto.Id, cancelamento), await FontesAsync(areas, manutencao, contexto.Id, cancelamento), Guid.NewGuid()),
            "Qualidade da água.");

    /// <summary>As fontes: "r:{área}" para represa, "e:{estrutura}" para a fonte da manutenção.</summary>
    public static async Task<IReadOnlyList<FonteDeAguaDto>> FontesAsync(RepositorioAreas areas, RepositorioManutencao manutencao, Guid fazendaId,
        CancellationToken cancelamento)
    {
        var represas = (await areas.ListarDoProdutorAsync(fazendaId, cancelamento)).Where(a => a.Tipo == TipoArea.Represa);
        var estruturas = (await manutencao.EstruturasAsync(fazendaId, cancelamento)).Where(e => e.Tipo.FonteDeAgua());
        return [.. represas.Select(r => new FonteDeAguaDto($"r:{r.Id}", r.Nome)), .. estruturas.Select(e => new FonteDeAguaDto($"e:{e.Id}", e.Nome))];
    }
}

/// <summary>
/// "Mapa para enviar": a fazenda como está dividida hoje (as cercas, o nome e o tamanho de cada pasto, a lista embaixo),
/// para a imagem e o PDF que o aparelho monta e a pessoa manda no WhatsApp (porta do <c>Fazenda/Mapa</c>).
/// </summary>
public sealed class MapaParaEnviarQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas, Relogio relogio)
    : IRequestHandler<MapaParaEnviarQuery, BaseResult<MapaParaEnviarDto>>
{
    public async Task<BaseResult<MapaParaEnviarDto>> Handle(MapaParaEnviarQuery request, CancellationToken cancelamento)
    {
        var fazenda = contexto.Fazenda;
        var hoje = relogio.Hoje;
        // Pastos primeiro, depois as represas; cada grupo pelo nome
        var lista = (await areas.ListarDoProdutorAsync(fazenda.Id, cancelamento))
            .OrderBy(a => a.Tipo == TipoArea.Represa).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        var desenhos = (await areas.DesenhosAsync(lista.Select(a => a.Id), cancelamento)).ToDictionary(d => d.Id);
        var rotulos = (await areas.RotulosAsync(lista.Select(a => a.Id), cancelamento)).ToDictionary(r => r.Id);
        var noMapa = lista.Where(a => desenhos.ContainsKey(a.Id)).Select(a =>
        {
            var rotulo = rotulos.GetValueOrDefault(a.Id);
            return new AreaNoMapaParaEnviarDto(a.Id, a.Nome, Formatos.Tarefas(a.TarefasNaTela), a.Tipo == TipoArea.Represa ? "agua" : "pasto",
                a.Tipo.Nome(), string.IsNullOrEmpty(desenhos[a.Id].GeoJson) ? null : JsonNode.Parse(desenhos[a.Id].GeoJson),
                rotulo is null ? null : new RotuloNoMapaDto(rotulo.Lon, rotulo.Lat, rotulo.RaioMetros));
        }).ToList();
        var contorno = await fazendas.ContornoAsync(fazenda.Id, cancelamento);
        var local = string.IsNullOrWhiteSpace(fazenda.Municipio) ? "" : $"{fazenda.Municipio} – {fazenda.Uf}";
        var pastos = lista.Count(a => a.Tipo != TipoArea.Represa);
        var subtitulo = string.Join(" · ", new[] { local, Formatos.Tarefas(fazenda.TarefasNaTela), $"{pastos} {(pastos == 1 ? "pasto" : "pastos")}" }
            .Where(t => !string.IsNullOrWhiteSpace(t)));
        return BaseResult<MapaParaEnviarDto>.CreateSuccess(new MapaParaEnviarDto(fazenda.Nome, subtitulo,
            $"Mapa de {hoje.Day} de {Datas.NomeDoMes(hoje.Month)} de {hoje.Year}", contorno is null ? null : JsonNode.Parse(contorno), noMapa,
            $"Mapa {fazenda.Nome} {hoje:dd-MM-yyyy}"), "Mapa para enviar.");
    }
}
