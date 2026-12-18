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
/// <param name="Suplemento">
/// Sem comida de volume lançada (gado no pasto com proteinado, sal ou ração): o suplemento que acaba primeiro. Só para a
/// tela mostrar o que o gado come no lugar de "falta lançar": não entra nas contas da seca (simulador, seca longa, chance
/// de faltar), porque o suplemento ajuda o gado no pasto, mas não segura o rebanho sem o capim.
/// </param>
public sealed record AutonomiaDaFazenda(FonteDaFazenda? Comida, FonteDaFazenda? Agua, IReadOnlyList<FonteDaFazenda> Fontes,
    IReadOnlyList<FonteDaFazenda> ComplementosAntes, IReadOnlyList<string> Falta, FonteDaFazenda? Suplemento = null)
{
    /// <summary>O que a tela mostra no lado da comida: a comida de volume ou, sem ela, o suplemento.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public FonteDaFazenda? ComidaNaTela => Comida ?? Suplemento;
}

/// <summary>Como está um lado da resposta (comida ou água), para a cor e o ícone do cartão: cor nunca é o único sinal.</summary>
public enum SituacaoDaResposta { Pendente, Urgente, Atencao, Folga }

/// <summary>
/// Um lado da resposta da autonomia, curto para bater o olho no celular: o rótulo ("Água"), o destaque ("11 a 60 dias"
/// ou "Falta lançar"), o detalhe (as datas ou o que lançar) e, quando é o que acaba antes, a nota com o nome da fonte.
/// </summary>
public sealed record LadoDaResposta(TipoFonte Tipo, string Rotulo, string Destaque, string? Detalhe, string? Nota, SituacaoDaResposta Situacao);
