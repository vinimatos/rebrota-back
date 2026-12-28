using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>Os capins que o app sabe comparar com a terra. Piatã e paiaguás têm as mesmas exigências nas fontes.</summary>
public enum CapimParaPlantar { Buffel, Corrente, Andropogon, Massai, PiataPaiaguas, Marandu, Humidicola }

/// <summary>Como o capim fica com a terra do pasto. A ordem é a da tela; o pior motivo decide.</summary>
public enum ComoCombina { Combina, ComCuidado, NaoCombina }

/// <summary>Um capim, como ele combina com a terra e por quê (uma ou mais frases).</summary>
public sealed record CapimNaTerra(CapimParaPlantar Capim, string Nome, ComoCombina Como, string Motivo);

/// <summary>"Que capim combina com esta terra": a linha de resumo, os capins (do que combina ao que não) e o que saber antes de usar.</summary>
public sealed record CapinsDaTerra(string Resumo, IReadOnlyList<CapimNaTerra> Capins, IReadOnlyList<string> Avisos);

/// <summary>
/// Que capim combina com a terra que o produtor contou, com a chuva da fazenda e o exame de solo, se tiver
/// (docs/estudo-capim-por-solo.md, com a fonte de cada número). É orientação para escolher capim novo: não manda trocar
/// o que está formado, não promete produção e nunca aparece em mata nativa nem em reserva legal, para não puxar desmate.
/// O que nenhuma fonte diz fica "com cuidado", com o motivo escrito; falta de dado nunca vira "combina" calado.
/// </summary>
public sealed class ServicoCapimPorTerra(Frases frases)
{
    /// <summary>Chuva mínima por ano do massai, piatã, paiaguás e marandu (cartilha Forrageiras para o Semiárido, SENAR/CNA).</summary>
    public const double ChuvaDosExigentes = 500;
    /// <summary>Abaixo disto as fontes do corrente não concordam (Embrapa, Capim-urocloa: 500 a 1.200 mm; SENAR: menos de 500 mm).</summary>
    public const double ChuvaDoCorrente = 500;
    /// <summary>Chuva que a ficha do BRS Sarandi pede (Embrapa Cerrados, 2022); a cartilha do SENAR aceita menos de 500 mm.</summary>
    public const double ChuvaDoAndropogon = 800;
    /// <summary>
    /// O Pasto Certo (Embrapa, Comunicado Técnico 171) não recomenda braquiária nem Panicum abaixo disto, e a cartilha do SENAR
    /// aceita a partir de 500 mm: entre os dois números, a tela conta que as fontes não concordam.
    /// </summary>
    public const double ChuvaDosExigentesNoPastoCerto = 800;
    /// <summary>A faixa do buffel (Embrapa Semiárido, Documentos 313).</summary>
    public const double ChuvaMinimaDoBuffel = 350, ChuvaMaximaDoBuffel = 1000;
    /// <summary>A chuva da fazenda é estimativa do satélite: até 10% do limite, para mais ou para menos, é "perto", não certeza. Escolha nossa.</summary>
    public const double MargemDaChuva = 0.10;
    /// <summary>pH em água abaixo disto é baixo para as plantas (Alvarez et al., 1999, na publicação da Embrapa sobre a palma).</summary>
    public const decimal PhBaixo = 5.5m;

    private FrasesCapimPorTerra Textos => frases.CapimPorTerra;

    /// <summary>Só onde se planta capim: pasto ou piquete fora da reserva legal.</summary>
    public static bool ServePara(TipoArea tipo, bool reservaLegal) => tipo is TipoArea.Pasto or TipoArea.Piquete && !reservaLegal;

    /// <param name="exames">Os exames que valem para o pasto. Vale o mais novo que traga o alumínio ou o pH em água.</param>
    /// <returns>Nulo quando o produtor ainda não contou nada da terra (só "não sei").</returns>
    public CapinsDaTerra? Avaliar(RespostasDoSolo r, ChuvaMediaDoAno? chuva, IReadOnlyList<ExameSolo> exames)
    {
        if (r is { Terra: null, Pedra: null, Rasa: null, Empoca: null }) return null;
        var acida = Acida(exames);
        // A humidícola só entra onde a água empoça: é para isso que as fontes a indicam
        var capins = Enum.GetValues<CapimParaPlantar>().Where(c => c != CapimParaPlantar.Humidicola || r.Empoca == true)
            .Select(c => Avaliar(c, r, chuva?.Mm, acida)).OrderBy(c => c.Como).ThenBy(c => c.Capim).ToList();
        var combinam = capins.Where(c => c.Como == ComoCombina.Combina).Select(c => c.Nome).ToList();
        return new(combinam.Count == 0 ? Textos.ResumoNenhum : Preencher(Textos.Resumo, ("capins", Lista(combinam))), capins, Avisos(r, chuva));
    }

