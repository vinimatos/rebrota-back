using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Manutenção da fazenda, sem banco e sem tela: como está cada estrutura (problema em aberto, revisão vencida), os
/// pontos de "O que merece sua atenção?" e o custo para o relatório financeiro.
/// </summary>
public sealed class ServicoManutencao(Frases frases)
{
    public ServicoManutencao() : this(Frases.Padrao) { }

    public const int TamanhoNome = 60;
    public const int TamanhoDescricao = 300;

    private FrasesManutencao Textos => frases.Manutencao;

    /// <summary>A estrutura. Erros por campo ("Tipo", "Nome", "Ponto").</summary>
    public static Dictionary<string, string> ValidarEstrutura(TipoEstrutura? tipo, string? nome, double? latitude, double? longitude)
    {
        var erros = new Dictionary<string, string>();
        if (tipo is null) erros["Tipo"] = "Escolha o que é.";
        if (string.IsNullOrWhiteSpace(nome)) erros["Nome"] = "Dê um nome, ex.: bebedouro do pasto de baixo.";
        else if (nome.Trim().Length > TamanhoNome) erros["Nome"] = $"Use até {TamanhoNome} letras.";
        if ((latitude is null) != (longitude is null) || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            erros["Ponto"] = "O ponto no mapa não foi entendido. Marque de novo.";
        return erros;
    }

    /// <summary>
    /// Quantos são e as medidas, conforme o tipo (o que não é do tipo é ignorado: o formulário esconde, mas pode mandar).
    /// Quantidade em branco vale 1; as medidas são opcionais. Erros por campo ("Quantidade", "Comprimento", "Litros", "Extensao").
    /// </summary>
    public (Dictionary<string, string> Erros, MedidasEstrutura Medidas) ValidarMedidas(TipoEstrutura? tipo, string? quantidade, string? comprimento,
        string? litros, string? extensao)
    {
        var erros = new Dictionary<string, string>();
        if (tipo is not { } t) return (erros, MedidasEstrutura.Uma);
        var quantos = 1;
        if (t.SeConta() && !string.IsNullOrWhiteSpace(quantidade))
        {
            if (Inteiro(quantidade, 1, 9999) is { } q) quantos = q;
            else erros["Quantidade"] = Textos.QuantidadeErro;
        }
        decimal? cada = null;
        if (t.MedeComprimento() && !string.IsNullOrWhiteSpace(comprimento))
        {
            var lido = Numeros.Ler(comprimento);
            if (lido is >= 0.2m and <= 50m && lido == Math.Round(lido.Value, 2)) cada = lido;
            else erros["Comprimento"] = Textos.ComprimentoErro;
        }
        int? litrosCada = null;
        if (t.MedeLitros() && !string.IsNullOrWhiteSpace(litros))
        {
            litrosCada = Inteiro(litros, 10, 100_000);
            if (litrosCada is null) erros["Litros"] = Textos.LitrosErro;
        }
        int? metros = null;
        if (t.MedeExtensao() && !string.IsNullOrWhiteSpace(extensao))
        {
            metros = Inteiro(extensao, 1, 1_000_000);
            if (metros is null) erros["Extensao"] = Textos.ExtensaoErro;
        }
        return (erros, new MedidasEstrutura(quantos, cada, litrosCada, metros));

        static int? Inteiro(string texto, int minimo, int maximo) =>
            Numeros.Ler(texto) is { } v && v == Math.Floor(v) && v >= minimo && v <= maximo ? (int)v : null;
    }

    /// <summary>
    /// A quantidade e as medidas em palavras, para a lista e a ficha: "12 cochos de 0,85 m (10,2 m de cocho)",
    /// "3 bebedouros de 500 litros", "800 m de cerca", "4 porteiras". Nulo quando não há o que dizer (uma só, sem medida).
    /// </summary>
    public string? Medida(Estrutura e)
    {
        var m = e.Medidas ?? MedidasEstrutura.Uma;
        var quantos = e.Tipo.Quantos(e.Quantidade);
        switch (e.Tipo)
        {
            case TipoEstrutura.Cocho when m.ComprimentoM is { } cada:
                var total = Preencher(Textos.MetrosDeCocho, ("metros", Numeros.Metros(e.MetrosDeCocho!.Value)));
                return e.Quantidade == 1 ? total
                    : Preencher(Textos.ComTotal, ("texto", Preencher(Textos.CadaDe, ("quantos", quantos), ("cada", Numeros.Metros(cada)))), ("total", total));
            case TipoEstrutura.Bebedouro when m.LitrosCada is { } litros:
                var deCada = Preencher(Textos.Litros, ("litros", Numeros.Inteiro(litros)));
                return e.Quantidade == 1 ? deCada : Preencher(Textos.CadaDe, ("quantos", quantos), ("cada", deCada));
            case TipoEstrutura.Cerca:
                return m.ExtensaoM is { } metros ? Preencher(Textos.MetrosDeCerca, ("metros", Numeros.Metros(metros))) : null;
            default:
                return e.Quantidade > 1 ? quantos : null;
        }
    }

    /// <summary>
    /// O total de cada tipo na fazenda, na ordem dos tipos: quantos, em quantos pastos e, quando todos têm a medida, os
    /// metros de cocho e de cerca e os litros dos bebedouros.
    /// </summary>
    public static IReadOnlyList<TotalDeEstruturas> Totais(IEnumerable<Estrutura> estruturas) =>
        [.. estruturas.GroupBy(e => e.Tipo).OrderBy(g => g.Key).Select(g =>
        {
            var lista = g.ToList();
            decimal? metros = g.Key switch
            {
                TipoEstrutura.Cocho when lista.All(e => e.MetrosDeCocho is not null) => lista.Sum(e => e.MetrosDeCocho!.Value),
                TipoEstrutura.Cerca when lista.All(e => e.Medidas?.ExtensaoM is not null) => lista.Sum(e => (decimal)e.Medidas!.ExtensaoM!.Value),
                _ => null,
            };
            int? litros = g.Key == TipoEstrutura.Bebedouro && lista.All(e => e.LitrosDeBebedouro is not null) ? lista.Sum(e => e.LitrosDeBebedouro!.Value) : null;
            return new TotalDeEstruturas(g.Key, lista.Sum(e => e.Quantidade), lista.Where(e => e.AreaId is not null).Select(e => e.AreaId).Distinct().Count(),
                metros, litros);
        })];

    /// <summary>"34 cochos em 3 pastos · 29 m de cocho", "2 cercas · 1.800 m de cerca", "5 bebedouros · 2.500 litros".</summary>
    public string Total(TotalDeEstruturas t)
    {
        var partes = new List<string> { t.Tipo.Quantos(t.Quantidade) + (t.Pastos > 1 ? " " + Preencher(Textos.EmPastos, ("pastos", t.Pastos)) : "") };
        if (t.Metros is { } metros)
            partes.Add(Preencher(t.Tipo == TipoEstrutura.Cerca ? Textos.MetrosDeCerca : Textos.MetrosDeCocho, ("metros", Numeros.Metros(metros))));
        if (t.Litros is { } litros) partes.Add(Preencher(Textos.Litros, ("litros", Numeros.Inteiro(litros))));
        return string.Join(" · ", partes);
    }

    /// <summary>A descrição da despesa da compra ("Cochos de tonel (12)"), no tamanho que a despesa aceita.</summary>
    public string DescricaoDaCompra(Estrutura e)
    {
        var nome = e.Nome.Trim();
        if (e.Quantidade == 1) return nome.Length <= ServicoCustos.TamanhoMaximoDescricao ? nome : nome[..ServicoCustos.TamanhoMaximoDescricao].TrimEnd();
        var sobra = Preencher(Textos.CompraDescricao, ("nome", ""), ("quantidade", Numeros.Inteiro(e.Quantidade))).Length;
        var cabe = ServicoCustos.TamanhoMaximoDescricao - sobra;
        return Preencher(Textos.CompraDescricao, ("nome", nome.Length <= cabe ? nome : nome[..cabe].TrimEnd()), ("quantidade", Numeros.Inteiro(e.Quantidade)));
    }

    // ----------------------------------------------------------------------------- etapa 2: cocho no pasto, afetados, mudança

    /// <summary>
    /// O que vai no cocho, pelos suplementos em uso dos lotes: o que pede mais cocho por cabeça manda. Só sal (ou nada
    /// lançado): sal. Proteinado (e o que não se sabe o que é): proteinado. Ração, proteico-energético e volumoso: ração.
    /// </summary>
    public static UsoDoCocho Uso(IEnumerable<TipoSuplemento> comendo) => comendo.Select(t => t switch
    {
        TipoSuplemento.SalMineral => UsoDoCocho.Sal,
        TipoSuplemento.Proteinado or TipoSuplemento.Outro => UsoDoCocho.Proteinado,
        _ => UsoDoCocho.Racao,
    }).DefaultIfEmpty(UsoDoCocho.Sal).Max();

    /// <summary>O espaço por cabeça para o que vai no cocho, dos parâmetros da fazenda.</summary>
    public static decimal CmPorCabeca(UsoDoCocho uso, ParametrosConfinamento p) => uso switch
    {
        UsoDoCocho.Sal => p.CochoPastoSalCm,
        UsoDoCocho.Proteinado => p.CochoPastoProteinadoCm,
        _ => p.CochoPastoRacaoCm,
    };

    /// <summary>
    /// O cocho de cada pasto que tem cocho cadastrado: os metros em uso (o comprimento de cada um vezes os sem problema
    /// em aberto), o gado que está lá agora e quantos cabem para o que eles comem. Falta o comprimento de algum cocho do
    /// pasto: quantos cabem fica sem conta (seria menos do que é). Pastos pelo nome.
    /// </summary>
    public static IReadOnlyList<CochoDoPasto> CochoNosPastos(IEnumerable<SituacaoEstrutura> situacoes, IReadOnlyList<GadoNoCocho> lotes,
        ParametrosConfinamento parametros) =>
        [.. situacoes.Where(s => s.Estrutura.Tipo == TipoEstrutura.Cocho && s.Estrutura.AreaId is not null)
            .GroupBy(s => s.Estrutura.AreaId!.Value)
            .Select(g =>
            {
                var doPasto = lotes.Where(l => l.AreaId == g.Key).ToList();
                var uso = Uso(doPasto.SelectMany(l => l.Comendo));
                var cm = CmPorCabeca(uso, parametros);
                var semMedida = g.Count(s => s.Estrutura.Medidas?.ComprimentoM is null);
                var metros = g.Sum(s => (s.Estrutura.Medidas?.ComprimentoM ?? 0) * s.EmUso);
                return new CochoDoPasto(g.Key, g.First().Estrutura.AreaNome ?? "", doPasto.Sum(l => l.Animais), uso, cm, metros, semMedida,
                    semMedida > 0 || cm <= 0 ? null : (int)Math.Floor(metros * 100 / cm));
            })
            .OrderBy(c => c.AreaNome, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// O cocho do pasto em palavras, para a ficha do cocho: dá ou não para o gado de lá, ou o que falta para a conta.
    /// </summary>
    public string TextoDoCocho(CochoDoPasto c)
    {
        if (c.SemMedida > 0)
            return Preencher(Textos.CochoSemMedida, ("grupos", c.SemMedida == 1 ? "1 cadastro" : $"{Numeros.Inteiro(c.SemMedida)} cadastros"));
        if (c.Animais == 0) return Preencher(Textos.CochoSemGado, ("pasto", c.AreaNome));
        var modelo = !c.Falta ? Textos.CochoDa : c.Cabem == 0 ? Textos.CochoNenhum : Textos.CochoFalta;
        return Preencher(modelo, ("pasto", c.AreaNome), ("animais", Numeros.Inteiro(c.Animais)),
            ("uso", c.Uso.Nome()), ("cabem", Numeros.Inteiro(c.Cabem!.Value)), ("falta", Numeros.Inteiro(c.Animais - c.Cabem.Value)));
    }

    /// <summary>"Cocho curto" em "O que merece sua atenção?": o pasto com gado e cocho que não dá para todos.</summary>
    public IReadOnlyList<PontoDeAtencao> PontosDoCocho(IEnumerable<CochoDoPasto> cochos) =>
        [.. cochos.Where(c => c.Falta).Select(c => new PontoDeAtencao(RecursoAtencao.Manutencao, 2, c.AreaId, c.AreaNome, Textos.CochoRotulo,
            Preencher(c.Cabem == 0 ? Textos.CochoCurtoNenhum : Textos.CochoCurto, ("pasto", c.AreaNome), ("cabem", Numeros.Inteiro(c.Cabem!.Value)), ("uso", c.Uso.Nome()),
                ("animais", Numeros.Inteiro(c.Animais))),
            Textos.PorQueCocho, Textos.ConferirCocho, null, OrigemDado.Produtor))];

    /// <summary>
    /// Quantos o problema ou o reparo pegou: só num grupo (mais de um); em branco, não informado. Erro em palavras ou nulo;
    /// <paramref name="lido"/> fica com o número.
    /// </summary>
    public string? ValidarAfetados(Estrutura e, string? texto, out int? lido)
    {
        lido = null;
        if (e.Quantidade <= 1 || string.IsNullOrWhiteSpace(texto)) return null;
        if (Numeros.Ler(texto) is { } v && v == Math.Floor(v) && v >= 1 && v <= e.Quantidade) { lido = (int)v; return null; }
        return Preencher(Textos.AfetadosErro, ("quantidade", Numeros.Inteiro(e.Quantidade)));
    }

    /// <summary>
    /// Levar para outro pasto: quantos (o grupo que não se conta vai inteiro), o destino (um grupo de lá ou um pasto) e o
    /// dia. Erros por campo ("Quantos", "Destino", "NomeNovo", "DiaMudanca").
    /// </summary>
    public Dictionary<string, string> ValidarMudanca(Estrutura e, string? quantos, bool temDestino, string? nomeNovo, bool grupoNovo,
        DateOnly? dia, DateOnly hoje, out int quantidade)
    {
        var erros = new Dictionary<string, string>();
        quantidade = e.Quantidade;
        if (e.Tipo.SeConta() && e.Quantidade > 1)
        {
            if (Numeros.Ler(quantos) is { } v && v == Math.Floor(v) && v >= 1 && v <= e.Quantidade) quantidade = (int)v;
            else erros["Quantos"] = Preencher(Textos.MudarErroQuantos, ("quantidade", Numeros.Inteiro(e.Quantidade)));
        }
        if (!temDestino) erros["Destino"] = Textos.MudarErroDestino;
        if (grupoNovo)
        {
            if (string.IsNullOrWhiteSpace(nomeNovo)) erros["NomeNovo"] = "Dê um nome, ex.: cochos de tonel.";
            else if (nomeNovo.Trim().Length > TamanhoNome) erros["NomeNovo"] = $"Use até {TamanhoNome} letras.";
        }
        if (dia is null) erros["DiaMudanca"] = "Informe o dia.";
        else if (dia > hoje) erros["DiaMudanca"] = "O dia não pode ser depois de hoje.";
        return erros;
    }

    /// <summary>
    /// Grupos para juntar: do mesmo tipo que se conta, outro cadastro, com as mesmas medidas (senão os metros de cocho ou
    /// os litros ficariam errados).
    /// </summary>
    public static bool PodeJuntar(Estrutura de, Estrutura com) =>
        de.Id != com.Id && de.Tipo == com.Tipo && de.Tipo.SeConta()
        && (de.Medidas ?? MedidasEstrutura.Uma) with { Quantidade = 1 } == (com.Medidas ?? MedidasEstrutura.Uma) with { Quantidade = 1 };

    /// <summary>A mudança vista da ficha da estrutura: "12 levados para Pasto da Casa", "12 vieram de Pasto da Represa".</summary>
    public string TextoDaMudanca(MudancaDeEstrutura m, long estruturaId, TipoEstrutura tipo)
    {
        var quantos = tipo.Quantos(m.Quantidade);
        var de = m.DeArea ?? Textos.SemPasto;
        var para = m.ParaArea ?? Textos.SemPasto;
        if (m.DeEstruturaId == m.ParaEstruturaId) return Preencher(Textos.MudarTodo, ("de", de), ("para", para));
        return m.DeEstruturaId == estruturaId
            ? Preencher(Textos.MudarSaiu, ("quantos", quantos), ("para", para))
            : Preencher(Textos.MudarVeio, ("quantos", quantos), ("de", de));
    }

    /// <summary>O problema, reparo ou revisão. Erros por campo ("Tipo", "Descricao", "Custo", "Data", "ProximaRevisao").</summary>
    public static Dictionary<string, string> ValidarOcorrencia(TipoOcorrencia? tipo, string? descricao, decimal? custo, DateOnly? data,
        DateOnly? proximaRevisao, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (tipo is null) erros["Tipo"] = "Escolha: problema, reparo ou revisão.";
        if (string.IsNullOrWhiteSpace(descricao))
            erros["Descricao"] = tipo == TipoOcorrencia.Problema ? "Conte o problema, ex.: vazando na boia." : "Conte o que foi feito.";
        else if (descricao.Trim().Length > TamanhoDescricao) erros["Descricao"] = $"Use até {TamanhoDescricao} letras.";
        if (custo is < 0 or > 100_000_000) erros["Custo"] = "Informe o valor em reais, ex.: 120.";
        if (data is null) erros["Data"] = "Informe o dia.";
        else if (data > hoje) erros["Data"] = "O dia não pode ser depois de hoje.";
        if (proximaRevisao is not null && data is not null && proximaRevisao <= data)
            erros["ProximaRevisao"] = "A próxima revisão tem de ser depois deste dia.";
        return erros;
    }

    /// <summary>Os níveis que o produtor escolhe, como ele vê a cisterna (o número fica para a conta).</summary>
    public static readonly IReadOnlyList<(int Pct, string Texto)> Niveis =
        [(100, "Cheia"), (75, "Três quartos"), (50, "Pela metade"), (25, "Um quarto"), (10, "Quase vazia"), (0, "Vazia")];

    /// <summary>O fundo que não se usa (a bomba ou a torneira não puxam), como o produtor escolhe.</summary>
    public static readonly IReadOnlyList<(int Pct, string Texto)> Fundos =
        [(0, "Usa até o fim"), (10, "Fica um pouco"), (25, "Fica um quarto")];

    /// <summary>O nome do nível na tela ("Pela metade"); fora da lista, a porcentagem.</summary>
    public static string NomeDoNivel(int pct) => Niveis.FirstOrDefault(n => n.Pct == pct).Texto ?? $"{pct}%";

    /// <summary>
    /// A medição do nível. Sem nível, não há medição (só a capacidade e os lotes são salvos): nada a validar.
    /// Erros por campo ("Nivel", "DataNivel", "Metodo").
    /// </summary>
    public static Dictionary<string, string> ValidarMedicao(int? nivel, DateOnly? data, MetodoMedicao? metodo, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (nivel is null) return erros;
        if (Niveis.All(n => n.Pct != nivel)) erros["Nivel"] = "Escolha como está o nível.";
        if (data is null) erros["DataNivel"] = "Informe o dia em que viu o nível.";
        else if (data > hoje) erros["DataNivel"] = "O dia não pode ser depois de hoje.";
        else if (data < hoje.AddDays(-DiasMaximosMedicao)) erros["DataNivel"] = $"Lance medições dos últimos {DiasMaximosMedicao} dias.";
        if (metodo is null) erros["Metodo"] = "Diga como mediu.";
        return erros;
    }

    /// <summary>Medição mais antiga que isso não ajuda a conta de hoje: provavelmente é um dia digitado errado.</summary>
    public const int DiasMaximosMedicao = 60;

    /// <summary>
    /// O carro-pipa que encheu a cisterna ou a caixa d'água: o dia (até hoje), os litros (como a pessoa digitou; não mais
    /// que cabe, quando se sabe quanto cabe), o valor (opcional; nulo quando quem lança não vê dinheiro) e como ela ficou
    /// depois (opcional, na escala do nível; só para dias dos últimos <see cref="DiasMaximosMedicao"/>, como a medição).
    /// Erros por campo ("Data", "Litros", "Valor", "Nivel").
    /// </summary>
    public (Dictionary<string, string> Erros, int Litros, decimal? Valor) ValidarCarroPipa(Estrutura fonte, DateOnly? data, string? litros, string? valor,
        int? nivelDepois, DateOnly hoje)
    {
        var t = Textos;
        var erros = new Dictionary<string, string>();
        if (data is null) erros["Data"] = t.PipaErroDia;
        else if (data > hoje) erros["Data"] = t.PipaErroDiaFuturo;
        var lidos = Numeros.Ler(litros);
        if (lidos is null || lidos < 100 || lidos > 1_000_000 || lidos != Math.Floor(lidos.Value)) erros["Litros"] = t.PipaErroLitros;
        else if (fonte.CapacidadeLitros is { } cabe && lidos > cabe)
            erros["Litros"] = Preencher(t.PipaErroMaisQueCabe, ("capacidade", Numeros.Inteiro(cabe)));
        decimal? custo = null;
        if (!string.IsNullOrWhiteSpace(valor))
        {
            custo = Numeros.Ler(valor);
            if (custo is not { } c || c < 0 || c > 100_000_000) erros["Valor"] = t.PipaErroValor;
        }
        if (nivelDepois is { } nivel)
        {
            if (Niveis.All(n => n.Pct != nivel)) erros["Nivel"] = t.PipaErroNivel;
            else if (data is { } dia && dia <= hoje && dia < hoje.AddDays(-DiasMaximosMedicao))
                erros["Nivel"] = Preencher(t.PipaErroNivelAntigo, ("dias", DiasMaximosMedicao.ToString(Numeros.PtBr)));
        }
        return (erros, erros.ContainsKey("Litros") ? 0 : (int)lidos!.Value, erros.ContainsKey("Valor") ? null : custo);
    }

    /// <summary>
    /// O resumo dos carros-pipa dos últimos <paramref name="dias"/> dias ("Nos últimos 30 dias vieram 32.000 litros em 2
    /// carros-pipa"), com o gasto para quem vê dinheiro. Nulo sem nenhum no período.
    /// </summary>
    public string? ResumoDosCarrosPipa(IReadOnlyList<CarroPipa> pipas, DateOnly hoje, bool veDinheiro, int dias = 30)
    {
        var t = Textos;
        var doPeriodo = pipas.Where(p => p.Data > hoje.AddDays(-dias) && p.Data <= hoje).ToList();
        if (doPeriodo.Count == 0) return null;
        var litros = Numeros.Inteiro(doPeriodo.Sum(p => p.Litros));
        var texto = doPeriodo.Count == 1
            ? Preencher(t.PipaResumoUm, ("dias", dias.ToString(Numeros.PtBr)), ("litros", litros))
            : Preencher(t.PipaResumoVarios, ("dias", dias.ToString(Numeros.PtBr)), ("litros", litros), ("vezes", doPeriodo.Count.ToString(Numeros.PtBr)));
        var gasto = doPeriodo.Sum(p => p.Valor ?? 0);
        return veDinheiro && gasto > 0 ? $"{texto} {Preencher(t.PipaResumoGasto, ("valor", Numeros.Reais(gasto)))}" : texto;
    }

    /// <summary>
    /// Como está cada estrutura: o problema fica em aberto até um reparo da mesma estrutura no mesmo dia ou depois; a
    /// próxima revisão é a da ocorrência mais recente que marcou uma, e está vencida quando passou e nada foi lançado
    /// desde então. Primeiro as que pedem atenção.
    /// </summary>
    public static IReadOnlyList<SituacaoEstrutura> Situacao(IReadOnlyList<Estrutura> estruturas, IReadOnlyList<Ocorrencia> ocorrencias, DateOnly hoje) =>
        [.. estruturas.Select(e =>
        {
            var dela = ocorrencias.Where(o => o.EstruturaId == e.Id).OrderBy(o => o.Data).ThenBy(o => o.Id).ToList();
            var abertos = dela.Where(p => p.Tipo == TipoOcorrencia.Problema
                && !dela.Any(r => r.Tipo == TipoOcorrencia.Reparo && (r.Data > p.Data || (r.Data == p.Data && r.Id > p.Id)))).ToList();
            var proxima = dela.LastOrDefault(o => o.ProximaRevisao is not null)?.ProximaRevisao;
            var vencida = proxima is { } p2 && p2 < hoje && !dela.Any(o => o.Data >= p2);
            return new SituacaoEstrutura(e, abertos, proxima, vencida, dela.LastOrDefault());
        }).OrderBy(s => s.ProblemasAbertos.Count > 0 ? 0 : s.RevisaoVencida ? 1 : 2).ThenBy(s => s.Estrutura.Nome, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Problema em aberto (mais urgente quando a estrutura leva água ao gado) e revisão vencida.</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(IReadOnlyList<SituacaoEstrutura> situacoes, DateOnly hoje)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var s in situacoes)
        {
            if (s.ProblemasAbertos.Count > 0)
            {
                var problema = s.ProblemasAbertos[^1];
                var agua = s.Estrutura.Tipo.DaAgua();
                pontos.Add(new(RecursoAtencao.Manutencao, agua ? 3 : 2, Guid.Empty, s.Estrutura.Nome, Textos.ProblemaRotulo,
                    Preencher(Textos.Problema, ("problema", problema.Descricao), ("data", Datas.PorExtenso(problema.Data, hoje))),
                    agua ? Textos.PorQueProblemaAgua : Textos.PorQueProblema, Textos.ConferirProblema, problema.Data, OrigemDado.Produtor));
            }
            else if (s.RevisaoVencida)
                pontos.Add(new(RecursoAtencao.Manutencao, 1, Guid.Empty, s.Estrutura.Nome, Textos.RevisaoRotulo,
                    Preencher(Textos.Revisao, ("data", Datas.PorExtenso(s.ProximaRevisao!.Value, hoje))), Textos.PorQueRevisao, Textos.ConferirRevisao,
                    null, OrigemDado.Produtor));
        }
        return pontos;
    }

    /// <summary>O custo da manutenção como despesas do relatório (tipo "Manutenção e conserto"), sem gravar como despesa.</summary>
    public static IEnumerable<Despesa> ComoDespesas(IEnumerable<Ocorrencia> ocorrencias, IReadOnlyList<Estrutura> estruturas) =>
        ocorrencias.Where(o => o.Custo is > 0).Select(o => new Despesa(-1_000_000_000L - o.Id, CategoriaDespesa.Manutencao,
            $"{estruturas.FirstOrDefault(e => e.Id == o.EstruturaId)?.Nome ?? "Estrutura"}: {o.Descricao}", o.Custo!.Value, o.Data, null, null));

    /// <summary>
    /// O custo dos carros-pipa como despesas do relatório (tipo "Outros"), sem gravar como despesa. O número fica abaixo
    /// dos da manutenção (−2 bilhões menos o do carro-pipa), para não se confundir com eles.
    /// </summary>
    public IEnumerable<Despesa> ComoDespesas(IEnumerable<CarroPipa> pipas, IReadOnlyList<Estrutura> estruturas) =>
        pipas.Where(p => p.Valor is > 0).Select(p => new Despesa(-2_000_000_000L - p.Id, CategoriaDespesa.Outros,
            Preencher(Textos.PipaDespesa, ("litros", Numeros.Inteiro(p.Litros)), ("nome", estruturas.FirstOrDefault(e => e.Id == p.EstruturaId)?.Nome ?? "cisterna")),
            p.Valor!.Value, p.Data, null, null));
}
