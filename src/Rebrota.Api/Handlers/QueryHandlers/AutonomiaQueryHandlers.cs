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
/// "Até quando a fazenda aguenta sem chuva" (porta do <c>OnGet</c> de <c>Autonomia/Index</c>): a resposta, as secas
/// longas, a chance de faltar pelos invernos desde 2018, o balanço por fonte, "se uma fonte secar" e as últimas contas.
/// </summary>
public sealed class AutonomiaQueryHandler(ContextoDaFazenda contexto, AutonomiaDaFazendaWeb autonomia, ServicoAutonomia regra,
    RepositorioAutonomia memoria, RepositorioChuva chuva, ServicoChanceDeFaltar chance, ServicoSecaLonga secaLonga, Frases frases, Relogio relogio,
    ComidaDosLotesWeb comidaDosLotes)
    : IRequestHandler<AutonomiaQuery, BaseResult<AutonomiaDto>>
{
    public static string Rotulo(TipoFonte tipo) => tipo switch
    {
        TipoFonte.Comida => "Comida de volume",
        TipoFonte.Complemento => "Complemento",
        _ => "Água",
    };

    public async Task<BaseResult<AutonomiaDto>> Handle(AutonomiaQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var t = frases.Autonomia;
        var entradas = await autonomia.EntradasAsync(id, hoje, cancelamento);
        var conta = autonomia.Calcular(entradas);
        // O lote sem comida lançada ganha a pergunta de um toque ("O que o lote come no cocho hoje?"): a linha genérica
        // "Lance o que o lote come" sai do que falta lançar, para não pedir a mesma coisa duas vezes
        if (!contexto.SoLeitura)
        {
            var semComida = (await comidaDosLotes.PerguntasAsync(entradas, cancelamento)).Where(p => p.Tipo == TipoPerguntaComida.OQueCome)
                .Select(p => Frases.Preencher(t.FaltaComida, ("lote", p.Lote))).ToHashSet();
            if (semComida.Count > 0) conta = conta with { Falta = [.. conta.Falta.Where(f => !semComida.Contains(f))] };
        }
        var seSecar = autonomia.SeSecar(entradas);
        var (comida, agua, primeiro) = regra.FrasesDoCartao(conta, hoje);
        var ultimas = await memoria.UltimasAsync(id, 10, cancelamento);
        var historico = await chuva.ChuvaAsync(id, new DateOnly(2018, 1, 1), hoje, cancelamento);
        var podeSimular = !contexto.SoLeitura && contexto.VeDinheiro;
        FonteNaTelaDto Fonte(FonteDaFazenda f) => new(f, Rotulo(f.Tipo), regra.Faixa(f, hoje), ServicoAutonomia.JaAcabou(f, hoje));

        var secas = secaLonga.Testar(conta, hoje).Select(s => new SecaLongaDto(s.Duracao.Dias, s.Duracao.Rotulo, Datas.Maiuscula(s.Duracao.Lembra), s.Ate,
            Formatos.Data(s.Ate, hoje), s.Comida, secaLonga.Texto(s.Comida), s.Agua, secaLonga.Texto(s.Agua),
            podeSimular ? $"/fazenda/{id}/simulador?h={s.Duracao.Dias}#resultado" : null)).ToList();

        var fontes = conta.Fontes;
        var semDado = fontes.Count(f => f.SemDado is not null);
        var resumoBalanco = fontes.Count == 0 ? "Ainda não há comida com consumo nem fonte de água com gado para fazer a conta."
            : (fontes.Count == 1 ? t.BalancoResumoUma : Frases.Preencher(t.BalancoResumo, ("n", fontes.Count)))
              + (semDado > 0 ? " " + Frases.Preencher(t.BalancoSemDado, ("n", semDado)) : "");

        string? resumoSecar = null;
        if (seSecar.Count > 0)
        {
            var nomes = seSecar.Select(x => x.Fonte).ToList();
            resumoSecar = seSecar.FirstOrDefault(x => x.Alternativas.Count == 0) is { } semOutra
                ? Frases.Preencher(t.SeSecarSemOutra, ("fonte", semOutra.Fonte))
                : Frases.Preencher(t.SeSecarResumo, ("fontes", nomes.Count == 1 ? nomes[0] : string.Join(", ", nomes.Take(nomes.Count - 1)) + " ou " + nomes[^1]));
        }

        string Data(DateOnly? d) => d is { } x ? Formatos.Data(x, hoje) : "—";
        string Periodo(DateOnly? de, DateOnly? ate, string? quem) =>
            (de is null ? "—" : ate is null || ate == de ? Data(de) : $"{Data(de)} a {Data(ate)}") + (quem is { } q ? $" ({q})" : "");

        return BaseResult<AutonomiaDto>.CreateSuccess(new(hoje, new AutonomiaDoCartaoDto(comida, agua, primeiro), regra.Resposta(conta, hoje),
            [.. conta.ComplementosAntes.Select(Fonte)], conta.Falta, secas,
            [.. ServicoChanceDeFaltar.Calcular(conta, historico, EpocaDasChuvas.Da(historico, hoje), hoje).Select(c => chance.Frase(c, hoje))],
            [.. fontes.Select(Fonte)], resumoBalanco,
            [.. seSecar.Select(s => new SeSecarDto(s.Fonte, s.Lotes, s.Animais, [.. s.Alternativas.Select(a =>
                new AlternativaDeFonteDto(a.Nome, a.SemDado is { } sd ? $"sem dado ({sd})" : $"daria {regra.Faixa(a, hoje)}", a.Link))]))],
            resumoSecar,
            [.. ultimas.Select(m => new MemoriaDaAutonomiaDto(m.Data, Data(m.Data), Periodo(m.ComidaDe, m.ComidaAte, m.ComidaPrimeiro),
                Periodo(m.AguaDe, m.AguaAte, m.AguaPrimeiro)))],
            ultimas.Count == 0 ? null : ultimas.Count == 1 ? t.MemoriaResumoUm : Frases.Preencher(t.MemoriaResumo, ("n", ultimas.Count)),
            podeSimular, contexto.SoLeitura, contexto.EmNomeDe, regra.LinhasGuardadas(conta)));
    }
}

