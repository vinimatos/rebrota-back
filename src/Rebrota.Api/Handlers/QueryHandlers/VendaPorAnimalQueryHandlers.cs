using MediatR;
using Rebrota.Api.Application;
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
/// Vender (a venda combinada com o comprador): o peso médio e o ganho por dia do lote, os animais com brinco (quando há) com
/// o último peso que vale, os números de partida (funrural, comissão e rendimento de carcaça do confinamento da fazenda) e
/// os preços das praças. Tela de dinheiro.
/// </summary>
public sealed class VendaPorAnimalQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAnimais animais, RepositorioGado gado,
    RepositorioParametros parametros, RepositorioSaude saude, RepositorioCiclos ciclos, PracasDaFazenda pracas, ServicoGanho ganho, Frases frases,
    Relogio relogio) : IRequestHandler<VendaPorAnimalQuery, BaseResult<VendaPorAnimalDto>>
{
    /// <summary>Pesagem mais velha que isso aparece como "peso antigo" na lista.</summary>
    public const int DiasPesoVelho = 30;

    public async Task<BaseResult<VendaPorAnimalDto>> Handle(VendaPorAnimalQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote)
            return BaseResult<VendaPorAnimalDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var lista = (await animais.DoLoteAsync(lote.Id, cancelamento)).Select(a => new AnimalParaVendaDto(a.Animal.Id, a.Animal.Brinco, a.Ultima?.PesoKg,
            a.Ultima?.Data, a.Ultima?.Metodo.Nome(), a.Ultima is { } p && hoje.DayNumber - p.Data.DayNumber > DiasPesoVelho)).ToList();
        var resumo = await gado.ResumoAsync(lote.Id, cancelamento);
        var ganhoKgDia = ganho.GanhoParaProjetar(await gado.PesagensAsync(lote.Id, cancelamento), hoje)?.GanhoPorDia;
        var numeros = await parametros.ParametrosAsync(contexto.Id, cancelamento);
        var precos = await pracas.CarregarAsync(contexto.Fazenda, ServicoCotacao.CategoriaParaVenda(lote.Categoria), cancelamento);
        var sugerida = precos?.Sugerida;
        var carencia = ServicoSaude.CarenciaAberta(await saude.EventosAsync(lote.FazendaId, cancelamento), lote.Id, hoje);
        var engorda = await VendaDoLote.EngordaAsync(ciclos, lote, cancelamento);
        static string Texto(decimal v) => v.ToString("0.##", Numeros.PtBr);
        var padroes = new PadroesDaVendaDto(FormaDoPreco.ArrobaCarcaca.Banco(), sugerida is null ? null : Texto(sugerida.Preco), Texto(numeros.RcSaidaPct),
            Texto(numeros.FunruralPct), Texto(numeros.ComissaoPct), ServicoVendaPorAnimal.MaximoParcelas, ServicoVendaPorAnimal.IntervaloParcelasDias);
        return BaseResult<VendaPorAnimalDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, hoje, lista, Math.Max(0, lote.Quantidade - lista.Count), padroes,
            sugerida is null ? null
                : Frases.Preencher(frases.Pracas.SugeridaVenda, ("praca", sugerida.Cotacao.Praca), ("data", Formatos.Data(sugerida.Cotacao.Data, hoje))),
            VendaDoLote.Carencia(carencia, frases, hoje),
            engorda is null ? null : Frases.Preencher(frases.Confinamento.VendaEncerraEngorda, ("engorda", engorda.Nome)),
            resumo?.PesoKg?.ToString("0.#", Numeros.PtBr), resumo?.DataPeso, ganhoKgDia, precos,
            Frases.Preencher(frases.SemSinal.DescricaoVenda, ("lote", lote.Nome))), lote.Nome);
    }
}

