using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.CommandHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Planta;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// Melhorias e obras (porta de <c>Melhorias/Index</c>): o que o produtor quer construir ou mudar na fazenda, primeiro o
/// que está em obra, depois o orçado, as ideias e as prontas; as arquivadas à parte. O vaqueiro vê, sem os valores.
/// </summary>
public sealed class MelhoriasQueryHandler(ContextoDaFazenda contexto, RepositorioMelhorias melhorias, Frases frases, Relogio relogio)
    : IRequestHandler<MelhoriasQuery, BaseResult<MelhoriasDto>>
{
    public async Task<BaseResult<MelhoriasDto>> Handle(MelhoriasQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Melhorias;
        var veDinheiro = contexto.VeDinheiro;
        MelhoriaNaListaDto Dto(Melhoria m)
        {
            // "Balança · para março · 3 peças no mapa"
            var linha = string.Join(" · ", new[]
            {
                m.Tipo.Nome() == m.Nome ? null : m.Tipo.Nome(),
                m.Situacao == SituacaoMelhoria.Pronto ? null : ServicoMelhorias.PrevisaoEmPalavras(m.Previsao, hoje, t),
                m.Pecas switch { 0 => t.SemPecas, 1 => t.UmaPeca, var n => Frases.Preencher(t.Pecas, ("n", n)) },
            }.Where(p => p is not null));
            var dinheiro = !veDinheiro || (m.Orcado == 0 && m.Gasto == 0) ? null
                : m.Gasto > 0 ? ServicoMelhorias.GastoEmPalavras(m.Gasto, m.Orcado, t)
                : Frases.Preencher(t.TotalOrcado, ("valor", Numeros.Reais(m.Orcado)));
            return new(m.Id, m.Nome, m.Tipo, m.Tipo.Nome(), m.Situacao, m.Situacao.Nome(), linha, dinheiro, m.Arquivada, $"/fazenda/{id}/melhorias/{m.Id}");
        }
        var todas = await melhorias.ListarAsync(id, cancelamento);
        return BaseResult<MelhoriasDto>.CreateSuccess(new(hoje, contexto.SoLeitura, veDinheiro,
            [.. ServicoMelhorias.Ordenar(todas.Where(m => !m.Arquivada)).Select(Dto)], [.. ServicoMelhorias.Ordenar(todas.Where(m => m.Arquivada)).Select(Dto)],
            $"/fazenda/{id}/melhorias/nova"));
    }
}

/// <summary>Planejar melhoria (porta do <c>OnGet</c> de <c>Melhorias/Nova</c>): vindo da ficha da represa, a limpeza já vem escolhida.</summary>
public sealed class NovaMelhoriaQueryHandler(ContextoDaFazenda contexto, RepositorioAreas areas) : IRequestHandler<NovaMelhoriaQuery, BaseResult<NovaMelhoriaDto>>
{
    public static async Task<IReadOnlyList<Area>> RepresasAsync(RepositorioAreas areas, Guid id, CancellationToken cancelamento) =>
        [.. (await areas.ListarDoProdutorAsync(id, cancelamento)).Where(a => a.Tipo == TipoArea.Represa).OrderBy(a => a.Nome)];

    public async Task<BaseResult<NovaMelhoriaDto>> Handle(NovaMelhoriaQuery q, CancellationToken cancelamento)
    {
        var represas = await RepresasAsync(areas, contexto.Id, cancelamento);
        TipoMelhoria? tipo = ValoresBanco.TentarDoBanco<TipoMelhoria>(q.Tipo, out var veio) ? veio : null;
        Guid? represa = null;
        if (q.Represa is { } r && represas.Any(a => a.Id == r)) (tipo, represa) = (TipoMelhoria.LimpezaRepresa, r);
        return BaseResult<NovaMelhoriaDto>.CreateSuccess(new(contexto.SoLeitura,
            [.. Enum.GetValues<TipoMelhoria>().Select(x => new TipoDeMelhoriaDto(x, x.Nome()))], [.. represas.Select(a => new LoteNaEscolhaDto(a.Id, a.Nome))],
            tipo, represa, $"/fazenda/{contexto.Id}/melhorias"));
    }
}

