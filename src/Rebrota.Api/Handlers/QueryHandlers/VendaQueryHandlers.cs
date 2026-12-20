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

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>Vender animais do lote (porta do <c>OnGet</c> de <c>Gado/Venda</c>). Tela de dinheiro.</summary>
public sealed class VendaQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado, RepositorioSaude saude,
    RepositorioCiclos ciclos, PracasDaFazenda pracas, ConfiguracaoGado configuracao, Frases frases, Relogio relogio)
    : IRequestHandler<VendaQuery, BaseResult<VendaDto>>
{
    public async Task<BaseResult<VendaDto>> Handle(VendaQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote) return BaseResult<VendaDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var resumo = await gado.ResumoAsync(lote.Id, cancelamento);
        var precos = await pracas.CarregarAsync(contexto.Fazenda, ServicoCotacao.CategoriaParaVenda(lote.Categoria), cancelamento);
        static decimal? Ler(string? t) => decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
        var animais = Ler(request.Animais) is { } a && a >= 1 && a <= lote.Quantidade ? (int)a : lote.Quantidade;
        var arroba = Ler(request.Arroba)?.ToString("0.##", Numeros.PtBr);
        string? sugerido = null;
        // Sem preço do simulador, vem o da praça mais perto (se ainda vale): a pessoa troca pelo que pagaram
        if (arroba is null && precos?.Sugerida is { } s)
            (arroba, sugerido) = (s.Preco.ToString("0.##", Numeros.PtBr),
                Frases.Preencher(frases.Pracas.SugeridaVenda, ("praca", s.Cotacao.Praca), ("data", Formatos.Data(s.Cotacao.Data, hoje))));
        var carencia = ServicoSaude.CarenciaAberta(await saude.EventosAsync(lote.FazendaId, cancelamento), lote.Id, hoje);
        var engorda = await VendaDoLote.EngordaAsync(ciclos, lote, cancelamento);
        return BaseResult<VendaDto>.CreateSuccess(new(lote.Nome, lote.Quantidade, hoje, configuracao.KgPorArroba, animais.ToString(Numeros.PtBr),
            resumo?.PesoKg?.ToString("0.#", Numeros.PtBr), arroba, sugerido, precos, carencia, VendaDoLote.Carencia(carencia, frases, hoje),
            engorda is null ? null : Frases.Preencher(frases.Confinamento.VendaEncerraEngorda, ("engorda", engorda.Nome)),
            Frases.Preencher(frases.SemSinal.DescricaoVenda, ("lote", lote.Nome))), lote.Nome);
    }
}

/// <summary>O que a venda divide entre a tela e a gravação: a engorda em andamento do lote e a carência em palavras.</summary>
public static class VendaDoLote
{
    public static async Task<CicloConfinamento?> EngordaAsync(RepositorioCiclos ciclos, Lote lote, CancellationToken cancelamento) =>
        (await ciclos.ListarAsync(lote.FazendaId, cancelamento)).FirstOrDefault(c => c.Status == StatusCiclo.Andamento && c.Dados.LoteId == lote.Id);

    /// <summary>
    /// A venda pela quantidade não leva os animais que têm brinco (eles saem só pelo brinco), a não ser o lote todo. A
    /// mensagem quando a quantidade passa dos sem brinco; nula quando cabe.
    /// </summary>
    public static async Task<string?> BrincosNaQuantidadeAsync(RepositorioVendaEComida vendas, Lote lote, int quantos, Frases frases,
        CancellationToken cancelamento)
    {
        if (quantos <= 0 || quantos >= lote.Quantidade) return null;
        var comBrinco = await vendas.ComBrincoAsync(lote.Id, cancelamento);
        var livres = Math.Max(0, lote.Quantidade - comBrinco);
        return quantos <= livres ? null
            : Frases.Preencher(frases.VendaPorAnimal.BrincosNaQuantidade, ("brincos", Numeros.Inteiro(comBrinco)), ("livres", Numeros.Inteiro(livres)));
    }

    /// <summary>"O lote tomou ivermectina em 1 de dezembro: só pode ir para o abate a partir de…".</summary>
    public static string? Carencia(EventoSaude? e, Frases frases, DateOnly hoje) => e is null ? null
        : Frases.Preencher(frases.Saude.CarenciaVenda, ("produto", e.Produto ?? e.Tipo.Nome().ToLowerInvariant()), ("data", Formatos.Data(e.Data, hoje)),
            ("libera", Formatos.Data(e.LiberaEm!.Value, hoje)));
}

