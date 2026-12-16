using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// A ficha da fonte de água e a medida do sal (tela Qualidade da água). Tudo vem de documento da Embrapa: os avisos da
/// ficha do cap. 5 de "Manejo da água na pecuária" e a faixa do sal da tabela da Embrapa Semiárido (ver
/// <see cref="FaixaSal"/>). O app não inventa limite: quando a fonte não diz, a ficha não avisa.
/// </summary>
public static class RegraQualidadeAgua
{
    /// <summary>Água a no máximo esta distância de qualquer parte do pasto (Embrapa, cap. 5).</summary>
    public const int DistanciaMaximaM = 300;

    /// <summary>Parte do pasto longe da água abaixo disto não aparece (sobra de desenho, cantinho de cerca).</summary>
    public const decimal TarefasLongeMinimas = 1m;
    public const decimal FracaoLongeMinima = 0.05m;

    /// <summary>A faixa do sal pela leitura do medidor (o limite de cada faixa entra na faixa de cima, a de mais cuidado).</summary>
    public static FaixaSal Faixa(decimal valor, UnidadeSal unidade)
    {
        if (unidade == UnidadeSal.Ppm)
            return valor switch
            {
                < 1000m => FaixaSal.Excelente,
                < 5000m => FaixaSal.MuitoBoa,
                < 7000m => FaixaSal.ServeParaOGado,
                <= 10000m => FaixaSal.MuitoLimitada,
                _ => FaixaSal.NaoUse,
            };
        var dsm = unidade == UnidadeSal.UsCm ? valor / 1000m : valor;
        return dsm switch
        {
            < 1.5m => FaixaSal.Excelente,
            < 5m => FaixaSal.MuitoBoa,
            < 8m => FaixaSal.ServeParaOGado,
            < 11m => FaixaSal.Limitada,
            <= 16m => FaixaSal.MuitoLimitada,
            _ => FaixaSal.NaoUse,
        };
    }

    /// <summary>O que a faixa quer dizer para o gado, pela tabela da unidade lida.</summary>
    public static string Texto(FaixaSal faixa, UnidadeSal unidade, FrasesQualidadeAgua frases) =>
        (unidade == UnidadeSal.Ppm ? frases.PelosSolidos : frases.PelaCondutividade).Da(faixa);

    /// <summary>A faixa em que a tabela manda poupar vaca prenhe, vaca dando leite e animal novo.</summary>
    public static bool PedeCuidadoComVacaEBezerro(FaixaSal faixa, UnidadeSal unidade) =>
        faixa >= (unidade == UnidadeSal.Ppm ? FaixaSal.ServeParaOGado : FaixaSal.Limitada);

    /// <summary>Com sal que o gado pode estranhar, a troca de água vai aos poucos (Embrapa Semiárido).</summary>
    public static bool TrocarAosPoucos(FaixaSal faixa) => faixa is >= FaixaSal.MuitoBoa and < FaixaSal.NaoUse;

    /// <summary>Lote que sente mais o sal (pode ter vaca prenhe ou dando leite, ou é de animal novo).</summary>
    public static bool CategoriaSensivel(string categoria) => categoria is "vaca" or "novilha" or "bezerro";

    /// <summary>A leitura como o aparelho mostra, com o número no jeito do Brasil ("1.200 µS/cm", "2,5 mS/cm").</summary>
    public static string Leitura(decimal valor, UnidadeSal unidade) =>
        $"{valor.ToString("#,##0.##", Numeros.PtBr)} {unidade.Simbolo()}";

    /// <summary>
    /// Os avisos da ficha, o mais urgente primeiro. A ficha só avisa do que foi respondido; com o gado entrando na
    /// represa, a água barrenta e a falta de bebedouro ficam no aviso dele (o que fazer é o mesmo).
    /// </summary>
    public static IReadOnlyList<AvisoDaFonte> Avisos(FichaFonte ficha, bool represa, FrasesAvisosDaFicha frases)
    {
        var avisos = new List<AvisoDaFonte>();
        void Avisar(string codigo, FrasesAvisoDaFicha a, bool urgente = false) =>
            avisos.Add(new AvisoDaFonte(codigo, a.Titulo, a.OQueFazer, a.Porque, urgente));
        var entra = represa && ficha.GadoEntra == true;
        if (ficha.BichoMorto == true) Avisar("bicho_morto", frases.BichoMorto, urgente: true);
        if (entra) Avisar("gado_entra", frases.GadoEntra);
        if (ficha.Cor == CorAgua.Verde) Avisar("cor_verde", frases.CorVerde);
        if (ficha.Cor == CorAgua.Barrenta && !entra) Avisar("cor_barrenta", represa ? frases.CorBarrenta : frases.CorBarrentaFonte);
        if (ficha.Bebedouro == EstadoBebedouro.Sujo) Avisar("bebedouro_sujo", frases.BebedouroSujo);
        if (ficha.Bebedouro == EstadoBebedouro.NaoTem && !entra) Avisar("sem_bebedouro", frases.SemBebedouro);
        if (ficha.Bebedouro != EstadoBebedouro.NaoTem && ficha.Piso == false) Avisar("sem_piso", frases.SemPiso);
        if (ficha.Sombra == false) Avisar("sem_sombra", frases.SemSombra);
        return avisos;
    }