/// <summary>
/// A ficha da obra (porta do <c>OnGet</c> de <c>Melhorias/Detalhe</c>): o mapa para o editor (as duas camadas, como é
/// hoje e a melhoria), as medidas tiradas do desenho, o material, a situação, o orçamento e os gastos (só para quem vê
/// dinheiro) e as fotos. Também a foto.
/// </summary>
public sealed class FichaDaMelhoriaQueryHandlers(ContextoDaFazenda contexto, RepositorioMelhorias melhorias, RepositorioDespesas despesas,
    RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioPlantas plantas, ILeitorDePlanta leitor, Frases frases, Relogio relogio) :
    IRequestHandler<FichaDaMelhoriaQuery, BaseResult<FichaDaMelhoriaDto>>,
    IRequestHandler<FotoDaMelhoriaQuery, BaseResult<ArquivoDto>>
{
    private static string? Cortar(string? texto, int maximo) => texto is null ? null : texto.Trim()[..Math.Min(texto.Trim().Length, maximo)];

    public async Task<BaseResult<FichaDaMelhoriaDto>> Handle(FichaDaMelhoriaQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Melhorias;
        var veDinheiro = contexto.VeDinheiro;
        if (await melhorias.ObterAsync(id, q.Melhoria, cancelamento) is not { } obra) return BaseResult<FichaDaMelhoriaDto>.NaoEncontrado("Obra não encontrada.");
        var edita = !contexto.SoLeitura && !obra.Arquivada;
        var pecas = await melhorias.PecasAsync(id, obra.Id, cancelamento);
        var fotos = await melhorias.FotosAsync(id, obra.Id, cancelamento);
        IReadOnlyList<ItemOrcamento> itens = veDinheiro ? await melhorias.ItensAsync(id, obra.Id, cancelamento) : [];
        IReadOnlyList<GastoDaObraDto> gastos = veDinheiro
            ? [.. (await despesas.ValendoAsync(id, cancelamento)).Where(d => d.MelhoriaId == obra.Id).OrderBy(d => d.Data).ThenBy(d => d.Id)
                .Select(d => new GastoDaObraDto(d.Id, d.NomeNaTela, d.Valor, d.Data, CustosNaTela.LinkDespesa(id, d)))]
            : [];
        var limpeza = obra.Tipo == TipoMelhoria.LimpezaRepresa;
        var represas = limpeza ? await NovaMelhoriaQueryHandler.RepresasAsync(areas, id, cancelamento) : [];
        // O mapa: o contorno, as áreas (a represa da limpeza em destaque) e as peças
        var ativas = await areas.ListarDoProdutorAsync(id, cancelamento);
        var tipos = ativas.ToDictionary(a => a.Id, a => a.Tipo);
        var desenhos = (await areas.DesenhosAsync(tipos.Keys, cancelamento)).Where(d => !string.IsNullOrEmpty(d.GeoJson))
            .Select(d => new AreaNoMapaDaObraDto(d.Nome, tipos[d.Id] == TipoArea.Represa, d.Id == obra.RepresaId, JsonNode.Parse(d.GeoJson))).ToList();
        var contorno = await fazendas.ContornoAsync(id, cancelamento);
        // A planta do projeto (só na obra de curral): a situação e, conferida, as peças dela para pôr no mapa
        var curral = obra.Tipo == TipoMelhoria.Curral;
        var planta = curral ? await plantas.ValendoAsync(id, obra.Id, cancelamento) : null;
        var mapa = new MapaDaObraDto(contorno is null ? null : JsonNode.Parse(contorno), desenhos,
            [.. pecas.Select(p => new PecaDaObraDto(p.Id, p.Camada, p.Camada.Banco(), p.Modelo, p.Modelo.Banco(), JsonNode.Parse(p.GeoJson), p.Rotulo, p.LarguraM,
                p.ComprimentoM, p.Rotacao, p.AlturaM, p.Metros, p.AreaM2))],
            JsonNode.Parse(ServicoMelhorias.ModelosParaOEditor(obra.Tipo)), obra.Tipo.PecaPrincipal().Banco(), obra.DesenhoEm,
            JsonSerializer.SerializeToNode(MaterialDaObra.ParaOEditor(), JsonSerializerOptions.Web), JsonNode.Parse(ModelosProntos.ParaOEditor(obra.Tipo, t)),
            curral && leitor.Ligado, planta?.Situacao.Banco(),
            planta is { Situacao: SituacaoPlanta.Conferida } && LeituraDaPlanta.Ler(planta.Leitura) is { } lida
                ? PlantaDaObraHandlers.ModeloPronto(lida, frases.Planta) : null);
        var subtitulo = string.Join(" · ", new[]
        {
            obra.Tipo.Nome() == obra.Nome ? null : obra.Tipo.Nome(),
            obra.Situacao == SituacaoMelhoria.Pronto
                ? obra.ProntaEm is { } p ? $"pronta em {Formatos.Data(p, hoje)}" : null
                : ServicoMelhorias.PrevisaoEmPalavras(obra.Previsao, hoje, t),
        }.Where(x => x is not null));
        var represaEmPalavras = obra.RepresaNome is not { } nome ? null
            : obra.RepresaM2 is { } m2 and > 0
                ? Frases.Preencher(t.RepresaDaObra, ("nome", nome), ("area", ServicoMelhorias.AreaEmPalavras(m2)))
                : Frases.Preencher(t.RepresaSemDesenho, ("nome", nome));
        // "Pôr no orçamento" do material: o item vem preenchido, falta só o preço (nada se grava sem o produtor mandar)
        var paraOrcamento = edita && veDinheiro && !string.IsNullOrWhiteSpace(q.Material)
            ? new ItemParaOrcamentoDto(Cortar(q.Material, 80), Cortar(q.Quantidade, 20), Cortar(q.Unidade, 12)) : null;
        var dto = new MelhoriaDto(obra.Id, obra.Nome, obra.Tipo, obra.Tipo.Nome(), obra.Situacao, obra.Situacao.Nome(),
            obra.Previsao?.ToString("yyyy-MM", CultureInfo.InvariantCulture), obra.Descricao, obra.ProntaEm, obra.EstruturaId, obra.DesenhoEm, obra.Arquivada,
            obra.Pecas, veDinheiro ? obra.Orcado : null, veDinheiro ? obra.Gasto : null, obra.RepresaId, obra.RepresaNome);
        return BaseResult<FichaDaMelhoriaDto>.CreateSuccess(new(hoje, contexto.SoLeitura, veDinheiro, edita, dto, subtitulo, limpeza, represaEmPalavras,
            [.. represas.Select(a => new LoteNaEscolhaDto(a.Id, a.Nome))], obra.Tipo.VaiParaManutencao(),
            [.. Enum.GetValues<SituacaoMelhoria>().Select(s => new OpcaoDoFiltroDto(s.ToString(), s.Nome()))],
            ServicoMelhorias.Medidas(pecas, CamadaPeca.Plano, t), ServicoMelhorias.Medidas(pecas, CamadaPeca.Hoje, t),
            [.. MaterialDaObra.Calcular(pecas, t).Select(i => new MaterialDaObraDto(i, i.Quantidade.ToString("0.##", Numeros.PtBr)))], itens, paraOrcamento, gastos,
            [.. fotos.Select(f => new FotoDaObraDto(f.Id, f.Legenda, f.CriadaEm, $"/api/v1/fazendas/{id}/melhorias/{obra.Id}/fotos/{f.Id}"))], mapa,
            $"/fazenda/{id}/melhorias", edita && veDinheiro ? $"/fazenda/{id}/custos/despesas/nova?obra={obra.Id}" : null));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(FotoDaMelhoriaQuery q, CancellationToken cancelamento) =>
        await melhorias.FotoAsync(contexto.Id, q.Melhoria, q.Foto, cancelamento) is { } foto
            ? BaseResult<ArquivoDto>.CreateSuccess(new(foto.Conteudo, foto.Tipo))
            : BaseResult<ArquivoDto>.NaoEncontrado("Foto não encontrada.");
}
