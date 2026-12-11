using System.Globalization;
using System.Text;
using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Para que os animais vão (a guia pergunta; carência só importa no abate).</summary>
public enum FinalidadeGuia { Abate, Engorda, Reproducao, Outra }

/// <summary>Uma linha da folha: o que a guia pede e o que o app já sabe (ou o que levar).</summary>
public sealed record DadoDaGuia(string Rotulo, string Valor, bool Levar = false);

/// <summary>A folha para pedir a guia de trânsito: os dados, as vacinas lançadas, os avisos que podem travar e os passos.</summary>
public sealed record FolhaDaGuia(IReadOnlyList<DadoDaGuia> Dados, IReadOnlyList<string> Vacinas, IReadOnlyList<string> Avisos, IReadOnlyList<string> Passos);

/// <summary>
/// A folha para pedir a guia de trânsito do gado a partir dos lançamentos, sem banco e sem tela. A guia é emitida só pela
/// Agência de Defesa Agropecuária da Bahia (no sistema dela, com a senha do produtor e crédito pago antes, ou no
/// escritório), com a fazenda cadastrada e a situação sanitária em dia: o app não emite nem envia nada. Junta o que a
/// guia pede e o app já tem (a fazenda, o lote, quantos animais, o sexo pela categoria, as vacinas do último ano) e avisa
/// o que pode travar: animal em carência de remédio indo para o abate e fêmea de gado sem vacina de brucelose lançada.
/// </summary>
public sealed class ServicoGuiaDeTransito(Frases frases)
{
    /// <summary>As vacinas que entram na folha: as lançadas nestes últimos dias.</summary>
    public const int DiasDasVacinas = 365;

    private FrasesGuiaDeTransito T => frases.GuiaDeTransito;

    /// <summary>Fêmea, macho ou nulo quando a categoria mistura os dois (a pessoa informa na guia).</summary>
    public static bool? Femea(CategoriaLote c) => c switch
    {
        CategoriaLote.Vaca or CategoriaLote.Novilha or CategoriaLote.Cabra or CategoriaLote.Ovelha => true,
        CategoriaLote.Boi or CategoriaLote.Touro or CategoriaLote.Garrote or CategoriaLote.Bode or CategoriaLote.Carneiro => false,
        _ => null,
    };

    /// <summary>Texto sem acento e em minúsculas, para achar a vacina pelo nome que o produtor escreveu.</summary>
    private static string Simples(string texto) =>
        new([.. texto.Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            .Select(char.ToLowerInvariant)]);

    public FolhaDaGuia Montar(Fazenda fazenda, Lote lote, int animais, FinalidadeGuia finalidade, IReadOnlyList<EventoSaude> eventos, DateOnly hoje)
    {
        var n = Math.Clamp(animais, 1, lote.Quantidade);
        var doLote = eventos.Where(e => e.LoteId == lote.Id && e.Data <= hoje).ToList();
        var femea = Femea(lote.Categoria);

        var dados = new List<DadoDaGuia>
        {
            new(T.Origem, Preencher(T.OrigemValor, ("fazenda", fazenda.Nome), ("municipio", fazenda.Municipio), ("uf", fazenda.Uf))),
            new(T.Cadastro, T.CadastroValor, Levar: true),
            new(T.Animais, Preencher(T.AnimaisValor, ("n", Numeros.Inteiro(n)), ("categoria", lote.Categoria.Nome().ToLowerInvariant()), ("lote", lote.Nome))),
            new(T.Sexo, femea switch { true => T.Femeas, false => T.Machos, _ => T.SexoInformar }, Levar: femea is null),
            new(T.Idade, T.IdadeValor, Levar: true),
            new(T.Finalidade, finalidade switch
            {
                FinalidadeGuia.Abate => T.FinalidadeAbate,
                FinalidadeGuia.Engorda => T.FinalidadeEngorda,
                FinalidadeGuia.Reproducao => T.FinalidadeReproducao,
                _ => T.FinalidadeOutra,
            }),
            new(T.Destino, T.DestinoValor, Levar: true),
            new(T.Transporte, T.TransporteValor, Levar: true),
        };

        var vacinas = doLote.Where(e => e.Tipo == TipoSaude.Vacina && hoje.DayNumber - e.Data.DayNumber <= DiasDasVacinas)
            .OrderByDescending(e => e.Data)
            .Select(e => Preencher(T.Vacina, ("produto", string.IsNullOrWhiteSpace(e.Produto) ? T.VacinaSemNome : e.Produto.Trim()),
                ("data", Datas.PorExtenso(e.Data, hoje))))
            .ToList();

        var avisos = new List<string>();
        if (finalidade == FinalidadeGuia.Abate)
            foreach (var e in doLote.Where(e => e.LiberaEm is { } libera && libera > hoje).OrderByDescending(e => e.LiberaEm))
                avisos.Add(Preencher(T.Carencia, ("produto", e.Produto?.Trim() ?? e.Tipo.Nome().ToLowerInvariant()),
                    ("data", Datas.PorExtenso(e.LiberaEm!.Value, hoje))));
        // Fêmea de gado (ou lote que pode ter fêmea) sem vacina de brucelose lançada em tempo nenhum
        if (lote.Categoria.Especie() == Especie.Bovino && femea != false
            && !doLote.Any(e => e.Tipo == TipoSaude.Vacina && e.Produto is { } p && Simples(p).Contains("brucel", StringComparison.Ordinal)))
            avisos.Add(T.SemBrucelose);
        if (vacinas.Count == 0) avisos.Add(T.SemVacina);

        return new(dados, vacinas, avisos, T.Passos);
    }
}
