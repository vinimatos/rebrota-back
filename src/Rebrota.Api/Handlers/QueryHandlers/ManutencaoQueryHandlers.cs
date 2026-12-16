using System.Globalization;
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
using static Rebrota.Api.Application.Servicos.ManutencaoNaTela;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// Manutenção da fazenda (porta de <c>Manutencao/Index</c>): as estruturas no mapa (cor pela situação) e na lista,
/// primeiro as que pedem atenção (problema em aberto, revisão vencida), o total de cada tipo e o cocho que não dá para todos.
/// </summary>
public sealed class ManutencaoQueryHandler(ContextoDaFazenda contexto, RepositorioManutencao manutencao, RepositorioFazendas fazendas, RepositorioAreas areas,
    RepositorioParametros parametros, RepositorioDeslocamento deslocamento, ServicoManutencao regras, Relogio relogio)
    : IRequestHandler<ManutencaoQuery, BaseResult<ManutencaoDto>>
{
    public async Task<BaseResult<ManutencaoDto>> Handle(ManutencaoQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var estruturas = await manutencao.EstruturasAsync(id, cancelamento);
        var situacoes = ServicoManutencao.Situacao(estruturas, await manutencao.OcorrenciasAsync(id, cancelamento), hoje);
        IReadOnlyList<string> cochosCurtos = [];
        if (estruturas.Any(e => e.Tipo == TipoEstrutura.Cocho && e.AreaId is not null))
            cochosCurtos = [.. ServicoManutencao.CochoNosPastos(situacoes, await manutencao.GadoNosPastosAsync(id, cancelamento),
                await parametros.ParametrosAsync(id, cancelamento)).Where(c => c.Falta).Select(regras.TextoDoCocho)];
        return BaseResult<ManutencaoDto>.CreateSuccess(new(hoje, contexto.SoLeitura,
            [.. situacoes.Select(s => Situacao(id, s, regras, contexto.VeDinheiro))], [.. ServicoManutencao.Totais(estruturas).Select(regras.Total)],
            cochosCurtos, (await deslocamento.EquipamentosAsync(id, cancelamento)).Count(e => e.Ativo), situacoes.Any(s => s.Estrutura.Latitude is not null),
            await MapaAsync(id, fazendas, areas, situacoes, cancelamento), $"/fazenda/{id}/manutencao/nova", $"/fazenda/{id}/manutencao/equipamentos"));
    }
}

/// <summary>Cadastrar estrutura (porta do <c>OnGet</c> de <c>Manutencao/Estrutura</c>): os tipos, os pastos e o mapa.</summary>
public sealed class EstruturaFormQueryHandler(ContextoDaFazenda contexto, RepositorioFazendas fazendas, RepositorioAreas areas, Frases frases, Relogio relogio)
    : IRequestHandler<EstruturaFormQuery, BaseResult<EstruturaFormDto>>
{
    public async Task<BaseResult<EstruturaFormDto>> Handle(EstruturaFormQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var pastos = (await areas.ListarDoProdutorAsync(id, cancelamento)).OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new LoteNaEscolhaDto(a.Id, a.Nome)).ToList();
        return BaseResult<EstruturaFormDto>.CreateSuccess(new(relogio.Hoje, contexto.SoLeitura, contexto.VeDinheiro,
            [.. Enum.GetValues<TipoEstrutura>().Select(t => new TipoDeEstruturaDto(t, t.Nome(), t.TemMedidas(), t.FonteDeAgua()))], pastos,
            await MapaAsync(id, fazendas, areas, [], cancelamento), $"/fazenda/{id}/manutencao", frases.SemSinal.DescricaoEstrutura));
    }
}

