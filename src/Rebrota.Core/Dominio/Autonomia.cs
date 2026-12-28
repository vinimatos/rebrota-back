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

    /// <summary>
    /// A represa sem a profundidade informada: o link da tela Água já na pergunta (nulo: não é represa ou já tem). É o que
    /// mais alarga a faixa, então a resposta da tela pede.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LinkDaProfundidade { get; init; }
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
/// <param name="NoPastoCom">
/// Sem comida de volume nem suplemento que seja alimento: o sal mineral (ou a ureia) que o gado come no pasto. A tela diz
/// "só pasto" e pede para medir o capim, em vez de contar os dias do sal como se fossem de comida.
/// </param>
/// <param name="Guardadas">
/// A comida de volume no estoque (ou no campo) que nenhum lote come ainda, como o silo fechado para o pico da seca, com os
/// dias que daria ao rebanho no pasto se ele comesse só ela. Só para a tela: não entra nas contas da seca.
/// </param>
public sealed record AutonomiaDaFazenda(FonteDaFazenda? Comida, FonteDaFazenda? Agua, IReadOnlyList<FonteDaFazenda> Fontes,
    IReadOnlyList<FonteDaFazenda> ComplementosAntes, IReadOnlyList<string> Falta, FonteDaFazenda? Suplemento = null,
    FonteDaFazenda? NoPastoCom = null, IReadOnlyList<ComidaGuardada>? Guardadas = null, IReadOnlyList<ProjecaoDaTroca>? Trocas = null)
{
    /// <summary>
    /// Os dias do suplemento com o lote que combinou passar para ele, pelo nome da linha: a do suplemento ou a da comida
    /// que o lote deixa (nulo: nenhum).
    /// </summary>
    public ProjecaoDaTroca? TrocaDe(FonteDaFazenda? fonte) =>
        fonte is null ? null : Trocas?.FirstOrDefault(t => string.Equals(t.Produto, fonte.Nome, StringComparison.OrdinalIgnoreCase))
            ?? Trocas?.FirstOrDefault(t => t.Deixam(fonte.Nome));

    /// <summary>O que a tela mostra no lado da comida: a comida de volume ou, sem ela, o suplemento.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public FonteDaFazenda? ComidaNaTela => Comida ?? Suplemento;

    /// <summary>Quantos dias, somadas, as comidas guardadas dariam ao rebanho no pasto (nulo: nenhuma com a conta).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? DiasGuardada => Guardadas?.Where(g => g.Dias is > 0).Sum(g => g.Dias) is > 0 and var dias ? dias : null;
}

/// <summary>
/// Comida de volume que nenhum lote come ainda (silagem no silo fechado, feno, palma guardada ou no campo).
/// <paramref name="Dias"/>: quantos dias ela daria se o rebanho no pasto comesse só ela, pela matéria seca e pelo consumo
/// de cada categoria (a mesma conta da lotação); nulo sem a matéria seca do alimento ou sem o peso dos lotes.
/// </summary>
/// <param name="NoCampoKg">Quanto do total ainda está no campo (palma e capineira não cortadas).</param>
/// <param name="SemPeso">Não deu para estimar os dias porque nenhum lote no pasto tem peso.</param>
/// <param name="Tipo">O tipo do produto (a palma leva o aviso de que não pode ser a única comida).</param>
public sealed record ComidaGuardada(string Nome, decimal Kg, int? Dias, decimal NoCampoKg = 0, bool SemPeso = false,
    TipoSuplemento Tipo = TipoSuplemento.Silagem);

/// <summary>Como está um lado da resposta (comida ou água), para a cor e o ícone do cartão: cor nunca é o único sinal.</summary>
public enum SituacaoDaResposta { Pendente, Urgente, Atencao, Folga }

/// <summary>
/// Um lado da resposta da autonomia, curto para bater o olho no celular: o rótulo ("Água"), o destaque ("Conte com
/// 11 dias", "Pode faltar já" ou "Falta lançar"), o detalhe (a data, o melhor caso ou o que lançar) e, quando é o que acaba antes, a nota com o nome da fonte.
/// </summary>
/// <param name="Troca">Com um lote que combinou passar para o suplemento: os dias com ele comendo também (<see cref="ProjecaoDaTroca"/>).</param>
/// <param name="Dica">O que informar para a faixa ficar mais curta (a profundidade da represa); nula quando não falta.</param>
/// <param name="DicaLink">A tela onde se informa a <paramref name="Dica"/>.</param>
public sealed record LadoDaResposta(TipoFonte Tipo, string Rotulo, string Destaque, string? Detalhe, string? Nota, SituacaoDaResposta Situacao,
    string? Troca = null, string? Dica = null, string? DicaLink = null);