/// <summary>
/// "Quanto gado a comida aguenta" (porta do <c>OnGet</c> de <c>Autonomia/Lotacao</c>): a conta até a data escolhida e as
/// frases da tela, a comida guardada e o capim de cada pasto (os sem medida primeiro).
/// </summary>
public sealed class LotacaoQueryHandler(ContextoDaFazenda contexto, LotacaoDaFazendaWeb lotacao, ServicoTelaLotacao tela, Frases frases, Relogio relogio)
    : IRequestHandler<LotacaoQuery, BaseResult<LotacaoDto>>
{
    public async Task<BaseResult<LotacaoDto>> Handle(LotacaoQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var t = frases.Lotacao;
        var dados = await lotacao.CarregarAsync(contexto.Id, hoje, request.Ate, cancelamento);
        var a = dados.Conta;
        var soLeitura = contexto.SoLeitura;
        var pastos = dados.Pastos.OrderBy(p => dados.Medidas.ContainsKey(p.Id)).ThenBy(p => p.Nome, StringComparer.CurrentCulture).ToList();
        string Medida(Area p) => dados.Medidas.TryGetValue(p.Id, out var m)
            ? m.PelaAltura is { } pa
                ? Frases.Preencher(t.MedidaPelaAltura, ("de", Numeros.Kg(m.KgSecoPorTarefa)), ("ate", Numeros.Kg(pa.Ate)),
                    ("data", Formatos.Data(m.Data, hoje)), ("altura", frases.Capim.Altura(pa.Altura).ToLowerInvariant()),
                    ("cobertura", frases.Capim.CoberturaNaFrase(pa.Cobertura)), ("estado", frases.Capim.Estado(pa.Estado).ToLowerInvariant()))
                : Frases.Preencher(!m.DoCorte ? t.Medida : m.Cortes is > 1 ? t.MedidaDosCortes : t.MedidaDoCorte,
                    ("kg", Numeros.Kg(m.KgSecoPorTarefa)), ("data", Formatos.Data(m.Data, hoje)), ("cortes", m.Cortes ?? 1))
            : dados.DoSatelite.TryGetValue(p.Id, out var sat) && dados.Calibracao is { } cal
                ? Frases.Preencher(frases.CapimPeloSatelite.PeloSatelite, ("de", Numeros.Kg(sat.De)), ("ate", Numeros.Kg(sat.Ate)),
                    ("cortes", Numeros.Inteiro(cal.Pares)), ("pastos", Numeros.Inteiro(cal.Pastos)), ("data", Formatos.Data(sat.Leitura, hoje)))
                : t.SemMedida;
        var sobraIntro = tela.SobraIntro(a);

        return BaseResult<LotacaoDto>.CreateSuccess(new(hoje, request.Ate, a, tela.Resposta(a), tela.Falta(a), tela.SoPasto(a), tela.Dias(a), sobraIntro,
            sobraIntro is null ? [] : [.. a.Sobras.Select(s => new SobraNaTelaDto(s.Lote.Id, tela.Sobra(s), soLeitura ? null : $"/lote/{s.Lote.Id}/detalhe"))],
            tela.Avisos(a), [.. a.Reservas.Select(r => tela.Reserva(r, a.DemandaKgDia > 0))],
            [.. pastos.Select(p => new PastoDaLotacaoDto(p.Id, p.Nome, Medida(p), dados.Medidas.TryGetValue(p.Id, out var m) ? m.Id : null))],
            dados.Calibracao is null && pastos.Any(p => !dados.Medidas.ContainsKey(p.Id)) ? frases.CapimPeloSatelite.SemCalibracao : null,
            tela.ComoFunciona(dados.Parametros, dados.MateriaSeca), Guid.NewGuid(), soLeitura, contexto.EmNomeDe));
    }
}

