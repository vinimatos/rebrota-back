using System.Text.RegularExpressions;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Titular de processo minerário da ANM: o nome só aparece quando é de empresa ou órgão público. A base da ANM não diz
/// se o titular é pessoa física ou jurídica; aqui se reconhece pela forma do nome (LTDA, S.A., EIRELI, Mineração,
/// Prefeitura...). Na dúvida, o nome não aparece. A mesma regra está no script de carga (pipeline/carregar_sigmine.py),
/// que não grava o nome de quem não passa nela.
/// </summary>
public static partial class TitularMineracao
{
    public static bool PessoaJuridica(string? titular) =>
        !string.IsNullOrWhiteSpace(titular) && Juridica().IsMatch(LeitorAlerta.SemAcento(titular).ToUpperInvariant());

    // Palavras inteiras (S.A., S/A, LTDA, EPP...) ou começos (MINERA → mineração, mineradora; EMPREEND → empreendimentos).
    // "SA" sem ponto fica de fora: é também o sobrenome Sá
    [GeneratedRegex(@"(^|[^A-Z0-9])(LTDA|LIMITADA|S\.\s?A\.?|S/A|EIRELI|EPP|CIA\.?|COMPANHIA|MINERA\w*|MINERIO\w*|MINERAIS|"
        + @"MINAS|EMPRESA\w*|EMPREEND\w*|INDUSTRI\w*|COMERCI\w*|COOPERATIV\w*|CONSORCIO|ASSOCIACAO|SOCIEDADE|PREFEITURA|MUNICIPIO|"
        + @"SECRETARIA|DEPARTAMENTO|DNIT|DER|ESTADO|GOVERNO|UNIAO|INSTITUTO|FUNDACAO|CONSTRU\w*|ENGENHARIA|AGROPECUARIA|"
        + @"PARTICIPACOES|HOLDING|INVESTIMENTOS|TRANSPORTES|SERVICOS|EXTRACAO|EXPLORACAO|PEDREIRA|AREIA\w*|CERAMICA|CIMENTO\w*|"
        + @"CALCARIO|GRANITO\w*|MARMORE\w*|RESOURCES|MINING)([^A-Z0-9]|$)", RegexOptions.CultureInvariant)]
    private static partial Regex Juridica();
}
