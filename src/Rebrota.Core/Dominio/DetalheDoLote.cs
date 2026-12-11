namespace Rebrota.Core.Dominio;

/// <summary>
/// O que o produtor conta a mais sobre o lote (<c>lote_detalhe</c>): a raça, a fase das fêmeas e os animais marcados para
/// descarte. Tudo opcional; raça e fase não mudam a conta do consumo. A raça é o nome como o produtor escolheu ou
/// escreveu (<see cref="Servicos.ServicoDetalheLote.Raca"/>), até 60 letras.
/// </summary>
public sealed record DetalheLote(Guid LoteId, string? Raca, int? Prenhes, int? Paridas, int? Vazias, int? Improdutivos, int? PesoAbate,
    DateTimeOffset? AtualizadoEm = null, string? AtualizadoPor = null)
{
    public static DetalheLote Vazio(Guid loteId) => new(loteId, null, null, null, null, null, null);

    public int Fases => (Prenhes ?? 0) + (Paridas ?? 0) + (Vazias ?? 0);
    public int Descarte => (Improdutivos ?? 0) + (PesoAbate ?? 0);
    public bool TemFase => Prenhes is not null || Paridas is not null || Vazias is not null;
    public bool TemDescarte => Descarte > 0;
}

/// <summary>
/// Uma conferência da cor da mucosa do olho (Famacha) num lote de cabras ou ovelhas: quantos animais em cada nota, de 1
/// (vermelho, sem anemia) a 5 (branco, anemia forte).
/// </summary>
public sealed record ConferenciaFamacha(long Id, Guid LoteId, DateOnly Data, int Nota1, int Nota2, int Nota3, int Nota4, int Nota5, string? Observacao,
    string Usuario = "")
{
    public int Animais => Nota1 + Nota2 + Nota3 + Nota4 + Nota5;
    /// <summary>Os de nota 4 e 5 (os que pedem atenção: a mucosa clara).</summary>
    public int Claros => Nota4 + Nota5;
    public IReadOnlyList<int> Notas => [Nota1, Nota2, Nota3, Nota4, Nota5];
}
