using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Uma nota que o produtor pode escolher, com o que ela quer dizer.</summary>
public sealed record OpcaoEscore(decimal Nota, string Texto, string Descricao);

/// <summary>
/// Escore corporal por lote, sem banco e sem tela: nota de 1 a 5, de meia em meia, olhando costelas, coluna e garupa.
/// <list type="bullet">
/// <item>Vaca e novilha com a última nota abaixo de <see cref="Alvo"/> (Embrapa Rondônia: 3 a 4 na estação de monta)
/// e nota recente (até <see cref="DiasRecente"/> dias) vão para a atenção.</item>
/// <item>Qualquer lote cuja nota caiu <see cref="Queda"/> ou mais entre as duas últimas (com até <see cref="DiasEntreNotas"/>
/// dias entre elas, a mais nova recente) também.</item>
/// <item>Sem nota há mais de <see cref="DiasLembrete"/> dias, o cartão lembra de olhar o lote de novo.</item>
/// </list>
/// </summary>
public sealed class ServicoEscore(Frases frases)
{
    public const decimal Alvo = 3m;
    public const decimal Queda = 0.5m;
    public const int DiasRecente = 60;
    public const int DiasEntreNotas = 90;
    public const int DiasLembrete = 30;

    private FrasesEscore Textos => frases.Escore;

    /// <summary>"2,5", "3".</summary>
    public static string Formatar(decimal nota) => nota.ToString("0.#", Numeros.PtBr);

    /// <summary>As notas de 1 a 5, de meia em meia, cada uma com o que quer dizer.</summary>
    public IReadOnlyList<OpcaoEscore> Opcoes() => [.. Enumerable.Range(2, 9).Select(n => n / 2m).Select(n => new OpcaoEscore(n, Formatar(n),
        n == Math.Floor(n) ? Textos.Descricoes.GetValueOrDefault(Formatar(n), "")
            : Preencher(Textos.Meia, ("de", Formatar(Math.Floor(n))), ("ate", Formatar(Math.Ceiling(n))))))];

    public static bool NotaValida(decimal nota) => nota is >= 1 and <= 5 && nota * 2 == Math.Floor(nota * 2);

    /// <summary>Erros por campo ("Nota", "Data", "Animais", "Observacao").</summary>
    public static Dictionary<string, string> Validar(decimal? nota, DateOnly? data, decimal? animais, bool animaisInvalido, string? observacao,
        int animaisNoLote, DateOnly hoje)
    {
        var erros = new Dictionary<string, string>();
        if (nota is not { } n || !NotaValida(n)) erros["Nota"] = "Escolha a nota do lote.";
        if (data is null) erros["Data"] = "Informe o dia em que olhou o lote.";
        else if (data > hoje) erros["Data"] = "A nota não pode ser de depois de hoje.";
        if (animaisInvalido || animais is { } a && (a != Math.Floor(a) || a < 1))
            erros["Animais"] = "Informe quantos animais olhou, só com números, ou deixe em branco.";
        else if (animais > animaisNoLote) erros["Animais"] = $"O lote tem {Numeros.Inteiro(animaisNoLote)} animais: informe no máximo esse número.";
        if (observacao?.Trim().Length > 300) erros["Observacao"] = "Use até 300 letras.";
        return erros;
    }

    /// <summary>As frases do cartão na ficha do lote: a última nota, a comparação com a anterior e o lembrete.</summary>
    public IReadOnlyList<string> Frases(IReadOnlyList<EscoreCorporal> notas, CategoriaLote categoria, DateOnly hoje)
    {
        if (notas.Count == 0) return [Textos.Nenhuma];
        var ultima = notas[0];
        var lista = new List<string> { Preencher(Textos.Ultima, ("nota", Formatar(ultima.Nota)), ("data", Datas.PorExtenso(ultima.Data, hoje))) };
        if (notas.Count > 1)
        {
            var antes = notas[1];
            var modelo = ultima.Nota > antes.Nota ? Textos.Subiu : ultima.Nota < antes.Nota ? Textos.Caiu : Textos.Igual;
            lista.Add(Preencher(modelo, ("antes", Formatar(antes.Nota)), ("nota", Formatar(ultima.Nota)), ("de", Datas.PorExtenso(antes.Data, hoje))));
        }
        if (TemAlvo(categoria)) lista.Add(Textos.Alvo);
        var dias = hoje.DayNumber - ultima.Data.DayNumber;
        if (dias > DiasLembrete) lista.Add(Preencher(Textos.Lembrete, ("dias", Numeros.Inteiro(dias))));
        return lista;
    }

    /// <summary>Vaca e novilha: as categorias para as quais a Embrapa dá o alvo de nota.</summary>
    public static bool TemAlvo(CategoriaLote categoria) => categoria is CategoriaLote.Vaca or CategoriaLote.Novilha;

    /// <summary>"O que merece sua atenção?": um ponto por lote (nota baixa de vaca e novilha, ou nota caindo).</summary>
    public IReadOnlyList<PontoDeAtencao> Pontos(IEnumerable<LoteComEscore> lotes, DateOnly hoje)
    {
        var pontos = new List<PontoDeAtencao>();
        foreach (var lote in lotes)
        {
            if (lote.Notas.Count == 0) continue;
            var ultima = lote.Notas[0];
            if (hoje.DayNumber - ultima.Data.DayNumber > DiasRecente) continue;
            if (TemAlvo(lote.Categoria) && ultima.Nota < Alvo)
                pontos.Add(new(RecursoAtencao.Rebanho, 2, lote.LoteId, lote.Nome, Textos.AbaixoRotulo,
                    Preencher(Textos.Abaixo, ("lote", lote.Nome), ("nota", Formatar(ultima.Nota)), ("data", Datas.PorExtenso(ultima.Data, hoje))),
                    Textos.AbaixoPorQue, Textos.AbaixoConferir, ultima.Data, OrigemDado.Produtor));
            else if (lote.Notas.Count > 1 && lote.Notas[1] is var antes && antes.Nota - ultima.Nota >= Queda
                     && ultima.Data.DayNumber - antes.Data.DayNumber <= DiasEntreNotas)
                pontos.Add(new(RecursoAtencao.Rebanho, 2, lote.LoteId, lote.Nome, Textos.QuedaRotulo,
                    Preencher(Textos.Queda, ("lote", lote.Nome), ("antes", Formatar(antes.Nota)), ("nota", Formatar(ultima.Nota)),
                        ("de", Datas.PorExtenso(antes.Data, hoje)), ("data", Datas.PorExtenso(ultima.Data, hoje))),
                    Textos.QuedaPorQue, Textos.QuedaConferir, ultima.Data, OrigemDado.Produtor));
        }
        return pontos;
    }
}
