namespace Rebrota.Core.Dominio;

/// <summary>As modalidades do documento: terminação e engorda de seca (preso no curral) e semiconfinamento e manutenção (pasto + cocho).</summary>
public enum ModalidadeCiclo { Terminacao, Seca, Semiconfinamento, Manutencao }

/// <summary>Planejado (só no papel), em andamento (o lote está no curral) e encerrado (vendido).</summary>
public enum StatusCiclo { Planejado, Andamento, Encerrado }

/// <summary>As fases da dieta: recepção (só volumoso), as três da adaptação e a terminação (a dieta final).</summary>
public enum FaseDieta { Recepcao, Adaptacao1, Adaptacao2, Adaptacao3, Terminacao }

/// <summary>A parte de um alimento da fazenda numa fase da dieta (% da matéria seca).</summary>
public sealed record ItemDaFase(long IngredienteId, decimal PctMs);

/// <summary>Uma fase da dieta do ciclo: quantos dias (nulo na terminação, que vai até a saída) e os alimentos.</summary>
public sealed record FaseDoCiclo(FaseDieta Fase, int? Dias, IReadOnlyList<ItemDaFase> Itens);

/// <summary>
/// O que se planeja numa engorda: o lote (opcional; dá cabeças e peso), o curral, a modalidade, a categoria de venda (o
/// preço da arroba), as cabeças, o peso e o dia de entrada, o ganho planejado (média do ciclo inteiro) e o objetivo:
/// peso-alvo ou dia de saída, um dos dois. Consumo, reposição e diária são opcionais: sem eles valem o parâmetro, a
/// cotação do boi magro e a conta da dieta. Praça nula: a cotação mais nova de qualquer praça.
/// </summary>
public sealed record DadosCiclo(
    string Nome,
    Guid? LoteId,
    Guid? CurralId,
    ModalidadeCiclo Modalidade,
    CategoriaCotacao CategoriaVenda,
    int Cabecas,
    decimal PesoEntradaKg,
    DateOnly DataEntrada,
    decimal GmdKg,
    decimal? PesoAlvoKg,
    DateOnly? DataSaida,
    decimal? ConsumoPctPv,
    decimal? ReposicaoReais,
    decimal? DiariaReais,
    string? Praca);

/// <summary>Uma engorda gravada, com as fases da dieta e a versão (para a correção não passar por cima de outra).</summary>
public sealed record CicloConfinamento(Guid Id, Guid FazendaId, DadosCiclo Dados, StatusCiclo Status, string? LoteNome, string? CurralNome,
    IReadOnlyList<FaseDoCiclo> Fases, DateTimeOffset Versao)
{
    public string Nome => Dados.Nome;
    public FaseDoCiclo? Terminacao => Fases.FirstOrDefault(f => f.Fase == FaseDieta.Terminacao);
    /// <summary>O que já foi feito na entrada do lote (checklist do protocolo de entrada).</summary>
    public IReadOnlyList<ItemEntrada> EntradaFeito { get; init; } = [];
    /// <summary>O dia em que a engorda acabou (o lote saiu: vendido, morreram ou encerrado); nulo enquanto não acabou.</summary>
    public DateOnly? EncerradoEm { get; init; }
}

/// <summary>Como acabou o cadastro ou a correção de uma engorda.</summary>
public enum ResultadoCiclo { Gravado, Repetido, NomeEmUso, NaoEncontrado, AlteradoPorOutro, NaoPlanejado }

public static class RotulosCiclo
{
    public static string Nome(this ModalidadeCiclo modalidade) => modalidade switch
    {
        ModalidadeCiclo.Terminacao => "Confinamento de terminação",
        ModalidadeCiclo.Seca => "Engorda de seca",
        ModalidadeCiclo.Semiconfinamento => "Semiconfinamento (pasto e cocho)",
        _ => "Manutenção na seca",
    };

    /// <summary>Terminação e seca: o gado preso, tudo no cocho. Semiconfinamento e manutenção: o cocho completa o pasto.</summary>
    public static bool Preso(this ModalidadeCiclo modalidade) => modalidade is ModalidadeCiclo.Terminacao or ModalidadeCiclo.Seca;

    public static string Nome(this FaseDieta fase) => fase switch
    {
        FaseDieta.Recepcao => "Recepção",
        FaseDieta.Adaptacao1 => "Adaptação 1",
        FaseDieta.Adaptacao2 => "Adaptação 2",
        FaseDieta.Adaptacao3 => "Adaptação 3",
        _ => "Dieta final",
    };

    public static string Nome(this StatusCiclo status) => status switch
    {
        StatusCiclo.Planejado => "Planejada",
        StatusCiclo.Andamento => "Em andamento",
        _ => "Encerrada",
    };
}
