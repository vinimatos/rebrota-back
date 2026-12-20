using System.Globalization;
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
using static Rebrota.Api.Application.Servicos.DadosMapa;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// O mapa de "Meus pastos" (porta do mapa do <c>Fazenda/Pastos</c>): cada área pintada pela situação, com o número fixo
/// do pasto em cima, o nome e o tamanho no toque, as represas em azul e a legenda só com o que aparece.
/// </summary>
public sealed class MapaDosPastosQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas,
    ServicoPainel painel, LeituraDoPastoService regra, RepositorioDivisao divisao, ServicoDivisao regraDivisao, Relogio relogio)
    : IRequestHandler<MapaDosPastosQuery, BaseResult<JsonObject>>
{
    public async Task<BaseResult<JsonObject>> Handle(MapaDosPastosQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var dados = (await painel.DaFazendaAsync(id, hoje, cancelamento)).Where(d => d.Area.Tipo != TipoArea.Represa).ToList();
        var situacoes = dados.Select(d => d.Situacao).ToList();
        var contorno = await fazendas.ContornoAsync(id, cancelamento);
        if (situacoes.Count == 0)
            return BaseResult<JsonObject>.CreateSuccess(Montar(contorno, [], new Dictionary<Guid, Selo>(), comLink: true, fazendaId: id), "Mapa dos pastos.");

        var resumo = regra.Resumir(situacoes, hoje);
        var aguardando = (await divisao.PartesAguardandoAsync(id, cancelamento)).Select(p => p.ParteId).ToHashSet();
        var numeros = dados.Where(d => d.Area.Numero is not null).ToDictionary(d => d.Area.Id, d => d.Area.Numero!.Value);
        // Quando duas etiquetas se encostam, fica a do pasto que vem primeiro nos cartões (o que pede mais atenção)
        var ordem = situacoes.Select((s, i) => (s.AreaId, i)).ToDictionary(x => x.AreaId, x => x.i);
        var (represas, _) = await painel.RepresasAsync(id, hoje, contexto.VeGado, cancelamento);
        var desenhos = (await areas.DesenhosAsync(dados.Select(d => d.Area.Id), cancelamento)).OrderBy(d => ordem.GetValueOrDefault(d.Id, int.MaxValue));
        var desenhosRepresas = await areas.DesenhosAsync(represas.Select(r => r.AreaId), cancelamento);
        var mapa = Montar(contorno, desenhos, situacoes.ToDictionary(s => s.AreaId, s => s.Selo), comLink: true,
            rotulos: aguardando.Count == 0 ? null : situacoes.ToDictionary(s => s.AreaId, s => aguardando.Contains(s.AreaId) ? regraDivisao.Selo : s.Selo.Nome()),
            represas: desenhosRepresas.Select(d => (d, represas.First(r => r.AreaId == d.Id).Selo())),
            fazendaId: id, tarefas: situacoes.ToDictionary(s => s.AreaId, s => Formatos.Tarefas(s.Tarefas)),
            dataLeitura: resumo.UltimaFoto is { } foto ? Formatos.Data(foto, hoje) : null, renomear: !contexto.SoLeitura,
            marcadores: numeros.ToDictionary(n => n.Key, n => n.Value.ToString(CultureInfo.InvariantCulture)));
        return BaseResult<JsonObject>.CreateSuccess(mapa, "Mapa dos pastos.");
    }
}