/// <summary>
/// Vendas e margem (porta de <c>Gado/Vendas</c>): os preços recebidos e a margem de cada lote vendido, com o que está
/// lançado no app (comida, despesas, saúde e a parte nos custos fixos, mês a mês, pelo peso de hoje). Tela de dinheiro.
/// </summary>
public sealed class VendasQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioVendaEComida vendas, RepositorioGado gado,
    RepositorioDespesas despesas, RepositorioSaude saude, RepositorioCustos custos, ServicoCustos regraCustos, EstoqueDaFazenda estoque,
    ConfiguracaoGado configuracao, Relogio relogio) : IRequestHandler<VendasQuery, BaseResult<VendasDto>>
{
    private const string NotaDaMargem =
        "O valor pago pelos animais não está no app e não entra. A parte nos custos fixos e nas idas à fazenda é pelo peso de hoje (conta aproximada).";
    private const string NotaSemPreco = "Algum item do que ele come está sem preço: a comida pode estar maior.";

    public async Task<BaseResult<VendasDto>> Handle(VendasQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var id = contexto.Id;
        var lista = await vendas.VendasAsync(id, cancelamento);
        var kg = configuracao.KgPorArroba;
        var linhas = lista.Select(v => new VendaNaListaDto(v.Id, v.LoteId, v.LoteNome, v.Data, v.Animais, v.PorArroba(kg), v.PorCabeca, v.Valor, v.Comprador,
            v.EncerrouLote)).ToList();
        if (lista.Count == 0) return BaseResult<VendasDto>.CreateSuccess(new([], [], NotaDaMargem, null, hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe));

        var compras = await estoque.ComprasEEntradasAsync(id, cancelamento);
        var gastos = await despesas.ValendoAsync(id, cancelamento);
        var eventos = await saude.EventosAsync(id, cancelamento);
        var fixos = await custos.ListarAsync(id, cancelamento);
        var ativos = await custos.LotesAsync(id, cancelamento);
        var margens = new List<MargemNaListaDto>();
        foreach (var grupo in lista.GroupBy(v => v.LoteId))
        {
            if (await itens.LoteAsync(grupo.Key, cancelamento, incluirEncerrados: true) is not { } lote) continue;
            var locais = await gado.LocaisAsync(lote.Id, cancelamento);
            var inicio = locais.Count > 0 ? locais.Min(l => l.Desde) : grupo.Min(v => v.Data);
            var fim = lote.EncerradoEm ?? hoje;
            var vendidos = grupo.Sum(v => v.Animais);
            var animais = lote.Ativo ? lote.Quantidade + vendidos : lote.Quantidade;
            // A parte nos custos fixos e nas idas à fazenda, mês a mês, pelo peso de hoje (conta aproximada)
            IReadOnlyList<LoteNoCusto> paraRateio = ativos.Any(a => a.Id == lote.Id) ? ativos
                : [.. ativos, new LoteNoCusto(lote.Id, lote.Nome, animais, (await gado.ResumoAsync(lote.Id, cancelamento))?.PesoKg)];
            var parteFixa = 0m;
            for (var mes = new DateOnly(inicio.Year, inicio.Month, 1); mes <= fim; mes = mes.AddMonths(1))
                parteFixa += regraCustos.DoMes(fixos, paraRateio, mes, gastos).Lotes.Where(p => p.LoteId == lote.Id).Sum(p => p.Valor);
            var m = ServicoVendaEComida.Margem(grupo, await gado.SuplementosAsync(lote.Id, cancelamento), animais, compras,
                gastos.Where(d => d.LoteId == lote.Id), eventos.Where(e => e.LoteId == lote.Id), parteFixa, fim);
            margens.Add(new(lote.Id, lote.Nome, m.Margem, m.Receita, m.Racao, m.Despesas, m.Saude, m.Fixos, m.FaltaPrecoDaRacao));
        }
        return BaseResult<VendasDto>.CreateSuccess(new(margens, linhas, NotaDaMargem, margens.Any(m => m.FaltaPrecoDaRacao) ? NotaSemPreco : null, hoje,
            contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe));
    }
}
