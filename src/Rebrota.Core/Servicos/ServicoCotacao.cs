using System.Globalization;
using System.Text;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Regras das cotações: a chave da praça, a conferência do lançamento à mão, o preço que vale numa conta e o período
/// pedido à busca automática.
/// </summary>
public static partial class ServicoCotacao
{
    public const int TamanhoMaximoFonte = 200;
    public const int TamanhoMaximoPraca = 80;

    /// <summary>
    /// Até essa distância (km, do centro da cidade da praça até a fazenda) a praça aparece à vista na venda; as outras
    /// ficam em "Ver mais praças".
    /// </summary>
    public const int RaioPracasKm = 200;

    /// <summary>
    /// Praça acompanhada (<c>praca_monitorada</c>) sem cotação do boi gordo há mais dias que isso pede lançamento na área
    /// técnica. Três: o Agrolink não atualiza no fim de semana (na segunda, a de sexta ainda vale).
    /// </summary>
    public const int DiasSemAtualizarPraca = 3;

    /// <summary>
    /// O último dia que o "Lançar o dia" e o arquivo de cotações aceitam: amanhã. A coleta da noite já traz a cotação com o
    /// dia seguinte. O preço fica guardado e só vale quando o dia chega: as contas e as telas do produtor olham até hoje.
    /// </summary>
    public static DateOnly UltimoDiaDoLancamento(DateOnly hoje) => hoje.AddDays(1);

