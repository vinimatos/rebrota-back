namespace Rebrota.Core.Dominio;

/// <summary>Gravados em minúsculas (<c>.Banco()</c>): macho, femea.</summary>
public enum SexoAnimal { Macho, Femea }

/// <summary>Como o animal foi pesado: na balança, pela fita ou a olho. Só balança e fita entram na média do lote.</summary>
public enum MetodoPesagem { Balanca, Fita, Estimado }

/// <summary>Por que o animal saiu do cadastro.</summary>
public enum SaidaAnimal { Vendido, Morreu, Outro }

/// <summary>Um animal do lote, pelo brinco. Opcional: o lote continua sendo a unidade das contas.</summary>
public sealed record Animal(Guid Id, Guid FazendaId, Guid LoteId, string Brinco, SexoAnimal? Sexo, string? Raca, DateOnly? Nascimento,
    DateOnly? SaiuEm = null, SaidaAnimal? Saida = null)
{
    public bool Ativo => SaiuEm is null;
}

/// <summary>Uma pesagem do animal. <see cref="Corrigida"/>: outra pesagem a corrigiu (sai das contas, fica guardada).</summary>
public sealed record PesagemAnimal(long Id, Guid AnimalId, DateOnly Data, decimal PesoKg, MetodoPesagem Metodo, long? CorrigeId, bool Corrigida);

/// <summary>O animal na lista do lote, com a última pesagem que vale.</summary>
public sealed record AnimalNaLista(Animal Animal, PesagemAnimal? Ultima);

public static class RotulosAnimal
{
    public static string Nome(this SexoAnimal sexo) => sexo == SexoAnimal.Macho ? "Macho" : "Fêmea";

    public static string Nome(this MetodoPesagem metodo) => metodo switch
    {
        MetodoPesagem.Balanca => "Balança",
        MetodoPesagem.Fita => "Fita",
        _ => "A olho",
    };

    public static string Nome(this SaidaAnimal saida) => saida switch
    {
        SaidaAnimal.Vendido => "Vendido",
        SaidaAnimal.Morreu => "Morreu",
        _ => "Outro motivo",
    };
}