/// <summary>
/// O simulador "E se..." (porta do <c>OnGet</c> de <c>Simulador/Index</c>): a conta antes e depois das mudanças, o
/// dinheiro para atravessar, o "Fiz isso" de cada mudança e os cenários guardados. Simular não grava nada.
/// </summary>
public sealed class SimuladorQueryHandler(ContextoDaFazenda contexto, SimuladorDaFazenda simulador, RepositorioCenarios cenarios,
    ServicoSecaLonga secaLonga, Relogio relogio) : IRequestHandler<SimuladorQuery, BaseResult<SimuladorDto>>
{
    public async Task<BaseResult<SimuladorDto>> Handle(SimuladorQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var s = await simulador.MontarAsync(contexto.Fazenda, request.Premissas, cancelamento);
        var hoje = s.Hoje;
        var r = s.Resultado;
        var soLeitura = contexto.SoLeitura;
        var p = s.Premissas;
        var lotes = s.Entradas.Lotes.Select(l => l.Lote).ToList();
        var focoVenda = p.Foco == "venda" && lotes.Any(l => l.Id == p.VLote);
        var outraMudanca = s.Compra is not null || s.Trato is not null || s.Segurar is not null || s.CarroPipa is not null;
        var fim = r.Horizonte;
        LadoDoCenarioDto Lado(AutonomiaDaFazenda a)
        {
            var (comida, agua) = (ServicoSecaLonga.Chega(a.Comida, fim), ServicoSecaLonga.Chega(a.Agua, fim));
            return new(comida, secaLonga.Texto(comida), simulador.Faixa(a.Comida, hoje), agua, secaLonga.Texto(agua), simulador.Faixa(a.Agua, hoje));
        }
        var semConta = ServicoSecaLonga.Chega(r.Antes.Comida, fim) == Chegada.SemDado;
        var semContaAlgum = semConta || ServicoSecaLonga.Chega(r.Antes.Agua, fim) == Chegada.SemDado;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        LinkDoAvisoDto? FizIsso(string texto, string endereco) => soLeitura ? null : new(texto, endereco);

        MudancaSimuladaDto? venda = r.ReceitaDaVenda is { } receita && s.Venda is { } v
            ? new($"Vender {v.Animais} de {s.NomeDoLote(v.LoteId)}",
                [$"Receita estimada: {SimuladorDaFazenda.Reais(receita)}, pelo peso da última pesagem{(v.PrecoCabeca is null ? " e o preço da arroba informado" : "")}."],
                FizIsso("Fiz isso: lançar a venda", $"/lote/{v.LoteId}/venda?animais={v.Animais}{(v.PrecoArroba is { } pa ? $"&arroba={pa.ToString(inv)}" : "")}"))
            : null;
        MudancaSimuladaDto? compra = r.CustoDaCompra is { } custoCompra && s.Compra is { } c
            ? new($"Comprar {Numeros.Kg(c.Kg)} de {c.Produto.NomeNaTela}", [$"Custa cerca de {Numeros.Reais(custoCompra)}."],
                FizIsso("Fiz isso: lançar a compra", $"/fazenda/{id}/estoque/compra?tipoProduto={c.Produto.Tipo}&nome={Uri.EscapeDataString(c.Produto.Nome ?? "")}" +
                    $"&kg={c.Kg.ToString(inv)}&valor={custoCompra.ToString(inv)}"))
            : null;
        MudancaSimuladaDto? trato = s.Trato is { } tr
            ? new($"Mudar o trato de {s.NomeDoLote(tr.LoteId)}",
                [$"Custo da comida do lote por dia: {Numeros.Reais(r.TratoPorDiaAntes ?? 0)} hoje, {Numeros.Reais(r.TratoPorDiaDepois ?? 0)} com a mudança (pelo preço da última compra)."],
                FizIsso("Fiz isso: mudar o que ele come", $"/lote/{tr.LoteId}#come"))
            : null;
        MudancaSimuladaDto? segurar = r.Segurar is { } sg
            ? new($"Vender {sg.Lote} agora ou daqui a {sg.Dias} dias",
                [$"Vender agora: {SimuladorDaFazenda.Reais(sg.ReceitaAgora)}", $"Vender daqui a {sg.Dias} dias: {SimuladorDaFazenda.Reais(sg.ReceitaDepois)}",
                 $"Comida no período: {SimuladorDaFazenda.Reais(sg.CustoDeManter)}",
                 $"Quanto custa esperar: {SimuladorDaFazenda.Reais(sg.Diferenca)} (a mais ou, se negativo, a menos)",
                 "O peso vai de nenhum ganho até o ganho das últimas pesagens (na seca o ganho cai). Os custos fixos não entram aqui. A decisão é sua.",
                 .. sg.ComidaOuAguaAcabaAntes ? ["Risco de esperar: pela conta, a comida ou a água pode acabar antes desse prazo."] : Array.Empty<string>()],
                null)
            : null;

        var dinheiroExplica = semConta
            ? "Falta lançar o que cada lote come. Sem isso, não dá para saber quanto vai gastar com comida."
              + (r.CustosFixos > 0 ? $" Só os custos fixos do período já somam {Numeros.Reais(r.CustosFixos)}." : "")
            : $"Comida que falta comprar ({SimuladorDaFazenda.Reais(r.DinheiroComida)}){(r.CustoCarroPipa is { } pipa ? $", o carro-pipa ({Numeros.Reais(pipa)})" : "")} " +
              $"mais os custos fixos do período ({Numeros.Reais(r.CustosFixos)}). O que já está no estoque não entra: já foi pago.";
        var resultado = new ResultadoDoSimuladorDto(r, $"Numa seca {s.NomeDaSeca}", $"Sem chuva até {Formatos.Data(r.Horizonte, hoje)}.", Lado(r.Antes),
            s.TemMudanca ? Lado(r.Depois) : null, semContaAlgum, s.Horizonte > 180, semConta ? null : SimuladorDaFazenda.Reais(r.Dinheiro), dinheiroExplica,
            semConta ? [] : [.. r.Falta.Select(x => $"Falta {SimuladorDaFazenda.Kg(x.Kg)} de {x.Produto}" +
                (x.Reais is { } rs ? $": {SimuladorDaFazenda.Reais(rs)}" : " (sem preço: lance uma compra para a conta ter o preço)"))],
            venda, compra, trato, segurar);

        var guardados = await cenarios.ListarAsync(id, cancelamento);
        return BaseResult<SimuladorDto>.CreateSuccess(new(hoje, s.Horizonte, s.ChuvaValida, SimuladorDaFazenda.DiasMaximosChuva, s.NomeDaSeca,
            [.. secaLonga.Duracoes.Where(d => ServicoSimulador.Horizontes.Contains(d.Dias))], focoVenda, s.TemMudanca, outraMudanca, p,
            s.SugeridoVenda, s.SugeridoSegurar, s.Pracas, [.. lotes.Select(l => new LoteDoSimuladorDto(l.Id, l.Nome, l.Quantidade, l.PesoKg))],
            s.ItensDoTrato, [.. s.Tanques.Select(x => new TanqueDto(x.Id, x.Nome))], resultado, s.Consulta, s.Resumo,
            [.. guardados.Select(g =>
            {
                var dia = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(g.CriadoEm, relogio.Fuso).DateTime);
                return new CenarioGuardadoDto(g.Id, dia, Formatos.Data(dia, hoje), g.Resumo, $"/fazenda/{id}/simulador?{g.Consulta}");
            })],
            soLeitura, contexto.EmNomeDe));
    }
}