    /// <summary>
    /// O selo da ficha na lista das águas: "sem_ficha", "em_dia", "cuidar" ou "urgente" (com o título do aviso urgente,
    /// o bicho morto). Código e texto: a cor nunca é o único sinal.
    /// </summary>
    public static (string Codigo, string Texto) Situacao(FichaFonte? ficha, IReadOnlyList<AvisoDaFonte> avisos, FrasesQualidadeAgua frases) =>
        ficha is null ? ("sem_ficha", frases.ResumoSemFicha)
        : avisos.FirstOrDefault(a => a.Urgente) is { } urgente ? ("urgente", urgente.Titulo)
        : avisos.Count switch
        {
            0 => ("em_dia", frases.ResumoEmDia),
            1 => ("cuidar", frases.ResumoUmAviso),
            var n => ("cuidar", Frases.Preencher(frases.ResumoAvisos, ("n", n))),
        };

    /// <summary>As respostas da ficha como o formulário manda e recebe ("gadoEntra" → "sim").</summary>
    public static IReadOnlyDictionary<string, string> Respostas(FichaFonte ficha)
    {
        var r = new Dictionary<string, string>();
        static string SimNao(bool v) => v ? "sim" : "nao";
        if (ficha.GadoEntra is { } entra) r["gadoEntra"] = SimNao(entra);
        if (ficha.Cor is { } cor) r["cor"] = cor.Banco();
        if (ficha.BichoMorto is { } morto) r["bichoMorto"] = SimNao(morto);
        if (ficha.Bebedouro is { } bebedouro) r["bebedouro"] = bebedouro.Banco();
        if (ficha.Piso is { } piso) r["piso"] = SimNao(piso);
        if (ficha.Sombra is { } sombra) r["sombra"] = SimNao(sombra);
        return r;
    }

    /// <summary>
    /// Lê as respostas do formulário. Devolve a ficha ou os erros por pergunta (a chave é a da pergunta). Pergunta sem
    /// resposta fica nula; pelo menos uma tem de vir.
    /// </summary>
    public static (FichaFonte? Ficha, IReadOnlyDictionary<string, string> Erros) Ler(DateOnly data, IReadOnlyDictionary<string, string?>? respostas,
        bool represa, FrasesQualidadeAgua frases)
    {
        var erros = new Dictionary<string, string>();
        var lidas = new Dictionary<string, string>();
        foreach (var (chave, valor) in respostas ?? new Dictionary<string, string?>())
        {
            if (string.IsNullOrWhiteSpace(valor)) continue;
            var pergunta = frases.Perguntas.FirstOrDefault(p => p.Chave == chave);
            if (pergunta is null) erros[chave] = "Pergunta que não está na ficha.";
            else if (pergunta.SoRepresa && !represa) erros[chave] = "Esta pergunta é só da represa.";
            else if (pergunta.Opcoes.All(o => o.Valor != valor)) erros[chave] = "Escolha uma das respostas.";
            else lidas[chave] = valor;
        }
        if (lidas.GetValueOrDefault("bebedouro") == "nao_tem" && lidas.ContainsKey("piso"))
            erros["piso"] = "Sem bebedouro, não há piso em volta dele para responder.";
        if (erros.Count == 0 && lidas.Count == 0) erros["respostas"] = "Responda pelo menos uma pergunta da ficha.";
        if (erros.Count > 0) return (null, erros);

        bool? SimNao(string chave) => lidas.TryGetValue(chave, out var v) ? v == "sim" : null;
        T? Opcao<T>(string chave) where T : struct, Enum => lidas.TryGetValue(chave, out var v) ? ValoresBanco.DoBanco<T>(v) : null;
        return (new FichaFonte(data, SimNao("gadoEntra"), Opcao<CorAgua>("cor"), SimNao("bichoMorto"), Opcao<EstadoBebedouro>("bebedouro"),
            SimNao("piso"), SimNao("sombra")), erros);
    }
}
