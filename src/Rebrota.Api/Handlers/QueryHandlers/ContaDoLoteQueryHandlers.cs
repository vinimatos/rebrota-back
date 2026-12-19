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

/// <summary>
/// A compra e as metas do lote (porta do <c>OnGet</c> de <c>Gado/Conta</c>): só lote de corte ativo com cotação de venda
/// (os outros: 404). Tela de dinheiro.
/// </summary>
public sealed class ContaDoLoteQueryHandler(ItensDaFazenda itens, RepositorioGado gado, RepositorioContaDoLote contas, ServicoResultadoDoLote regra,
    ServicoGanho ganho, Frases frases, Relogio relogio) : IRequestHandler<ContaDoLoteQuery, BaseResult<ContaDoLoteFormDto>>
{
    public async Task<BaseResult<ContaDoLoteFormDto>> Handle(ContaDoLoteQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote || !ServicoResultadoDoLote.ServePara(lote))
            return BaseResult<ContaDoLoteFormDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var t = frases.ResultadoLote;
        var atual = await contas.DoLoteAsync(lote.FazendaId, lote.Id, cancelamento);
        var medido = ganho.GanhoParaProjetar(await gado.PesagensAsync(lote.Id, cancelamento), hoje)?.GanhoPorDia;
        var suplementoDia = ContasDosLotes.CustoDoDia(await gado.SuplementosAsync(lote.Id, cancelamento));

        CamposDaContaDto campos;
        DateOnly? data;
        if (atual is { Conta: var c })
        {
            campos = new(Texto(c.ValorCompra), c.AnimaisCompra.ToString(Numeros.PtBr), Texto(c.PesoEntradaKg), Texto(c.MetaRecriaArrobas),
                Texto(c.MetaVendaArrobas), Texto(c.GanhoRecria), Texto(c.GanhoEngorda), Texto(c.Suplemento), Texto(c.CustoMesCabeca));
            data = c.DataEntrada;
        }
        else
        {
            var pesoEntrada = lote.PesoMedioKg ?? (await gado.ResumoAsync(lote.Id, cancelamento))?.PesoKg;
            var metaRecria = pesoEntrada is { } p && p >= ServicoResultadoDoLote.MetaRecriaPadrao * regra.KgPorArroba
                ? null : Texto(ServicoResultadoDoLote.MetaRecriaPadrao);
            // Vindo da calculadora "É uma boa compra?": os números dela
            campos = new(Ler(request.Valor), Ler(request.Animais) ?? lote.Quantidade.ToString(Numeros.PtBr), Ler(request.Peso) ?? Texto(pesoEntrada),
                request.RecriaEnviada ? Ler(request.Recria) : metaRecria, Ler(request.Venda) ?? Texto(ServicoResultadoDoLote.MetaVendaPadrao),
                Ler(request.Ganho), Ler(request.GanhoEngorda), Ler(request.Suplemento), Ler(request.Custo));
            data = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(lote.CriadoEm, relogio.Fuso).DateTime);
        }
        var ajudaGanho = medido is { } m ? $"{t.CampoGanhoAjuda} ({Numeros.Kg(Math.Round(m, 2))})" : t.CampoGanhoCalcAjuda;
        var ajudaSuplemento = suplementoDia > 0 ? Frases.Preencher(t.CampoSuplementoDoLote, ("valor", Numeros.Reais(suplementoDia))) : t.CampoSuplementoAjuda;
        return BaseResult<ContaDoLoteFormDto>.CreateSuccess(new(lote.Nome, hoje, regra.KgPorArroba, atual is null, campos, data, atual?.Rastro.Versao,
            medido is null, ajudaGanho, Frases.Preencher(t.CampoPesoAjuda, ("kg", Numeros.UmaCasa(regra.KgPorArroba))), ajudaSuplemento, suplementoDia),
            t.FormTitulo);
    }

    public static string? Texto(decimal? valor) => valor?.ToString("0.##", Numeros.PtBr);

    /// <summary>Um número que veio no endereço (com ponto decimal), no jeito do campo (com vírgula).</summary>
    public static string? Ler(string? texto) =>
        decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0 ? Texto(v) : null;
}

