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
/// Vender pelo brinco: os animais ativos do lote com o último peso que vale, os números de partida (funrural, comissão e
/// rendimento de carcaça do confinamento da fazenda) e o preço da praça mais perto. Tela de dinheiro.
/// </summary>
public sealed class VendaPorAnimalQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioAnimais animais,
    RepositorioParametros parametros, RepositorioSaude saude, RepositorioCiclos ciclos, PracasDaFazenda pracas, Frases frases, Relogio relogio)
    : IRequestHandler<VendaPorAnimalQuery, BaseResult<VendaPorAnimalDto>>
{
    /// <summary>Pesagem mais velha que isso aparece como "peso de ..." na lista.</summary>
    public const int DiasPesoVelho = 30;

    public async Task<BaseResult<VendaPorAnimalDto>> Handle(VendaPorAnimalQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote)
            return BaseResult<VendaPorAnimalDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var lista = (await animais.DoLoteAsync(lote.Id, cancelamento)).Select(a => new AnimalParaVendaDto(a.Animal.Id, a.Animal.Brinco, a.Ultima?.PesoKg,
            a.Ultima?.Data, a.Ultima?.Metodo.Nome(), a.Ultima is { } p && hoje.DayNumber - p.Data.DayNumber > DiasPesoVelho)).ToList();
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
            engorda is null ? null : Frases.Preencher(frases.Confinamento.VendaEncerraEngorda, ("engorda", engorda.Nome))), lote.Nome);
    }
}

/// <summary>
/// A conta da venda pelo brinco, sem gravar: um peso por animal marcado e o combinado, como digitados. Os erros vêm
/// dentro da resposta (a tela mostra o total enquanto a pessoa preenche). A gravação refaz esta mesma conta.
/// </summary>
public sealed class ContaDaVendaQueryHandler(ItensDaFazenda itens, ConfiguracaoGado configuracao, Frases frases, Relogio relogio)
    : IRequestHandler<ContaDaVendaQuery, BaseResult<ContaDaVendaDto>>
{
    public async Task<BaseResult<ContaDaVendaDto>> Handle(ContaDaVendaQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote)
            return BaseResult<ContaDaVendaDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var data = request.Data ?? hoje;
        // Sem os brincos no endereço: a mensagem do peso fala do animal pela posição na lista
        var animais = request.Pesos.Select((p, i) => (Guid.Empty, $"da linha {i + 1}", (string?)p)).ToList();
        var lido = CombinadoDaVenda.Ler(animais, lote.Quantidade, request.Forma, request.Preco, request.Rendimento, request.Funrural, request.Comissao,
            request.Frete, request.Parcelas, request.PrimeiraParcela, data, null, hoje);
        if (lido.Condicoes is not { } condicoes) return BaseResult<ContaDaVendaDto>.CreateSuccess(new(Chaves(lido.Erros), null));
        var conta = ServicoVendaPorAnimal.Conta(lido.Animais, condicoes, data, configuracao.KgPorArroba);
        if (conta.Liquido <= 0)
            return BaseResult<ContaDaVendaDto>.CreateSuccess(new(new Dictionary<string, string> { ["frete"] = frases.VendaPorAnimal.DescontosPassam }, null));
        return BaseResult<ContaDaVendaDto>.CreateSuccess(new(new Dictionary<string, string>(),
            CombinadoDaVenda.Resumo(conta, condicoes, frases.VendaPorAnimal)));
    }

    /// <summary>As chaves no camelCase dos campos da tela, como nos erros de validação ("PrimeiraParcela" → "primeiraParcela").</summary>
    private static Dictionary<string, string> Chaves(IReadOnlyDictionary<string, string> erros) =>
        erros.ToDictionary(e => Erros.Chave(e.Key), e => e.Value);
}
