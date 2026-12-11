namespace Rebrota.Core.Servicos;

/// <summary>
/// Anotações da visita no relatório da consulta por CAR: confere o que chegou do formulário (texto, foto ou os dois).
/// Função pura; quem pode anotar e o "não se altera" ficam no banco (consulta_car_nota).
/// </summary>
public sealed class ServicoNotaVisita(Frases frases)
{
    public const int TextoMaximo = 2000;

    public FrasesNotaVisita Textos => frases.ConsultaCar.Notas;

    /// <summary>O texto limpo (nulo quando vazio) e os erros por campo ("Texto", "foto").</summary>
    public (string? Texto, IReadOnlyDictionary<string, string> Erros) Ler(string? texto, bool temFoto)
    {
        var erros = new Dictionary<string, string>();
        var limpo = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
        if (limpo is null && !temFoto) erros["Texto"] = Textos.ErroVazia;
        else if (limpo is { Length: > TextoMaximo }) erros["Texto"] = Frases.Preencher(Textos.ErroLonga, ("letras", TextoMaximo));
        return (limpo, erros);
    }

    /// <summary>"1 anotação", "3 anotações" (vazio quando não há), no selo de "Minhas consultas".</summary>
    public string NaLista(int n) => n switch
    {
        <= 0 => "",
        1 => Textos.UmaNaLista,
        _ => Frases.Preencher(Textos.NaLista, ("n", n)),
    };
}
