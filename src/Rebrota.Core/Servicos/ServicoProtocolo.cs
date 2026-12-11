using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Protocolos de adaptação da ração, sem banco e sem tela: em que semana o lote está desde que começou a comer e
/// quanto dar por animal hoje (pelo peso). O protocolo é do produtor; os modelos vêm do catálogo da área técnica
/// (<see cref="Dados.RepositorioModelosProtocolo"/>), com a fonte, e servem de ponto de partida.
/// </summary>
public sealed class ServicoProtocolo(Frases frases)
{
    public const int MaximoDeSemanas = 12;

    private FrasesProtocolo Textos => frases.Protocolo;

    /// <summary>
    /// A semana de hoje (a 1ª vai do dia em que começou até 6 dias depois) e quanto dar. Depois da última semana do
    /// protocolo, vale a última ("em diante"). Sem peso, só a porcentagem.
    /// </summary>
    public AdaptacaoHoje? Hoje(Protocolo protocolo, DateOnly desde, decimal? pesoKg, DateOnly hoje)
    {
        if (protocolo.Semanas.Count == 0 || hoje < desde) return null;
        var ordem = protocolo.Semanas.OrderBy(s => s.Semana).ToList();
        var semana = (hoje.DayNumber - desde.DayNumber) / 7 + 1;
        var linha = ordem.LastOrDefault(s => s.Semana <= semana) ?? ordem[0];
        var emDiante = linha == ordem[^1] && semana >= ordem[^1].Semana;
        decimal? Kg(decimal pct) => pesoKg is > 0 ? Math.Round(pesoKg.Value * pct / 100, 1, MidpointRounding.AwayFromZero) : null;
        var (kgMin, kgMax) = (Kg(linha.PctMin), Kg(linha.PctMax));
        var pct = Faixa(linha.PctMin, linha.PctMax, p => $"{p.ToString("0.0#", Numeros.PtBr)}%");
        var quanto = kgMin is { } a && kgMax is { } b
            ? Preencher(Textos.ComPeso, ("pct", pct), ("kg", Faixa(a, b, k => Numeros.Kg(k))), ("peso", Numeros.Kg(pesoKg!.Value)))
            : Preencher(Textos.SemPeso, ("pct", pct));
        var frase = emDiante
            ? Preencher(Textos.EmDiante, ("semana", ordem[^1].Semana), ("quanto", quanto))
            : Preencher(Textos.Semana, ("semana", semana), ("total", ordem[^1].Semana), ("data", Datas.PorExtenso(desde, hoje)), ("quanto", quanto));
        return new(semana, emDiante, linha.PctMin, linha.PctMax, kgMin, kgMax, frase);
    }

    /// <summary>"0,3% a 0,5%" ou "0,3%" quando mínimo e máximo são iguais.</summary>
    public static string Faixa(decimal de, decimal ate, Func<decimal, string> formatar) => de == ate ? formatar(de) : $"{formatar(de)} a {formatar(ate)}";

    /// <summary>
    /// O protocolo digitado: nome, e uma linha por semana na ordem (mínimo obrigatório; máximo opcional, vale o mínimo).
    /// Linhas vazias no fim são ignoradas. Erros por campo ("Nome", "Semanas", "Semanas[i]").
    /// </summary>
    public static (IReadOnlyList<SemanaProtocolo> Semanas, Dictionary<string, string> Erros) Validar(string? nome,
        IReadOnlyList<(string? Min, string? Max)> linhas, IEnumerable<string> nomesEmUso)
    {
        var erros = new Dictionary<string, string>();
        var limpo = nome?.Trim() ?? "";
        if (limpo.Length < 2) erros["Nome"] = "Dê um nome ao protocolo, ex.: Ração da engorda.";
        else if (limpo.Length > 60) erros["Nome"] = "Use um nome mais curto (até 60 letras).";
        else if (nomesEmUso.Any(n => string.Equals(n.Trim(), limpo, StringComparison.OrdinalIgnoreCase)))
            erros["Nome"] = "Já existe um protocolo com esse nome.";

        var ultima = -1;
        for (var i = 0; i < linhas.Count; i++)
            if (!string.IsNullOrWhiteSpace(linhas[i].Min) || !string.IsNullOrWhiteSpace(linhas[i].Max)) ultima = i;
        var semanas = new List<SemanaProtocolo>();
        for (var i = 0; i <= ultima && i < MaximoDeSemanas; i++)
        {
            var min = Numeros.Ler(linhas[i].Min);
            var max = string.IsNullOrWhiteSpace(linhas[i].Max) ? min : Numeros.Ler(linhas[i].Max);
            if (min is null or <= 0 or > 5 || max is null or > 5 || max < min)
                erros[$"Semanas[{i}]"] = "Informe a % do peso vivo desta semana (de 0,1 a 5), ex.: 0,3. O \"até\" é opcional e não pode ser menor.";
            else semanas.Add(new(i + 1, Math.Round(min.Value, 2), Math.Round(max!.Value, 2)));
        }
        if (ultima < 0) erros["Semanas"] = "Preencha pelo menos a semana 1.";
        return (semanas, erros);
    }
}