    private CapimNaTerra Avaliar(CapimParaPlantar capim, RespostasDoSolo r, double? mm, bool acida)
    {
        var motivos = new List<(ComoCombina Como, string Frase)>();
        void Cuidado(string frase) => motivos.Add((ComoCombina.ComCuidado, frase));
        void Nao(string frase) => motivos.Add((ComoCombina.NaoCombina, frase));

        switch (capim)
        {
            case CapimParaPlantar.Buffel:
                NaoAguentaAgua(Textos.NaoAguentaAgua);
                if (mm < ChuvaMinimaDoBuffel) Cuidado(Pede(Textos.ChuvaPouca, ChuvaMinimaDoBuffel));
                if (mm > ChuvaMaximaDoBuffel * (1 + MargemDaChuva)) Cuidado(Pede(Textos.ChuvaDemais, ChuvaMaximaDoBuffel));
                if (acida) Cuidado(Textos.TerraAcida);
                break;
            case CapimParaPlantar.Corrente:
                if (r.Empoca != false) Cuidado(Textos.CorrenteAgua);
                if (mm < ChuvaDoCorrente) Cuidado(Pede(Textos.CorrenteChuva, ChuvaDoCorrente));
                break;
            case CapimParaPlantar.Andropogon:
                NaoAguentaAgua(Textos.NaoAguentaAgua);
                if (mm is null or < ChuvaDoAndropogon) Cuidado(Pede(Textos.AndropogonChuva, ChuvaDoAndropogon));
                break;
            case CapimParaPlantar.Massai:
                Cuidado(Textos.MassaiAdubo);
                if (r.Terra == TipoDeTerra.Areia) Cuidado(Textos.MassaiAreia);
                if (r.Empoca == true) Cuidado(Textos.SemPesquisaAgua);
                Exigente();
                break;
            case CapimParaPlantar.PiataPaiaguas:
                Cuidado(Textos.FertilidadeMedia);
                if (r.Empoca == true) Cuidado(Textos.SemPesquisaAgua);
                Exigente();
                break;
            case CapimParaPlantar.Marandu:
                NaoAguentaAgua(Textos.AguentaMalAgua);
                Cuidado(Textos.FertilidadeMedia);
                Exigente();
                break;
            case CapimParaPlantar.Humidicola:
                Cuidado(Textos.Humidicola);
                break;
        }
        // Em terra com pedra a Embrapa fala bem do andropógon (cascalho) e do buffel (áreas pedregosas). Pedra costuma vir com
        // terra rasa, e para ela nenhum tem indicação: sem saber se é rasa, nenhum dos dois fica em "combina"
        var vaiNaPedra = capim is CapimParaPlantar.Andropogon or CapimParaPlantar.Buffel;
        var semPesquisaNaPedra = r.Pedra == QuantaPedra.Muita && !vaiNaPedra;
        if (r.Rasa == true)
            Cuidado(capim == CapimParaPlantar.Buffel ? Textos.BuffelRasa : semPesquisaNaPedra ? Textos.SemPesquisaPedraRasa : Textos.SemPesquisaRasa);
        else if (semPesquisaNaPedra) Cuidado(Textos.SemPesquisaPedra);
        else if (r is { Pedra: QuantaPedra.Muita, Rasa: null }) Cuidado(Textos.PedraVejaSeRasa);

        var pior = motivos.Count == 0 ? ComoCombina.Combina : motivos.Max(m => m.Como);
        return new(capim, Nome(capim), pior, pior == ComoCombina.Combina ? Bom(capim, r) : string.Join(" ", motivos.Where(m => m.Como == pior).Select(m => m.Frase)));

        // Sem saber se empoça, não dá para dizer que combina
        void NaoAguentaAgua(string frase)
        {
            if (r.Empoca == true) Nao(frase);
            else if (r.Empoca is null) Cuidado($"{frase} {Textos.VejaSeEmpoca}");
        }

        void Exigente()
        {
            if (mm < ChuvaDosExigentes * (1 - MargemDaChuva)) Nao(Pede(Textos.ChuvaPouca, ChuvaDosExigentes));
            else if (mm < ChuvaDosExigentes * (1 + MargemDaChuva)) Cuidado(Pede(Textos.ChuvaPerto, ChuvaDosExigentes));
            else if (mm < ChuvaDosExigentesNoPastoCerto) Cuidado(Pede(Textos.ChuvaPastoCerto, ChuvaDosExigentesNoPastoCerto));
            else if (mm is null) Cuidado(Pede(Textos.ChuvaPrecisa, ChuvaDosExigentes));
        }
    }

