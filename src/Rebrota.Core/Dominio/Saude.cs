namespace Rebrota.Core.Dominio;

/// <summary>O que foi feito ou visto no lote. Gravado em minúsculas com sublinhado (<c>.Banco()</c>).</summary>
public enum TipoSaude { Vacina, Vermifugo, Tratamento, Doenca, Veterinario, Morte }

/// <summary>
/// Um registro de saúde do lote. <see cref="Produto"/> é a vacina, o vermífugo ou o remédio; na doença, o que foi
/// visto; no veterinário, o motivo. <see cref="ProximaDose"/> é quando repetir (o calendário sanitário).
/// </summary>
public sealed record EventoSaude(long Id, Guid LoteId, string LoteNome, TipoSaude Tipo, DateOnly Data, string? Produto, string? Dose,
    int? Animais, decimal? Custo, string? Observacao, DateOnly? ProximaDose)
{
    /// <summary>Os dias de carência da bula (vacina, vermífugo e remédio): o animal não vai para o abate enquanto durar.</summary>
    public int? CarenciaDias { get; init; }

    /// <summary>O primeiro dia em que o animal pode ir para o abate (nulo: sem carência).</summary>
    public DateOnly? LiberaEm => CarenciaDias is { } dias ? Data.AddDays(dias) : null;
}

/// <summary>Um remédio ou vacina guardado na fazenda. A quantidade é como o produtor diz ("2 frascos de 50 ml").</summary>
public sealed record Remedio(long Id, string Nome, string? Quantidade, DateOnly? Validade);

/// <summary>Uma dose marcada para repetir, com a situação de hoje.</summary>
public sealed record DoseMarcada(EventoSaude Evento, DateOnly Quando, SituacaoDose Situacao);

public enum SituacaoDose { Atrasada, EstaSemana, Agendada }

public enum SituacaoValidade { Vencido, Vencendo, NoPrazo, SemValidade }

/// <summary>O que mudou no lote ao gravar uma morte (ou nada, nos outros eventos).</summary>
public enum ResultadoSaude { Gravado, LoteEncerrado, JaRegistrado, LoteMudou }

public static class RotulosSaude
{
    public static string Nome(this TipoSaude tipo) => tipo switch
    {
        TipoSaude.Vacina => "Vacina",
        TipoSaude.Vermifugo => "Vermífugo",
        TipoSaude.Tratamento => "Tratamento",
        TipoSaude.Doenca => "Doença ou sintoma",
        TipoSaude.Veterinario => "Veterinário",
        _ => "Morte",
    };

    /// <summary>O rótulo do campo "produto" no formulário, conforme o tipo.</summary>
    public static string RotuloProduto(this TipoSaude tipo) => tipo switch
    {
        TipoSaude.Vacina => "Qual vacina",
        TipoSaude.Vermifugo => "Qual vermífugo",
        TipoSaude.Tratamento => "Qual remédio",
        TipoSaude.Doenca => "O que foi visto",
        TipoSaude.Veterinario => "Motivo da visita",
        _ => "Causa (se souber)",
    };

    /// <summary>Uma linha para listas e para o histórico: "Vacina: aftosa".</summary>
    public static string NaTela(this EventoSaude e) =>
        string.IsNullOrWhiteSpace(e.Produto) ? e.Tipo.Nome() : $"{e.Tipo.Nome()}: {e.Produto.Trim()}";
}