    /// <summary>A praça sem acento, em minúsculas e com um espaço só: "Jequié" e "JEQUIE" dão "jequie".</summary>
    public static string ChavePraca(string praca)
    {
        var sb = new StringBuilder(praca.Length);
        foreach (var c in praca.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            var minuscula = char.ToLowerInvariant(c);
            sb.Append(minuscula is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? minuscula : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Confere a cotação lançada à mão. Preço por cabeça pede o peso do animal. Na fazenda (preço que ofereceram ao
    /// produtor) a fonte é opcional ("Oferta ao produtor"). Devolve os erros por campo.
    /// </summary>
    /// <param name="ate">O último dia aceito (nulo: hoje). Ver <see cref="UltimoDiaDoLancamento"/>.</param>
    public static Dictionary<string, string> ValidarManual(CategoriaCotacao? categoria, UnidadeCotacao? unidade, decimal? pesoReferenciaKg,
        string? praca, string? uf, DateOnly? data, decimal? preco, string? fonte, string? url, DateOnly hoje, bool naFazenda, DateOnly? ate = null)
    {
        var erros = new Dictionary<string, string>();
        if (categoria is null) erros["Categoria"] = "Escolha a categoria.";
        if (unidade is null) erros["Unidade"] = "Escolha se o preço é por arroba ou por cabeça.";
        if (unidade == UnidadeCotacao.Cabeca && pesoReferenciaKg is null)
            erros["PesoReferenciaKg"] = "Informe o peso do animal a que o preço se refere, ex.: 375.";
        else if (pesoReferenciaKg is { } peso && (peso < 50 || peso > 1500))
            erros["PesoReferenciaKg"] = "O peso fica entre 50 e 1.500 kg.";

        var chave = praca is null ? "" : ChavePraca(praca);
        if (chave.Length < 2) erros["Praca"] = "Informe a praça (a cidade da cotação), ex.: Feira de Santana.";
        else if (praca!.Trim().Length > TamanhoMaximoPraca) erros["Praca"] = $"Use até {TamanhoMaximoPraca} letras.";
        if (uf is null || uf.Trim().Length != 2 || !uf.Trim().All(char.IsAsciiLetter)) erros["Uf"] = "Informe o estado com duas letras, ex.: BA.";

        if (data is null) erros["Data"] = "Informe o dia da cotação.";
        else if (data > (ate ?? hoje)) erros["Data"] = "A cotação não pode ser de um dia que ainda não chegou.";
        else if (data < hoje.AddYears(-5)) erros["Data"] = "Confira o dia: a cotação tem mais de cinco anos.";

        if (preco is null or <= 0) erros["Preco"] = unidade == UnidadeCotacao.Cabeca ? "Informe o preço por cabeça, ex.: 5.635." : "Informe o preço da arroba, ex.: 410.";
        else if (preco > 100_000) erros["Preco"] = "Confira o preço.";
        else if (unidade == UnidadeCotacao.Arroba && (preco < 50 || preco > 2_000)) erros["Preco"] = "Confira o preço: por arroba ele fica entre R$ 50 e R$ 2.000.";

        if (!naFazenda && string.IsNullOrWhiteSpace(fonte)) erros["Fonte"] = "Informe de onde veio o preço, ex.: Cooperfeira.";
        else if (fonte is { } f && f.Trim().Length > TamanhoMaximoFonte) erros["Fonte"] = $"Use até {TamanhoMaximoFonte} letras.";
        if (!string.IsNullOrWhiteSpace(url) && (url.Trim().Length > 500
            || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var endereco) || endereco.Scheme is not ("http" or "https")))
            erros["Url"] = "Informe o endereço completo, começando com https://.";
        return erros;
    }

    /// <summary>
    /// O preço que vale numa conta, entre as cotações da categoria e unidade pedidas (as excluídas ficam de fora). Vale a
    /// do dia mais novo; no mesmo dia, o preço que ofereceram ao produtor da fazenda vem antes, depois a busca
    /// automática, o lançamento à mão e o documento. Com a praça, só as dela; sem cotação: nulo. Passou de
    /// <paramref name="validadeDias"/>: velha (a tela pede para conferir o preço de hoje).
    /// </summary>
    public static PrecoDeReferencia? Referencia(IEnumerable<Cotacao> cotacoes, CategoriaCotacao categoria, UnidadeCotacao unidade,
        DateOnly hoje, int validadeDias, string? praca = null)
    {
        var chave = praca is null ? null : ChavePraca(praca);
        var escolhida = cotacoes
            .Where(c => c.Valendo && c.Categoria == categoria && c.Unidade == unidade && c.Data <= hoje
                && (chave is null || c.PracaChave == chave || c.FazendaId is not null))
            .OrderByDescending(c => c.Data)
            .ThenBy(c => c.FazendaId is null ? 1 : 0)
            .ThenBy(c => c.Origem)
            .ThenByDescending(c => c.CriadoEm)
            .ThenByDescending(c => c.Id)
            .FirstOrDefault();
        if (escolhida is null) return null;
        var dias = hoje.DayNumber - escolhida.Data.DayNumber;
        return new PrecoDeReferencia(escolhida, dias, dias > validadeDias);
    }

    /// <summary>
    /// As praças para o produtor, da mais perto para a mais longe: a da cidade da fazenda primeiro, depois as até
    /// <paramref name="raioKm"/> (da menor distância para a maior), depois as do mesmo estado (as com distância antes,
    /// depois as sem: praça ainda sem ponto, fazenda sem desenho ou a média do estado) e por último as dos outros estados,
    /// do mesmo jeito, pelo nome. Assim, para a fazenda de um estado com a média (<see cref="LeitorAgroDoc"/>) e sem praça
    /// no raio, a média do estado vem antes de uma praça de outro estado a 800 km. A sugerida é a primeira da lista, só se
    /// o preço dela ainda vale: preço de outra região engana mais do que ajuda, e a velha fica na lista com o aviso. À
    /// vista ficam a da cidade da fazenda e as do raio; nenhuma no raio: só a primeira.
    /// </summary>
    public static PrecosNasPracas PracasPerto(CategoriaCotacao categoria, IEnumerable<PrecoNaPraca> precos, string municipioFazenda, string ufFazenda,
        DateOnly hoje, int validadeDias, int raioKm = RaioPracasKm)
    {
        var cidade = ChavePraca(municipioFazenda);
        var uf = ufFazenda.Trim().ToUpperInvariant();
        var lista = precos
            .Where(p => p.Data <= hoje)
            .GroupBy(p => (p.Uf, p.PracaChave))
            .Select(g => g.OrderByDescending(p => p.Data).First())
            .Select(p =>
            {
                var dias = hoje.DayNumber - p.Data.DayNumber;
                return new PracaComPreco(p, dias, dias > validadeDias, p.Uf == uf && p.PracaChave == cidade);
            })
            .OrderBy(p => p.MesmaCidade ? 0 : p.Cotacao.DistanciaKm <= raioKm ? 1 : p.Cotacao.Uf == uf ? 2 : 3)
            .ThenBy(p => p.Cotacao.DistanciaKm is null ? 1 : 0)
            .ThenBy(p => p.Cotacao.DistanciaKm)
            .ThenBy(p => p.Cotacao.PracaChave, StringComparer.Ordinal)
            .ToList();
        var primeira = lista.FirstOrDefault();
        // A lista já vem da mais perto para a mais longe: as do raio são o começo dela
        var noRaio = lista.TakeWhile(p => p.MesmaCidade || p.Cotacao.DistanciaKm <= raioKm).Count();
        return new PrecosNasPracas(categoria, lista, primeira is { Velha: false } ? primeira : null)
        {
            AVista = noRaio > 0 ? noRaio : Math.Min(1, lista.Count),
            Uf = uf,
        };
    }

    /// <summary>
    /// A atribuição que a licença da AgroDoc AI pede, para o pé de um trecho da lista de praças: nula sem média de estado
    /// no trecho; "Preços dos outros estados: AgroDoc AI" quando há a de outro estado; "Média do estado: AgroDoc AI"
    /// quando é só a do estado da fazenda.
    /// </summary>
    public static string? Atribuicao(IEnumerable<PracaComPreco> pracas, string ufFazenda, FrasesPracas t)
    {
        var uf = ufFazenda.Trim().ToUpperInvariant();
        var medias = pracas.Where(p => p.Cotacao.MediaDoEstado).ToList();
        if (medias.Count == 0) return null;
        return medias.Any(p => p.Cotacao.Uf != uf) ? t.AtribuicaoOutrosEstados : t.AtribuicaoDoEstado;
    }

    /// <summary>
    /// A cotação que serve para vender o lote: boi, touro, garrote e lote misto pelo boi gordo; vaca e novilha pelas delas
    /// (sem cotação delas, a tela usa a do boi gordo e diz isso). Bezerro, cabras e ovelhas não se vendem pela arroba do
    /// boi: nulo, sem lista.
    /// </summary>
    public static CategoriaCotacao? CategoriaParaVenda(CategoriaLote categoria) => categoria switch
    {
        CategoriaLote.Vaca => CategoriaCotacao.VacaGorda,
        CategoriaLote.Novilha => CategoriaCotacao.NovilhaGorda,
        CategoriaLote.Boi or CategoriaLote.Touro or CategoriaLote.Garrote or CategoriaLote.Misto or CategoriaLote.Outro => CategoriaCotacao.BoiGordo,
        _ => null,
    };

    /// <summary>
    /// Lê o ponto de uma praça como vem do mapa: "latitude, longitude", com ponto ou vírgula nos decimais
    /// ("-12.2664, -38.9663" ou "-12,2664; -38,9663"). Fora do Brasil, invertido ou ilegível: erro com o motivo.
    /// </summary>
    public static (double Latitude, double Longitude)? LerPonto(string? texto, out string? erro)
    {
        erro = null;
        var m = PontoTexto().Match(texto ?? "");
        if (!m.Success)
        {
            erro = "Cole a latitude e a longitude, ex.: -12.2664, -38.9663.";
            return null;
        }
        static double Ler(string t) => double.Parse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
        var (lat, lon) = (Ler(m.Groups[1].Value), Ler(m.Groups[2].Value));
        if (lat is >= -74 and <= -28 && lon is >= -34 and <= 6)
            erro = "Parece invertido: a latitude vem primeiro (no Brasil, entre -34 e 6).";
        else if (lat is < -34 or > 6 || lon is < -74 or > -28)
            erro = "Esse ponto fica fora do Brasil. Confira a latitude e a longitude.";
        return erro is null ? (lat, lon) : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(-?\d{1,3}(?:[.,]\d+)?)\s*[,;]?\s*(-?\d{1,3}(?:[.,]\d+)?)\s*$")]
    private static partial System.Text.RegularExpressions.Regex PontoTexto();

    /// <summary>
    /// O início do período pedido à busca automática: uma semana antes da última cotação já gravada (a fonte às vezes
    /// lança um dia atrasado; o índice único não deixa gravar duas vezes) ou, na primeira busca, o início configurado.
    /// Nunca depois de hoje.
    /// </summary>
    public static DateOnly DesdeDaBusca(DateOnly? ultimaAutomatica, DateOnly hoje, DateOnly desdeInicial)
    {
        var desde = ultimaAutomatica is { } ultima ? ultima.AddDays(-7) : desdeInicial;
        if (desde < desdeInicial) desde = desdeInicial;
        return desde > hoje ? hoje : desde;
    }
}