    /// <summary>O alumínio que apareceu no laudo ou o pH em água baixo. O pH em cloreto usa outra régua: não entra.</summary>
    private static bool Acida(IReadOnlyList<ExameSolo> exames)
    {
        static decimal? EmAgua(NumerosDoExame n) => n.PhMedidoEm == MeioDoPh.Agua ? n.Ph : null;
        return exames.Where(e => (e.Numeros.Aluminio ?? EmAgua(e.Numeros)) is not null).OrderByDescending(e => e.Data).ThenByDescending(e => e.Id)
            .FirstOrDefault()?.Numeros is { } n && (n.Aluminio > 0 || EmAgua(n) < PhBaixo);
    }

    private List<string> Avisos(RespostasDoSolo r, ChuvaMediaDoAno? chuva)
    {
        var avisos = new List<string>
        {
            Textos.SoParaCapimNovo,
            chuva is null ? Textos.SemChuva : Preencher(Textos.Chuva, ("mm", Numeros.Inteiro((int)(Math.Round(chuva.Mm / 10) * 10))), ("de", chuva.De), ("ate", chuva.Ate)),
        };
        if (r.Rasa == true) avisos.Add(Textos.RasaComMata);
        if (r.PartesDiferentes == true) avisos.Add(Textos.PartesDiferentes);
        var faltam = new[] { (r.Terra is null, Textos.FaltaTerra), (r.Pedra is null, Textos.FaltaPedra), (r.Rasa is null, Textos.FaltaRasa), (r.Empoca is null, Textos.FaltaEmpoca) }
            .Where(f => f.Item1).Select(f => f.Item2).ToList();
        if (faltam.Count > 0) avisos.Add(Preencher(Textos.Faltam, ("faltas", Lista(faltam))));
        return avisos;
    }

    public string Titulo(ComoCombina como) => como switch
    {
        ComoCombina.Combina => Textos.GrupoCombina,
        ComoCombina.ComCuidado => Textos.GrupoCuidado,
        _ => Textos.GrupoNaoCombina,
    };

    private string Nome(CapimParaPlantar capim) => capim switch
    {
        CapimParaPlantar.Buffel => Textos.NomeBuffel,
        CapimParaPlantar.Corrente => Textos.NomeCorrente,
        CapimParaPlantar.Andropogon => Textos.NomeAndropogon,
        CapimParaPlantar.Massai => Textos.NomeMassai,
        CapimParaPlantar.PiataPaiaguas => Textos.NomePiataPaiaguas,
        CapimParaPlantar.Marandu => Textos.NomeMarandu,
        _ => Textos.NomeHumidicola,
    };

    /// <summary>Por que combina. Só estes três chegam a "combina": os outros sempre pedem adubo, exame ou o técnico.</summary>
    private string Bom(CapimParaPlantar capim, RespostasDoSolo r) => capim switch
    {
        CapimParaPlantar.Buffel => r.Pedra == QuantaPedra.Muita ? $"{Textos.BomBuffel} {Textos.BomBuffelPedra}" : Textos.BomBuffel,
        CapimParaPlantar.Corrente => Textos.BomCorrente,
        _ => Textos.BomAndropogon,
    };

    private static string Pede(string modelo, double mm) => Preencher(modelo, ("mm", Numeros.Inteiro((int)mm)));

    private static string Lista(List<string> itens) => itens.Count == 1 ? itens[0] : $"{string.Join(", ", itens.SkipLast(1))} e {itens[^1]}";
}