/// <summary>
/// A ficha da estrutura (porta do <c>OnGet</c> de <c>Manutencao/Detalhe</c>): como está, o histórico, as medidas, a
/// compra, o cocho do pasto, a água da fonte e levar para outro pasto. Também a foto de um registro.
/// </summary>
public sealed class FichaDaEstruturaQueryHandlers(ContextoDaFazenda contexto, RepositorioManutencao manutencao, RepositorioAgua agua, RepositorioAreas areas,
    RepositorioParametros parametros, RepositorioDespesas despesas, Frases frases, ServicoManutencao regras, Relogio relogio) :
    IRequestHandler<FichaDaEstruturaQuery, BaseResult<FichaDaEstruturaDto>>,
    IRequestHandler<FotoDaOcorrenciaQuery, BaseResult<ArquivoDto>>
{
    public async Task<BaseResult<FichaDaEstruturaDto>> Handle(FichaDaEstruturaQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var veDinheiro = contexto.VeDinheiro;
        var estruturas = await manutencao.EstruturasAsync(id, cancelamento);
        if (estruturas.FirstOrDefault(e => e.Id == q.Estrutura) is not { } esta) return BaseResult<FichaDaEstruturaDto>.NaoEncontrado("Estrutura não encontrada.");
        var ocorrencias = await manutencao.OcorrenciasAsync(id, cancelamento);
        var situacoes = ServicoManutencao.Situacao(estruturas, ocorrencias, hoje);
        var situacao = situacoes.First(s => s.Estrutura.Id == esta.Id);
        CochoDoPasto? cocho = null;
        var cochoComProblema = false;
        if (esta.Tipo == TipoEstrutura.Cocho && esta.AreaId is { } areaDoCocho)
        {
            cocho = ServicoManutencao.CochoNosPastos(situacoes, await manutencao.GadoNosPastosAsync(id, cancelamento),
                await parametros.ParametrosAsync(id, cancelamento)).FirstOrDefault(c => c.AreaId == areaDoCocho);
            cochoComProblema = situacoes.Any(s => s.Estrutura.Tipo == TipoEstrutura.Cocho && s.Estrutura.AreaId == areaDoCocho && s.Afetados > 0);
        }
        LevarEstruturaDto? levar = null;
        if (esta.Tipo.SeMuda())
        {
            var grupos = estruturas.Where(x => ServicoManutencao.PodeJuntar(esta, x)).Select(x => new OpcaoDoFiltroDto($"g{x.Id}",
                string.Join(" · ", new[] { x.Nome, x.AreaNome, regras.Medida(x) }.Where(s => !string.IsNullOrEmpty(s))))).ToList();
            var pastos = (await areas.ListarDoProdutorAsync(id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa && a.Id != esta.AreaId)
                .OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).Select(a => new OpcaoDoFiltroDto($"p{a.Id}", a.Nome)).ToList();
            var mudancas = await manutencao.MudancasAsync(id, esta.Id, cancelamento);
            levar = new(grupos, pastos, esta.Quantidade.ToString(CultureInfo.InvariantCulture), esta.Nome, hoje,
                [.. mudancas.Select(m => new MudancaDaEstruturaDto(m.Id, regras.TextoDaMudanca(m, esta.Id, esta.Tipo), m.Data, m.Quem))]);
        }
        AguaDaFonteDto? daFonte = null;
        if (esta.Tipo.FonteDeAgua())
        {
            // Aqui: a principal ou uma das outras águas do lote; "também bebe em outra água": tem alguma além desta
            var outras = await agua.OutrasAguasAsync(id, cancelamento);
            var lotes = (await agua.LotesComFonteAsync(id, cancelamento))
                .Select(l => new LoteNaConta(l.Lote, l.RepresaId, l.EstruturaId, Outras: outras.GetValueOrDefault(l.Lote.Id)))
                .Select(l => new LoteDaFonteDto(l.Lote.Id, l.Lote.Nome, l.BebeEm(null, esta.Id), l.Fontes.Any(f => f.Estrutura != esta.Id))).ToList();
            // O carro-pipa só enche cisterna e caixa d'água; o valor fica de fora para quem não vê dinheiro
            var pipas = esta.Tipo.TemNivel() ? await manutencao.CarrosPipaAsync(id, esta.Id, cancelamento) : [];
            daFonte = new(esta.Tipo.NaoAcaba(), esta.Tipo.TemNivel(), esta.CapacidadeLitros?.ToString(CultureInfo.InvariantCulture), esta.FundoPct,
                [.. ServicoManutencao.Niveis.Select(n => new NivelDto(n.Pct, n.Texto))], [.. ServicoManutencao.Fundos.Select(n => new NivelDto(n.Pct, n.Texto))],
                lotes, esta.Tipo.TemNivel() ? await manutencao.MedicoesAsync(id, esta.Id, cancelamento: cancelamento) : [],
                [.. pipas.Select(p => new CarroPipaDto(p.Id, p.Data, p.Litros, veDinheiro ? p.Valor : null, p.Quem))],
                regras.ResumoDosCarrosPipa(pipas, hoje, veDinheiro));
        }
        IReadOnlyList<CompraDaEstruturaDto> compras = veDinheiro
            ? [.. (await despesas.ValendoAsync(id, cancelamento)).Where(d => d.EstruturaId == esta.Id).OrderBy(d => d.Data)
                .Select(d => new CompraDaEstruturaDto(d.Id, d.NomeNaTela, d.Valor, d.Data, CustosNaTela.LinkDespesa(id, d)))]
            : [];
        var m = esta.Medidas ?? MedidasEstrutura.Uma;
        return BaseResult<FichaDaEstruturaDto>.CreateSuccess(new(hoje, contexto.SoLeitura, veDinheiro, q.Nova, Situacao(id, situacao, regras, veDinheiro),
            [.. ocorrencias.Where(o => o.EstruturaId == esta.Id).Select(o => Ocorrencia(id, o, veDinheiro))], esta.Tipo.TemMedidas(),
            m.Quantidade.ToString(CultureInfo.InvariantCulture), m.ComprimentoM?.ToString("0.##", Numeros.PtBr),
            m.LitrosCada?.ToString(CultureInfo.InvariantCulture), m.ExtensaoM?.ToString(CultureInfo.InvariantCulture),
            contexto.SoLeitura || !veDinheiro ? null
                : $"/fazenda/{id}/custos/despesas/nova?categoria={CategoriaDespesa.Compras.Banco()}&descricao={Uri.EscapeDataString(regras.DescricaoDaCompra(esta))}&estrutura={esta.Id}",
            compras, cocho, cocho is { } c ? regras.TextoDoCocho(c) : null, cochoComProblema, daFonte, levar, $"/fazenda/{id}/manutencao",
            Frases.Preencher(frases.SemSinal.DescricaoOcorrencia, ("nome", esta.Nome))));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(FotoDaOcorrenciaQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        if ((await manutencao.OcorrenciasAsync(id, cancelamento)).All(o => o.Id != q.Ocorrencia || o.EstruturaId != q.Estrutura)
            || await manutencao.FotoAsync(id, q.Ocorrencia, cancelamento) is not { } foto)
            return BaseResult<ArquivoDto>.NaoEncontrado("Foto não encontrada.");
        return BaseResult<ArquivoDto>.CreateSuccess(new(foto.Conteudo, foto.Tipo));
    }
}

/// <summary>Os equipamentos da fazenda (porta do <c>OnGet</c> de <c>Manutencao/Equipamentos</c>). Não tem dinheiro: o vaqueiro também vê.</summary>
public sealed class EquipamentosQueryHandler(ContextoDaFazenda contexto, RepositorioDeslocamento deslocamento)
    : IRequestHandler<EquipamentosQuery, BaseResult<EquipamentosDto>>
{
    /// <summary>"Trator · diesel · 8 km com 1 litro".</summary>
    public static string Detalhe(Equipamento e) => string.Join(" · ", new[]
    {
        e.Tipo.Nome(),
        e.Combustivel?.Nome().ToLowerInvariant(),
        e.ConsumoKmL is { } c ? $"{Numeros.UmaCasa(c)} km com 1 litro" : null,
    }.Where(x => x is not null));

    public async Task<BaseResult<EquipamentosDto>> Handle(EquipamentosQuery request, CancellationToken cancelamento) =>
        BaseResult<EquipamentosDto>.CreateSuccess(new(contexto.SoLeitura,
            [.. (await deslocamento.EquipamentosAsync(contexto.Id, cancelamento)).Select(e => new EquipamentoDto(e, Detalhe(e)))],
            [.. Enum.GetValues<TipoEquipamento>().Select(t => new OpcaoDoFiltroDto(t.ToString(), t.Nome()))],
            [.. Enum.GetValues<Combustivel>().Select(t => new OpcaoDoFiltroDto(t.ToString(), t.Nome()))], $"/fazenda/{contexto.Id}/manutencao"));
}
