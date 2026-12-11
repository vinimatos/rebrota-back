using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Um dia com preço numa praça.</summary>
public sealed record PrecoDoDia(DateOnly Data, decimal Preco);

/// <summary>Um mês do histórico da praça: a média dos dias com preço, o menor e o maior (nulos: mês sem cotação).</summary>
public sealed record MesDoPreco(int Ano, int Mes, decimal? Media, decimal? Menor, decimal? Maior, int Dias);

public enum RumoDoPreco { Subiu, Parecido, Caiu }

/// <summary>O preço de agora comparado ao de cerca de um mês antes, na mesma praça.</summary>
public sealed record TendenciaDoPreco(PrecoDoDia Agora, PrecoDoDia Antes, RumoDoPreco Rumo)
{
    public decimal Diferenca => Agora.Preco - Antes.Preco;
}

/// <summary>O menor e o maior preço da praça nos últimos 12 meses, com o dia de cada um.</summary>
public sealed record FaixaDoAno(PrecoDoDia Menor, PrecoDoDia Maior);

/// <summary>Quantas arrobas de boi gordo pagam um boi magro, com a cotação do magro usada e o preço do gordo.</summary>
public sealed record TrocaDoMagro(decimal Arrobas, Cotacao Magro, decimal PrecoGordo);

/// <summary>
/// "Mercado do boi", sem banco e sem tela: o preço da praça mais perto da fazenda, como ele andou (um mês atrás, os
/// últimos 12 meses) e quantas arrobas de boi gordo pagam um boi magro. Só com o que já está gravado (as cotações das
/// praças); nada de previsão. A conta de cada lote é a do lote (<see cref="ServicoResultadoDoLote"/>), não daqui.
/// </summary>
public static class ServicoMercado
{
    /// <summary>"Um mês atrás": a cotação mais nova até 30 dias antes da de agora.</summary>
    public const int DiasAntes = 30;

    /// <summary>Sem cotação entre 30 e 45 dias antes da de agora, não há comparação (a de 3 meses atrás enganaria).</summary>
    public const int FolgaDias = 15;

    /// <summary>Diferença abaixo desta porcentagem do preço de antes é "parecido": some numa negociação.</summary>
    public const decimal ParecidoPct = 1m;

    public const int MesesDoHistorico = 12;

    /// <summary>O menor e o maior do ano só com preço em pelo menos tantos meses: com menos, a faixa engana.</summary>
    public const int MinimoMesesNoAno = 3;

    /// <summary>Quantas praças ficam em "Outras praças perto".</summary>
    public const int MaximoOutrasPracas = 5;