/// <summary>
/// "O que mudou" (porta do <c>Fazenda/Mudou</c>): o período e o resumo primeiro, os pastos em grupos (os mais secos
/// primeiro) e o mapa para comparar as duas fotos (ou pintado pela mudança).
/// </summary>
public sealed class MudouQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas,
    ComparacaoDaFazenda comparacao, ServicoMudancaDoPasto regra, Relogio relogio, Frases frases) : IRequestHandler<MudouQuery, BaseResult<MudouDto>>
{
    public const string VerComparar = "comparar", VerMudanca = "mudanca";

    public async Task<BaseResult<MudouDto>> Handle(MudouQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var ver = request.Ver == VerMudanca ? VerMudanca : VerComparar;
        var dados = await comparacao.MontarAsync(id, request.De, request.Ate, request.Atalho, contexto.VeGado, hoje, cancelamento);
        if (dados.Comparacao is not { } c)
            return BaseResult<MudouDto>.CreateSuccess(new MudouDto(hoje, contexto.VeGado, dados.Areas.Count == 0, dados.Fotos, null, false, [],
                new Dictionary<Guid, int>(), ver, null, [], regra.ExplicaVerde()), "O que mudou.");

        var grupos = regra.AgruparComTitulos(c.Pastos);
        var numeros = dados.Areas.Where(d => d.Area.Numero is not null).ToDictionary(d => d.Area.Id, d => d.Area.Numero!.Value);
        // No mapa, quando duas etiquetas se encostam, fica a do pasto que pede mais atenção (a ordem dos grupos)
        var ordem = grupos.SelectMany(g => g.Pastos).Concat(c.Caatinga).ToList();
        var posicao = ordem.Select((m, i) => (m.AreaId, i)).ToDictionary(x => x.AreaId, x => x.i);
        var todas = ordem.ToDictionary(m => m.AreaId);
        var tarefas = dados.Areas.ToDictionary(d => d.Area.Id, d => Formatos.Tarefas(d.Area.Tarefas));
        var desenhos = await areas.DesenhosAsync(todas.Keys, cancelamento);
        var pintadas = desenhos.OrderBy(d => posicao[d.Id])
            .Select(d => Pintar(ver, c, d, todas[d.Id], numeros.TryGetValue(d.Id, out var n) ? n : null, tarefas.GetValueOrDefault(d.Id))).ToList();
        var presentes = pintadas.SelectMany(p => new[] { p.Cor, p.CorAntes }).OfType<string>().ToHashSet();
        var legenda = (ver == VerMudanca
                ? Enum.GetValues<Mudanca>().Select(x => new LegendaDto(CorMudanca(x), $"{x.Seta()} {x.Nome()}"))
                : Enum.GetValues<Selo>().Select(x => new LegendaDto(CorMapa(x), x == Selo.SemDados ? "Sem foto boa ou sem o normal da época" : x.Nome())))
            .Where(l => presentes.Contains(l.Cor)).DistinctBy(l => l.Cor).ToList();
        var comparar = ver == VerComparar ? new ComparacaoNoMapa(Curta(c.De), Curta(c.Ate), frases.Mudou.CompararArraste) : null;
        var mapa = MontarPintado(await fazendas.ContornoAsync(id, cancelamento), pintadas, comparar);
        return BaseResult<MudouDto>.CreateSuccess(new MudouDto(hoje, contexto.VeGado, dados.Areas.Count == 0, dados.Fotos, c,
            ServicoMudancaDoPasto.TemAnoPassado(dados.Fotos, c.Ate), grupos, numeros, ver, mapa, legenda, regra.ExplicaVerde()), "O que mudou.");
    }

    /// <summary>
    /// O pasto no mapa: na mudança, a cor e a seta dela; comparando, a situação para a época em cada foto (a cor da
    /// primeira à esquerda da barra, a da segunda à direita) e, no balão, as duas.
    /// </summary>
    private static AreaPintada Pintar(string ver, ComparacaoDeFotos c, DesenhoArea desenho, MudancaDaArea m, int? numero, string? tamanho)
    {
        if (ver == VerMudanca)
            return new(desenho, $"{m.Mudanca.Seta()} {m.Mudanca.Nome()}", CorMudanca(m.Mudanca), tamanho,
                m.Mudanca == Mudanca.SemFoto ? $"{numero}" : $"{numero} {m.Mudanca.Seta()}".Trim());
        static string Situacao(Selo? selo, double? verde) =>
            verde is null ? "sem foto boa" : selo is { } s && s != Selo.SemDados ? s.Nome() : "sem o normal da época ainda";
        var rotulo = $"{Curta(c.De)}: {Situacao(m.EpocaAntes, m.VerdeAntes)} · {Curta(c.Ate)}: {Situacao(m.EpocaDepois, m.VerdeDepois)}";
        return new(desenho, rotulo, CorMapa(m.EpocaDepois ?? Selo.SemDados), tamanho, $"{numero}", CorMapa(m.EpocaAntes ?? Selo.SemDados));
    }

    /// <summary>A data curta dos lados da barra e das abas ("8 nov").</summary>
    public static string Curta(DateOnly d) => $"{d.Day} {Datas.MesesCurtos[d.Month - 1]}";

    /// <summary>
    /// Escala divergente no mapa, nos tons de <see cref="DadosMapa.CorMapa"/> (que aparecem em cima da foto do satélite):
    /// verde para mais verde, branco para parecido, âmbar para mais seco e vermelho para bem mais seco; sem foto, só o
    /// contorno tracejado.
    /// </summary>
    public static string CorMudanca(Mudanca mudanca) => mudanca switch
    {
        Mudanca.BemMaisVerde => "#15803d",
        Mudanca.MaisVerde => "#4ade80",
        Mudanca.Parecido => DadosMapa.CorMapa(Selo.Normal),
        Mudanca.MaisSeco => DadosMapa.CorMapa(Selo.Atencao),
        Mudanca.BemMaisSeco => DadosMapa.CorMapa(Selo.Critico),
        _ => DadosMapa.CorSemFoto,
    };
}

