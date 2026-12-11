using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Ponto da linha "Este ano": dia do ano e valor; valor nulo corta a linha.</summary>
public sealed record PontoLinha(int Dia, double? Valor);

/// <summary>Ponto da faixa "Ano normal": dia do ano, p25 e p75.</summary>
public sealed record PontoFaixa(int Dia, double P25, double P75);

public sealed record GraficoEsteAno(int Ano, IReadOnlyList<PontoLinha> EsteAno, IReadOnlyList<PontoFaixa> AnoNormal);

/// <summary>Onde um valor cai em relação ao normal do mês (faixa de p25 a p75). Decide a cor na tela.</summary>
public enum LadoDoNormal { Seco, Normal, Verde }

public sealed record BarraAno(int Ano, double Valor, bool Atual, LadoDoNormal Lado);

/// <param name="P25">Começo do normal do mês: desenhado como faixa atrás das barras, sem número.</param>
/// <param name="P75">Fim do normal do mês.</param>
public sealed record GraficoMesPorAno(int Mes, string NomeMes, IReadOnlyList<BarraAno> Barras, double P25, double P75)
{
    /// <summary>Anos sem nenhuma foto boa no mês: entram no eixo sem barra, marcados.</summary>
    public IReadOnlyList<int> AnosSemFoto { get; init; } = [];
}

/// <summary>
/// Dados dos gráficos do produtor. Os números vão para o navegador só para desenhar: o eixo vertical
/// não mostra valor, só "Mais verde" e "Mais seco".
/// </summary>
public static class GraficosDoPasto
{
    public const int JanelaMediaMovel = 30;
    public const int LacunaSemFoto = 45;

    /// <summary>
    /// "Este ano × ano normal": a linha usa a média móvel de 30 dias e não liga pontos separados por mais
    /// de 45 dias sem foto, para não inventar subida ou descida no período nublado.
    /// </summary>
    public static GraficoEsteAno EsteAnoContraNormal(IEnumerable<LeituraPonto> leituras, IEnumerable<FaixaMes> faixas, DateOnly hoje)
    {
        var validas = LeituraDoPastoService.Validas(leituras, hoje);
        var doAno = validas.Where(l => l.Data.Year == hoje.Year).ToList();

        List<PontoLinha> linha = [];
        DateOnly? anterior = null;
        foreach (var leitura in doAno)
        {
            if (anterior is { } a && leitura.Data.DayNumber - a.DayNumber > LacunaSemFoto)
                linha.Add(new PontoLinha(leitura.Data.DayOfYear - 1, null));
            var janela = validas.Where(l => l.Data > leitura.Data.AddDays(-JanelaMediaMovel) && l.Data <= leitura.Data).Select(l => l.Ndvi);
            linha.Add(new PontoLinha(leitura.Data.DayOfYear, Math.Round(janela.Average(), 4)));
            anterior = leitura.Data;
        }

        var verde = LeituraDoPastoService.PorMes(faixas, Indice.Ndvi);
        List<PontoFaixa> normal = [];
        if (verde.Count == 12)
        {
            // Começa e termina no ano com os valores de janeiro e dezembro, para a faixa cobrir o ano inteiro
            normal.Add(new PontoFaixa(1, verde[1].P25, verde[1].P75));
            for (var mes = 1; mes <= 12; mes++)
                normal.Add(new PontoFaixa(new DateOnly(hoje.Year, mes, 15).DayOfYear, verde[mes].P25, verde[mes].P75));
            normal.Add(new PontoFaixa(new DateOnly(hoje.Year, 12, 31).DayOfYear, verde[12].P25, verde[12].P75));
        }
        else
        {
            normal.AddRange(verde.Values.OrderBy(f => f.Mes).Select(f => new PontoFaixa(new DateOnly(hoje.Year, f.Mes, 15).DayOfYear, f.P25, f.P75)));
        }
        return new GraficoEsteAno(hoje.Year, linha, normal);
    }

    /// <summary>
    /// "{Mês} em cada ano": uma barra por ano no mês da foto mais recente, com o ano atual destacado.
    /// Responde "este ano está pior que 2023?".
    /// </summary>
    public static GraficoMesPorAno? MesEmCadaAno(IEnumerable<LeituraPonto> leituras, IEnumerable<FaixaMes> faixas, DateOnly hoje)
    {
        var validas = LeituraDoPastoService.Validas(leituras, hoje);
        var mes = validas.Count > 0 && hoje.DayNumber - validas[^1].Data.DayNumber <= LeituraDoPastoService.DiasFotoValida
            ? validas[^1].Data.Month
            : hoje.Month;
        var faixa = faixas.FirstOrDefault(f => f.Indice == Indice.Ndvi && f.Mes == mes);
        if (faixa is null || faixa.AnosUsados == 0) return null;

        List<BarraAno> barras = [.. faixa.ValoresAnuais.Where(v => v.Key < hoje.Year).OrderBy(v => v.Key)
            .Select(v => new BarraAno(v.Key, v.Value, false, Lado(v.Value, faixa)))];
        var desteAno = validas.Where(l => l.Data.Year == hoje.Year && l.Data.Month == mes).Select(l => l.Ndvi).ToList();
        if (desteAno.Count > 0)
        {
            var valor = LeituraDoPastoService.Mediana(desteAno);
            barras.Add(new BarraAno(hoje.Year, valor, true, Lado(valor, faixa)));
        }
        return new GraficoMesPorAno(mes, Datas.Maiuscula(Datas.NomeDoMes(mes)), barras, faixa.P25, faixa.P75)
        {
            AnosSemFoto = LeituraDoPastoService.AnosSemFoto(faixa, hoje.Year),
        };
    }

    /// <summary>Abaixo do p25 é seco, acima do p75 é verde; na faixa (bordas incluídas), normal.</summary>
    public static LadoDoNormal Lado(double valor, FaixaMes faixa) =>
        valor < faixa.P25 ? LadoDoNormal.Seco : valor > faixa.P75 ? LadoDoNormal.Verde : LadoDoNormal.Normal;
}