/// <summary>
/// A conta da venda, sem gravar: pela quantidade (quantos e o peso médio) ou pelo brinco (um peso por animal marcado), e o
/// combinado, como digitados. Com o dia depois de hoje, é a simulação: o peso vai para o dia pelo ganho por dia do lote
/// (sem ganho conhecido, fica o de hoje). Os erros vêm dentro da resposta (a tela mostra o total enquanto a pessoa
/// preenche). A gravação refaz esta mesma conta.
/// </summary>
public sealed class ContaDaVendaQueryHandler(ItensDaFazenda itens, RepositorioGado gado, RepositorioVendaEComida vendas, ServicoGanho ganho,
    ConfiguracaoGado configuracao, Frases frases, Relogio relogio) : IRequestHandler<ContaDaVendaQuery, BaseResult<ContaDaVendaDto>>
{
    public async Task<BaseResult<ContaDaVendaDto>> Handle(ContaDaVendaQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote)
            return BaseResult<ContaDaVendaDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var data = request.Data ?? hoje;
        var simulacao = data > hoje;
        var peloBrinco = request.Pesos.Count > 0;
        var digitado = new CombinadoDigitado(request.Forma, request.Preco, request.Rendimento, request.Funrural, request.Comissao, request.Frete,
            request.Parcelas, request.PrimeiraParcela, data, null);
        // Sem os brincos no endereço: a mensagem do peso fala do animal pela posição na lista
        var lido = peloBrinco
            ? CombinadoDaVenda.Ler([.. request.Pesos.Select((p, i) => (Guid.Empty, $"da linha {i + 1}", (string?)p))], lote.Quantidade, digitado, hoje,
                simulacao)
            : CombinadoDaVenda.LerPelaQuantidade(request.Quantidade, request.PesoMedio, lote.Quantidade, digitado, hoje, simulacao);
        var erros = lido.Erros.ToDictionary(e => e.Key, e => e.Value);
        if (!peloBrinco && await VendaDoLote.BrincosNaQuantidadeAsync(vendas, lote, lido.Animais.Count, frases, cancelamento) is { } brincos)
            erros.TryAdd("Quantidade", brincos);
        if (erros.Count > 0 || lido.Condicoes is not { } condicoes) return BaseResult<ContaDaVendaDto>.CreateSuccess(new(Chaves(erros), null));

        var animaisDaConta = lido.Animais;
        string? textoSimulacao = null;
        if (simulacao)
        {
            var dias = data.DayNumber - hoje.DayNumber;
            var ganhoKgDia = ganho.GanhoParaProjetar(await gado.PesagensAsync(lote.Id, cancelamento), hoje)?.GanhoPorDia;
            animaisDaConta = [.. lido.Animais.Select(a => a with { PesoKg = ServicoVendaPorAnimal.Projetar(a.PesoKg, ganhoKgDia, dias) })];
            var (de, ate) = (Media(lido.Animais), Media(animaisDaConta));
            var t = frases.VendaPorAnimal;
            textoSimulacao = ganhoKgDia is { } g && de is not null
                ? Frases.Preencher(t.Simulacao, ("data", Formatos.Data(data, hoje)), ("ganho", Numeros.Kg(g)), ("de", Numeros.Kg(de.Value)),
                    ("ate", Numeros.Kg(ate!.Value)))
                : Frases.Preencher(t.SimulacaoSemGanho, ("data", Formatos.Data(data, hoje)));
        }
        var conta = ServicoVendaPorAnimal.Conta(animaisDaConta, condicoes, data, configuracao.KgPorArroba);
        if (conta.Liquido <= 0)
            return BaseResult<ContaDaVendaDto>.CreateSuccess(new(new Dictionary<string, string> { ["frete"] = frases.VendaPorAnimal.DescontosPassam }, null));
        return BaseResult<ContaDaVendaDto>.CreateSuccess(new(new Dictionary<string, string>(),
            CombinadoDaVenda.Resumo(conta, condicoes, frases.VendaPorAnimal), textoSimulacao));
    }

    /// <summary>O peso médio dos que têm peso, redondo (nulo sem nenhum).</summary>
    private static decimal? Media(IReadOnlyList<AnimalNaVenda> animais) =>
        animais.Where(a => a.PesoKg is not null).Select(a => a.PesoKg!.Value).DefaultIfEmpty().Average() is var m && m > 0
            ? Math.Round(m, 0, MidpointRounding.AwayFromZero) : null;

    /// <summary>As chaves no camelCase dos campos da tela, como nos erros de validação ("PrimeiraParcela" → "primeiraParcela").</summary>
    private static Dictionary<string, string> Chaves(IReadOnlyDictionary<string, string> erros) =>
        erros.ToDictionary(e => Erros.Chave(e.Key), e => e.Value);
}