/// <summary>"Nomes dos pastos" (porta do <c>Fazenda/Nomes</c>): o mapa com o nome de cada área e um campo por área.</summary>
public sealed class NomesQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas)
    : IRequestHandler<NomesQuery, BaseResult<NomesDto>>
{
    public async Task<BaseResult<NomesDto>> Handle(NomesQuery request, CancellationToken cancelamento)
    {
        var lista = await AreasAsync(areas, contexto.Id, cancelamento);
        var desenhos = await areas.DesenhosAsync(lista.Select(a => a.Id), cancelamento);
        var mapa = MontarDivisao(await fazendas.ContornoAsync(contexto.Id, cancelamento), desenhos.Select(d =>
        {
            var area = lista.First(a => a.Id == d.Id);
            var cor = area.Tipo == TipoArea.Represa ? CorDaAgua : area.Id == request.Area ? CorAlvo : CorParte1;
            return new AreaNoMapa(area.Nome, Formatos.Tarefas(area.TarefasNaTela), cor, d.GeoJson, $"#nome-{area.Id}", RotuloLink: "Mudar o nome",
                Id: area.Id);
        }), linha: null, marcar: false);
        return BaseResult<NomesDto>.CreateSuccess(new NomesDto(
            [.. lista.Select(a => new NomeDaAreaDto(a.Id, a.Nome, Formatos.Tarefas(a.TarefasNaTela), a.Tipo))], mapa, contexto.EmNomeDe), "Nomes dos pastos.");
    }

    /// <summary>Pastos primeiro, depois as represas; cada grupo pelo nome.</summary>
    public static async Task<IReadOnlyList<Area>> AreasAsync(RepositorioAreas areas, Guid fazendaId, CancellationToken cancelamento) =>
        [.. (await areas.ListarDoProdutorAsync(fazendaId, cancelamento))
            .OrderBy(a => a.Tipo == TipoArea.Represa).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase)];
}

/// <summary>"Medir" (porta do <c>Fazenda/Medir</c>): os pastos de hoje só de referência; cada toque é um canto da medida.</summary>
public sealed class MedirQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas)
    : IRequestHandler<MedirQuery, BaseResult<JsonObject>>
{
    public async Task<BaseResult<JsonObject>> Handle(MedirQuery request, CancellationToken cancelamento)
    {
        var ativas = await areas.ListarDoProdutorAsync(contexto.Id, cancelamento);
        var desenhos = await areas.DesenhosAsync(ativas.Select(a => a.Id), cancelamento);
        var mapa = MontarDivisao(await fazendas.ContornoAsync(contexto.Id, cancelamento), desenhos.Select(d =>
        {
            var area = ativas.First(a => a.Id == d.Id);
            return new AreaNoMapa(area.Nome, Formatos.Tarefas(area.TarefasNaTela), area.Tipo == TipoArea.Represa ? CorDaAgua : CorReferencia, d.GeoJson, Foco: true);
        }), linha: null, marcar: false, medir: true);
        return BaseResult<JsonObject>.CreateSuccess(mapa, "Medir.");
    }
}
