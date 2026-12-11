namespace Rebrota.Core.Dominio;

/// <summary>De que é a fonte do balanço: comida de volume (silagem, palma, feno), complemento (sal, proteinado, ração) ou água.</summary>
public enum TipoFonte { Comida, Complemento, Agua }

/// <summary>
/// Uma linha do balanço da fazenda: quanto tem, quanto sai por dia e até quando dá, sem chuva, em faixa de datas
/// (<see cref="De"/>, mais cedo, com o gado ganhando peso; <see cref="Ate"/>, mais tarde, sem ganho). <see cref="NaoAcaba"/>:
/// poço e água encanada. <see cref="SemDado"/> diz o que falta para a conta.
/// </summary>
/// <param name="ComReserva">Todos os lotes desta fonte têm reserva: quando ela acaba, a água da fazenda segue pela reserva.</param>
public sealed record FonteDaFazenda(TipoFonte Tipo, string Nome, OrigemDado Origem, string? Tem, string? PorDia, DateOnly? De, DateOnly? Ate,
    bool NaoAcaba, string? SemDado, string? Nota, string Link, bool ComReserva = false)
{
    /// <summary>Entra na conta (tem data, ou não acaba).</summary>
    public bool ComConta => SemDado is null && (De is not null || NaoAcaba);
}

/// <summary>
/// Até quando a fazenda aguenta sem chuva, com o rebanho de hoje: a comida de volume e a água que acabam primeiro, o
/// balanço de cada fonte, os complementos que acabam antes da comida e o que falta lançar para a conta ficar completa.
/// </summary>
public sealed record AutonomiaDaFazenda(FonteDaFazenda? Comida, FonteDaFazenda? Agua, IReadOnlyList<FonteDaFazenda> Fontes,
    IReadOnlyList<FonteDaFazenda> ComplementosAntes, IReadOnlyList<string> Falta);