/// <summary>
/// "É uma boa compra?" (porta de <c>Gado/Compra</c>, com as frases que a view montava): a mesma conta do lote, com o custo
/// da fazenda dos custos fixos e a arroba de hoje da praça mais perto. Não grava nada. Tela de dinheiro.
/// </summary>
public sealed class CompraQueryHandler(ContextoDaFazenda contexto, ContasDosLotes contas, PracasDaFazenda pracas, ServicoResultadoDoLote regra,
    Frases frases, Relogio relogio) : IRequestHandler<CompraQuery, BaseResult<CompraDto>>
{
    /// <summary>O que se compra, na ordem da lista (o mais comum primeiro).</summary>
    public static readonly CategoriaLote[] Categorias =
        [CategoriaLote.Bezerro, CategoriaLote.Garrote, CategoriaLote.Boi, CategoriaLote.Novilha, CategoriaLote.Vaca];

    public async Task<BaseResult<CompraDto>> Handle(CompraQuery q, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var t = frases.ResultadoLote;
        var fazenda = contexto.Fazenda;
        var categoria = RotulosGado.TentarLer(q.Categoria, out var lida) && Categorias.Contains(lida) ? lida : CategoriaLote.Bezerro;
        var arrobaHoje = (await pracas.CarregarAsync(fazenda, ServicoResultadoDoLote.CotacaoDaVenda(categoria), cancelamento))?.Sugerida;
        var ganhoDosLotes = await contas.GanhoMedioAsync(fazenda.Id, cancelamento);
        var enviado = new[] { q.Animais, q.Preco, q.Peso, q.Ganho }.Any(v => !string.IsNullOrWhiteSpace(v));
        var venda = q.Venda ?? Texto(ServicoResultadoDoLote.MetaVendaPadrao);
        var recria = enviado ? q.Recria : q.Recria ?? Texto(ServicoResultadoDoLote.MetaRecriaPadrao);
        var campos = new Dictionary<string, string?>
        {
            ["animais"] = q.Animais, ["preco"] = q.Preco, ["peso"] = q.Peso, ["ganho"] = q.Ganho, ["venda"] = venda, ["recria"] = recria,
            ["ganhoEngorda"] = q.GanhoEngorda, ["suplemento"] = q.Suplemento, ["custo"] = q.Custo, ["arroba"] = q.Arroba,
        };
        var (animais, preco, peso, ganho) = (Numeros.Ler(q.Animais), Numeros.Ler(q.Preco), Numeros.Ler(q.Peso), Numeros.Ler(q.Ganho));
        // O custo da fazenda para estes animais: a parte deles, pelo peso, com eles já contados entre os da fazenda
        var custoDosFixos = enviado
            ? await contas.CustoPorCabecaAsync(fazenda.Id, animais is { } qtd && qtd == decimal.Truncate(qtd) && qtd is > 0 and <= 100_000 ? (int)qtd : null,
                peso, cancelamento)
            : await contas.CustoPorCabecaAsync(fazenda.Id, null, null, cancelamento);

        var ajudaGanho = ganhoDosLotes is { } medio ? Frases.Preencher(t.CalcMeusLotes, ("ganho", Numeros.Kg(medio))) : t.CampoGanhoCalcAjuda;
        var ajudaCusto = custoDosFixos is { } fixos ? Frases.Preencher(t.CampoCustoMesCalcAjuda, ("valor", Numeros.Reais(fixos))) : null;
        var ajudaArroba = arrobaHoje is { } h
            ? Frases.Preencher(t.ArrobaDaPraca, ("valor", Numeros.Reais(h.Preco)), ("praca", h.Cotacao.Praca), ("data", Formatos.Data(h.Cotacao.Data, hoje)))
            : t.CalcSemArroba;
        var ajudaPeso = Frases.Preencher(t.CampoPesoAjuda, ("kg", Numeros.UmaCasa(regra.KgPorArroba)));
        var categorias = Categorias.Select(c => new CategoriaDaCompraDto(c.Banco(), c.Nome())).ToList();
        CompraDto Resposta(IReadOnlyList<string> faltam, IReadOnlyDictionary<string, string> erros, bool semGanho, RespostaDaCompraDto? resposta) =>
            new(categorias, categoria.Banco(), regra.KgPorArroba, campos, ajudaGanho, ajudaCusto, ajudaArroba, arrobaHoje?.Preco, ajudaPeso, enviado, faltam,
                faltam.Count == 0 ? null : Frases.Preencher(t.CalcFalta, ("campos", string.Join(", ", faltam.Select(f => f.ToLowerInvariant())))),
                erros, semGanho, resposta, enviado ? LinkCadastrar(fazenda.Id, categoria, q, venda, recria) : null, hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe);
        if (!enviado) return BaseResult<CompraDto>.CreateSuccess(Resposta([], new Dictionary<string, string>(), false, null), t.CalcTitulo);

        IReadOnlyList<string> faltam = [.. new[] { (q.Animais, t.CalcAnimais), (q.Preco, t.CalcPreco), (q.Peso, t.CalcPeso), (q.Ganho, t.CampoGanho) }
            .Where(x => string.IsNullOrWhiteSpace(x.Item1)).Select(x => x.Item2)];
        var (vendaN, recriaN, ganhoEngorda) = (Numeros.Ler(venda), Numeros.Ler(recria), Numeros.Ler(q.GanhoEngorda));
        var (suplemento, custo, arroba) = (Numeros.Ler(q.Suplemento), Numeros.Ler(q.Custo), Numeros.Ler(q.Arroba));
        var validacao = regra.Validar(animais, preco is { } p && animais is { } a ? p * a : preco, peso, null, recriaN, vendaN, ganho, ganhoEngorda,
            suplemento, custo, hoje, exigeData: false);
        // O valor da compra é o preço de cada um; o ganho visível vale para a recria
        foreach (var (de, para) in new[] { ("Valor", "Preco"), ("GanhoRecria", "Ganho"), ("CustoMes", "Custo"), ("MetaVenda", "Venda"), ("MetaRecria", "Recria") })
            if (validacao.Remove(de, out var mensagem)) validacao[para] = mensagem;
        if (ganho is null && !validacao.ContainsKey("Ganho") && !string.IsNullOrWhiteSpace(q.Ganho)) validacao["Ganho"] = t.ErroGanho;
        if (arroba is { } ar && (ar <= 0 || ar > 10_000)) validacao["Arroba"] = t.ErroValor;
        // O que está vazio só "falta" (sem vermelho); o vermelho é para o que foi escrito errado
        var erros = validacao.Select(e => (Campo: Application.Erros.Chave(e.Key), e.Value))
            .Where(e => !string.IsNullOrWhiteSpace(campos.GetValueOrDefault(e.Campo))).ToDictionary(e => e.Campo, e => e.Value);
        if (faltam.Count > 0 || erros.Count > 0) return BaseResult<CompraDto>.CreateSuccess(Resposta(faltam, erros, false, null), t.CalcTitulo);

        var (custoUsado, origem) = custo is { } c ? (c, OrigemCustoFazenda.Informado)
            : custoDosFixos is { } f ? (f, OrigemCustoFazenda.CustosFixos) : (0m, OrigemCustoFazenda.Nenhum);
        var (arrobaConta, deHoje) = arroba is { } digitada ? (digitada, false) : (arrobaHoje?.Preco, arrobaHoje is not null);
        var n = (int)animais!.Value;
        var entrada = new EntradaResultado(n, preco!.Value * n, hoje, peso!.Value, hoje, recriaN, vendaN!.Value, ganho, ganhoEngorda, null,
            suplemento ?? 0, custoUsado, 0, arrobaConta);
        if (regra.Calcular(entrada, hoje) is not { } r) return BaseResult<CompraDto>.CreateSuccess(Resposta([], erros, true, null), t.CalcTitulo);

        decimal? maximo = arrobaConta is { } ac ? ServicoResultadoDoLote.PrecoMaximoPorCabeca(r, ac, n) : null;
        string? veredito = r.Situacao switch
        {
            SituacaoResultado.Lucro => t.BoaCompra, SituacaoResultado.Empata => t.NoLimite, SituacaoResultado.Prejuizo => t.NaoCompensa, _ => null,
        };
        var manchete = regra.Manchete(r);
        var resposta = new RespostaDaCompraDto(
            veredito ?? Frases.Preencher(t.CalcEquilibrioTitulo, ("valor", Numeros.Reais(r.PrecoEquilibrio))),
            r.Situacao.Banco(),
            r.Situacao == SituacaoResultado.SemPreco ? null : new SeloDto(SeloDoResultado.Selo(r.Situacao).Banco(), SeloDoResultado.Texto(r.Situacao, t)),
            manchete,
            manchete is null ? null : regra.ComAArroba(arrobaConta!.Value, deHoje),
            manchete is null ? t.CalcSemArroba : null,
            maximo is > 0 ? Frases.Preencher(t.PrecoMaximo, ("valor", Numeros.ReaisRedondo(maximo.Value))) : null,
            maximo is <= 0,
            maximo is > 0 && arrobaConta is { } aj ? Frases.Preencher(t.PrecoMaximoAjuda, ("arroba", regra.ComAArroba(aj, deHoje))) : null,
            veredito is null ? null : regra.Equilibrio(r),
            regra.Fases(r, hoje),
            regra.Faixa(r),
            [.. regra.Custos(r).Select(x => new RotuloValorDto(x.Rotulo, x.Valor))],
            regra.DeOndeVeio(r, custoUsado, origem, r.Suplemento > 0),
            regra.ComoFunciona);
        return BaseResult<CompraDto>.CreateSuccess(Resposta([], erros, false, resposta), t.CalcTitulo);
    }

    /// <summary>
    /// "Cadastrar este lote": o cadastro com o tipo e a quantidade, e os números da conta (com ponto decimal) para a compra
    /// do lote, que abre depois do cadastro já preenchida.
    /// </summary>
    private static string LinkCadastrar(Guid fazendaId, CategoriaLote categoria, CompraQuery q, string? venda, string? recria)
    {
        static string N(decimal? v) => v?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        var animais = Numeros.Ler(q.Animais);
        var conta = new List<string>
        {
            $"valor={N(Numeros.Ler(q.Preco) * animais)}", $"animais={N(animais)}", $"peso={N(Numeros.Ler(q.Peso))}", $"venda={N(Numeros.Ler(venda))}",
            $"recria={N(Numeros.Ler(recria))}", $"ganho={N(Numeros.Ler(q.Ganho))}",
        };
        if (Numeros.Ler(q.GanhoEngorda) is { } ge) conta.Add($"ganhoEngorda={N(ge)}");
        if (Numeros.Ler(q.Suplemento) is { } s) conta.Add($"suplemento={N(s)}");
        if (Numeros.Ler(q.Custo) is { } c) conta.Add($"custo={N(c)}");
        return $"/fazenda/{fazendaId}/gado/novo?categoria={categoria.Banco()}&quantidade={N(animais)}&conta={Uri.EscapeDataString(string.Join("&", conta))}";
    }

    private static string Texto(decimal valor) => valor.ToString("0.##", Numeros.PtBr);
}
