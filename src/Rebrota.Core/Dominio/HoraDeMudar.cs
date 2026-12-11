namespace Rebrota.Core.Dominio;

/// <summary>Começo, meio ou fim do mês, na saída que o produtor conta com data aproximada.</summary>
public enum ParteDoMes { Comeco, Meio, Fim }

/// <summary>"Quando você tirou o gado deste pasto?": o mês e a parte dele, como o produtor contou.</summary>
public sealed record SaidaInformada(DateOnly Mes, ParteDoMes Parte)
{
    /// <summary>O dia do meio de cada parte (5, 15 ou 25).</summary>
    public DateOnly Dia => new(Mes.Year, Mes.Month, Parte switch { ParteDoMes.Comeco => 5, ParteDoMes.Meio => 15, _ => 25 });
}

/// <summary>Um dia em que o gado saiu do pasto: do histórico do app (exato) ou contado pelo produtor (aproximado).</summary>
public sealed record SaidaDoPasto(DateOnly Data, bool Aproximada);

/// <summary>O gado que está no pasto agora, para o ritmo de consumo (o mais antigo dá a data de entrada).</summary>
/// <param name="GanhoKgDia">Ganho das últimas pesagens (nulo: sem dado).</param>
public sealed record LoteNoPasto(Guid Id, string Nome, int Quantidade, DateOnly Desde, decimal? PesoKg, decimal? GanhoKgDia);

/// <summary>Como ficou a conta da hora de mudar o lote.</summary>
public enum ResultadoHoraDeMudar { SemSaidas, SaidasSemFoto, PoucasFotos, PoucoHistorico, NaoEstaCaindo, JaNoPonto, Longe, Previsao }

/// <summary>Um ponto do gráfico: a comida no pasto (0 = o mais baixo que o pasto já teve, 1 = o mais alto).</summary>
public sealed record PontoDeComida(DateOnly Data, double Comida);

/// <summary>
/// A hora de mudar o lote: a faixa de datas (<see cref="De"/> a <see cref="Ate"/>) em que a comida no pasto chega
/// à faixa em que o gado costuma sair dali (<see cref="FaixaBaixa"/> a <see cref="FaixaAlta"/>). Fora de
/// <see cref="ResultadoHoraDeMudar.Previsao"/>, as datas são nulas e a frase diz por quê.
/// </summary>
public sealed record HoraDeMudar(
    ResultadoHoraDeMudar Resultado,
    DateOnly? De,
    DateOnly? Ate,
    int SaidasUsadas,
    bool Aproximada,
    double? FaixaBaixa,
    double? FaixaAlta,
    IReadOnlyList<PontoDeComida> Pontos,
    PontoDeComida? Agora,
    IReadOnlyList<string> Frases)
{
    public bool TemData => Resultado == ResultadoHoraDeMudar.Previsao;
}
