namespace Rebrota.Core.Dominio;

/// <summary>
/// O que se confere na entrada do lote (documento: "Protocolo de entrada"): recepção com água e volumoso, pesagem e
/// identificação, vacinas, parasitas, castração com antecedência e lote parelho. Produto e dose ficam na saúde do lote.
/// </summary>
public enum ItemEntrada { Recepcao, Pesagem, Vacinas, Parasitas, Castracao, Parelho }

/// <summary>Quanto foi de um alimento para o lote no dia (kg como chega).</summary>
public sealed record ItemDoTrato(long IngredienteId, decimal KgMnLote);

/// <summary>
/// O que o vaqueiro vê no curral antes do primeiro trato: a nota do cocho (0 limpo a 4 quase não comeram), a das fezes
/// (1 aguada a 5 seca), a sobra pesada (opcional), os doentes e se o bebedouro estava limpo.
/// </summary>
public sealed record LeituraDoTrato(int CochoNota, int FezesNota, decimal? SobraKg, int Doentes, bool BebedouroLimpo);

/// <summary>
/// O trato de um dia: a fase da dieta, as cabeças, a leitura, o fator (a comida do dia sobre a do plano), se foi o que o
/// app falou e quanto foi de cada alimento.
/// </summary>
public sealed record NovoTrato(DateOnly Data, FaseDieta Fase, int Cabecas, LeituraDoTrato Leitura, decimal Fator, bool ComoSugerido,
    IReadOnlyList<ItemDoTrato> Itens);

/// <summary>Um trato gravado, com quem lançou e a versão (para a correção não passar por cima de outra).</summary>
public sealed record Trato(long Id, Guid CicloId, NovoTrato Dados, string? UsuarioNome, DateTimeOffset Versao)
{
    public DateOnly Data => Dados.Data;
    public FaseDieta Fase => Dados.Fase;
    public decimal Fator => Dados.Fator;
    public LeituraDoTrato Leitura => Dados.Leitura;
}

/// <summary>Como acabou a gravação do trato.</summary>
public enum ResultadoTrato { Gravado, Corrigido, Repetido, JaTemNoDia, AlteradoPorOutro, NaoAndamento }

/// <summary>O começo da engorda: o lote, o curral, o dia, o peso e o que já foi feito na entrada.</summary>
public sealed record ComecoDoCiclo(Guid LoteId, Guid CurralId, DateOnly Data, decimal PesoEntradaKg, IReadOnlyList<ItemEntrada> Entrada);

/// <summary>Como acabou o começo da engorda.</summary>
public enum ResultadoComeco { Gravado, NaoEncontrado, NaoPlanejado, LoteEmOutra, LoteSemLugar, LugarDepois, DataInvalida }

public static class RotulosTrato
{
    public static string Nome(this ItemEntrada item) => item switch
    {
        ItemEntrada.Recepcao => "Recepção: só água e volumoso no primeiro dia",
        ItemEntrada.Pesagem => "Pesagem e identificação de cada animal",
        ItemEntrada.Vacinas => "Vacinas indicadas pelo veterinário",
        ItemEntrada.Parasitas => "Remédio contra verme, carrapato e mosca",
        ItemEntrada.Castracao => "Castração feita com antecedência (se for o caso)",
        _ => "Lote parelho (animais de peso parecido)",
    };
}