    /// <summary>
    /// A praça é da região da fazenda: a da cidade dela, uma até <paramref name="raioKm"/> ou, sem a distância (praça sem
    /// ponto ou fazenda sem desenho), uma do mesmo estado. Preço de outra região engana mais do que ajuda.
    /// </summary>
    public static bool NaRegiao(PracaComPreco p, string ufFazenda, int raioKm = ServicoCotacao.RaioPracasKm) =>
        p.MesmaCidade || (p.Cotacao.DistanciaKm is { } km ? km <= raioKm : string.Equals(p.Cotacao.Uf, ufFazenda.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A praça do preço principal: a mais perto da região cujo preço ainda vale e, sem ela, a mais perto da região mesmo
    /// velha (a tela avisa a idade). Nula sem praça na região. As outras da região, até <see cref="MaximoOutrasPracas"/>,
    /// vão para "Outras praças perto".
    /// </summary>
    public static (PracaComPreco? Principal, IReadOnlyList<PracaComPreco> Outras) PracasDaRegiao(PrecosNasPracas? precos, string ufFazenda)
    {
        var daRegiao = (precos?.Pracas ?? []).Where(p => NaRegiao(p, ufFazenda)).ToList();
        var principal = daRegiao.FirstOrDefault(p => !p.Velha) ?? daRegiao.FirstOrDefault();
        return (principal, [.. daRegiao.Where(p => p != principal).Take(MaximoOutrasPracas)]);
    }

    /// <summary>
    /// Um preço por dia, até <paramref name="hoje"/>, do dia mais velho para o mais novo. Dia com mais de uma cotação: fica
    /// a primeira da lista (o repositório manda a da busca automática antes da lançada à mão, como na lista das praças).
    /// </summary>
    public static IReadOnlyList<PrecoDoDia> PorDia(IEnumerable<PrecoDoDia> cotacoes, DateOnly hoje) =>
        [.. cotacoes.Where(c => c.Data <= hoje && c.Preco > 0).GroupBy(c => c.Data).Select(g => g.First()).OrderBy(c => c.Data)];

    /// <summary>
    /// O preço mais novo comparado ao de cerca de um mês antes (<see cref="DiasAntes"/>, com <see cref="FolgaDias"/> de
    /// folga). Nula sem cotação ou sem a de um mês antes. Diferença abaixo de <see cref="ParecidoPct"/>: parecido.
    /// </summary>
    public static TendenciaDoPreco? Tendencia(IEnumerable<PrecoDoDia> cotacoes, DateOnly hoje)
    {
        var dias = PorDia(cotacoes, hoje);
        if (dias.Count == 0) return null;
        var agora = dias[^1];
        var alvo = agora.Data.AddDays(-DiasAntes);
        var antes = dias.LastOrDefault(d => d.Data <= alvo);
        if (antes is null || antes.Data < alvo.AddDays(-FolgaDias)) return null;
        var diferenca = agora.Preco - antes.Preco;
        var rumo = Math.Abs(diferenca) < antes.Preco * ParecidoPct / 100m ? RumoDoPreco.Parecido
            : diferenca > 0 ? RumoDoPreco.Subiu : RumoDoPreco.Caiu;
        return new(agora, antes, rumo);
    }

    /// <summary>O primeiro dia do histórico: o começo do mês, <see cref="MesesDoHistorico"/> meses contando o de hoje.</summary>
    public static DateOnly InicioDoHistorico(DateOnly hoje) => new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-(MesesDoHistorico - 1));

    /// <summary>
    /// Os últimos <see cref="MesesDoHistorico"/> meses, do mais velho até o de <paramref name="hoje"/>, todos na lista (o
    /// mês sem cotação vem sem preço, para o gráfico mostrar o buraco em vez de ligar os pontos).
    /// </summary>
    public static IReadOnlyList<MesDoPreco> Historico(IEnumerable<PrecoDoDia> cotacoes, DateOnly hoje)
    {
        var dias = PorDia(cotacoes, hoje);
        var inicio = InicioDoHistorico(hoje);
        return [.. Enumerable.Range(0, MesesDoHistorico).Select(i =>
        {
            var mes = inicio.AddMonths(i);
            var doMes = dias.Where(d => d.Data.Year == mes.Year && d.Data.Month == mes.Month).Select(d => d.Preco).ToList();
            return doMes.Count == 0
                ? new MesDoPreco(mes.Year, mes.Month, null, null, null, 0)
                : new MesDoPreco(mes.Year, mes.Month, Math.Round(doMes.Average(), 2, MidpointRounding.AwayFromZero), doMes.Min(), doMes.Max(), doMes.Count);
        })];
    }

    /// <summary>
    /// O menor e o maior preço dos mesmos meses do <see cref="Historico"/> (empate: o dia mais novo), para a frase bater
    /// com o gráfico. Nula com preço em menos de <see cref="MinimoMesesNoAno"/> meses ou sem diferença entre o menor e o maior.
    /// </summary>
    public static FaixaDoAno? Ano(IEnumerable<PrecoDoDia> cotacoes, DateOnly hoje)
    {
        var inicio = InicioDoHistorico(hoje);
        var dias = PorDia(cotacoes, hoje).Where(d => d.Data >= inicio).ToList();
        if (dias.Select(d => (d.Data.Year, d.Data.Month)).Distinct().Count() < MinimoMesesNoAno) return null;
        var menor = dias.OrderBy(d => d.Preco).ThenByDescending(d => d.Data).First();
        var maior = dias.OrderByDescending(d => d.Preco).ThenByDescending(d => d.Data).First();
        return menor.Preco == maior.Preco ? null : new(menor, maior);
    }

    /// <summary>
    /// Quantas arrobas de boi gordo pagam um boi magro, com o preço do gordo da praça mais perto (que ainda vale) e o do
    /// magro por cabeça que ainda vale (<paramref name="validadeDias"/>): o oferecido ao produtor da fazenda ou o de uma
    /// praça do mesmo estado. As referências do documento técnico ficam de fora (são de outra região). Nula sem um dos dois.
    /// </summary>
    public static TrocaDoMagro? Troca(IEnumerable<Cotacao> magros, PracaComPreco? gordo, string ufFazenda, DateOnly hoje, int validadeDias)
    {
        if (gordo is not { Velha: false, Preco: > 0 } g) return null;
        var uf = ufFazenda.Trim().ToUpperInvariant();
        var magro = magros
            .Where(c => c is { Valendo: true, Categoria: CategoriaCotacao.BoiMagro, Unidade: UnidadeCotacao.Cabeca, Preco: > 0 }
                && c.Origem != OrigemCotacao.Documento && c.Data <= hoje && hoje.DayNumber - c.Data.DayNumber <= validadeDias
                && (c.FazendaId is not null || c.Uf == uf))
            .OrderByDescending(c => c.Data)
            .ThenBy(c => c.FazendaId is null ? 1 : 0)
            .ThenBy(c => c.Origem)
            .ThenByDescending(c => c.Id)
            .FirstOrDefault();
        return magro is null ? null : new(Math.Round(magro.Preco / g.Preco, 1, MidpointRounding.AwayFromZero), magro, g.Preco);
    }

    // ---------------------------------------------------------------------------------------------------- frases

    /// <summary>"Feira de Santana, a 35 km · 5 de dezembro" ou "Na sua cidade · 5 de dezembro".</summary>
    public static string Onde(PracaComPreco p, DateOnly hoje, FrasesMercado t)
    {
        var onde = p.MesmaCidade ? Preencher(t.NaSuaCidade, ("praca", p.Cotacao.Praca))
            : p.Cotacao.DistanciaKm is { } km ? Preencher(t.PracaDistancia, ("praca", p.Cotacao.Praca), ("km", Numeros.Inteiro(km)))
            : p.Cotacao.Praca;
        return Preencher(t.OndeEQuando, ("onde", onde), ("data", Datas.PorExtenso(p.Cotacao.Data, hoje)));
    }

    /// <summary>"Preço de 20 dias atrás. Confira o de hoje com quem compra." (só quando a cotação já passou da validade).</summary>
    public static string? Velho(PracaComPreco p, FrasesMercado t) => p.Velha ? Preencher(t.Velho, ("dias", p.DiasAtras)) : null;

    /// <summary>"R$ 12 acima de um mês atrás", "R$ 8 abaixo de um mês atrás" ou "Parecido com um mês atrás".</summary>
    public static string Rumo(TendenciaDoPreco tendencia, FrasesMercado t) => tendencia.Rumo switch
    {
        RumoDoPreco.Subiu => Preencher(t.Subiu, ("valor", Numeros.ReaisRedondo(tendencia.Diferenca))),
        RumoDoPreco.Caiu => Preencher(t.Caiu, ("valor", Numeros.ReaisRedondo(-tendencia.Diferenca))),
        _ => t.Parecido,
    };

    /// <summary>"Nos últimos 12 meses, foi de R$ 290 (4 de março) a R$ 335 (2 de outubro)."</summary>
    public static string Ano(FaixaDoAno faixa, DateOnly hoje, FrasesMercado t) => Preencher(t.Ano,
        ("menor", Numeros.ReaisRedondo(faixa.Menor.Preco)), ("diaMenor", Datas.PorExtenso(faixa.Menor.Data, hoje)),
        ("maior", Numeros.ReaisRedondo(faixa.Maior.Preco)), ("diaMaior", Datas.PorExtenso(faixa.Maior.Data, hoje)));

    /// <summary>"Hoje, 16,5 arrobas de boi gordo pagam um boi magro de 375 kg." e de onde veio o preço do magro.</summary>
    public static (string Linha, string Fonte) Troca(TrocaDoMagro troca, DateOnly hoje, FrasesMercado t)
    {
        var peso = troca.Magro.PesoReferenciaKg is { } kg ? Preencher(t.TrocaPeso, ("kg", Numeros.Kg(kg))) : "";
        var onde = troca.Magro.FazendaId is not null ? t.TrocaOferta : troca.Magro.Praca;
        return (Preencher(t.Troca, ("arrobas", Numeros.UmaCasa(troca.Arrobas)), ("peso", peso)),
            Preencher(t.TrocaFonte, ("preco", Numeros.ReaisRedondo(troca.Magro.Preco)), ("onde", onde), ("data", Datas.PorExtenso(troca.Magro.Data, hoje))));
    }

    /// <summary>"dezembro" ou "dezembro de 2025", com a primeira letra maiúscula quando abre a linha da tabela.</summary>
    public static string Mes(MesDoPreco m, DateOnly hoje) => Datas.Maiuscula(Datas.MesPorExtenso(m.Ano, m.Mes, hoje.Year));
}
