namespace Rebrota.Core.Dominio;

/// <summary>
/// Para que é o lote: corte (peso, ganho, arroba) ou leite (o lote é ordenhado). Gravada em minúsculas
/// (<c>.Banco()</c>). Só a vaca, a cabra, a ovelha, o misto e os outros podem ser de leite (<see cref="RotulosLeite.PodeDarLeite"/>).
/// </summary>
public enum FinalidadeLote { Corte, Leite }

/// <summary>O leite de um dia do lote: litros somando as ordenhas e quantos animais foram ordenhados.</summary>
public sealed record ProducaoLeite(long Id, Guid LoteId, DateOnly Data, decimal Litros, int Animais)
{
    /// <summary>Litros por animal ordenhado no dia.</summary>
    public decimal PorAnimal => Litros / Animais;
}

/// <summary>O leite do dia como foi lançado, com quem lançou, corrigiu ou excluiu.</summary>
public sealed record ProducaoLancada(ProducaoLeite Producao, Rastro Rastro);

/// <summary>Uma venda do leite: o dia em que recebeu, os litros entregues, o valor recebido e para quem vendeu.</summary>
public sealed record VendaLeite(long Id, DateOnly Data, decimal Litros, decimal Valor, string? Comprador)
{
    public decimal PrecoLitro => Valor / Litros;

    public string NomeNaTela => string.IsNullOrWhiteSpace(Comprador) ? "Venda do leite" : $"Leite para {Comprador.Trim()}";
}

/// <summary>A venda do leite como foi lançada, com quem lançou, corrigiu ou excluiu.</summary>
public sealed record VendaLeiteLancada(VendaLeite Venda, Rastro Rastro);

/// <summary>
/// Números do leite que o responsável pode ajustar (seção <c>Leite</c> do appsettings). São referências para as contas,
/// não recomendação: o profissional que acompanha a fazenda confere e ajusta.
/// </summary>
public sealed class ConfiguracaoLeite
{
    /// <summary>Mais leite que isso por animal num dia é engano de digitação (vaca de leite muito boa passa pouco de 40).</summary>
    public decimal MaximoPorVacaDia { get; init; } = 60m;

    /// <summary>O mesmo para cabra e ovelha (a cabra de leite boa dá de 2 a 4 litros).</summary>
    public decimal MaximoPorCabraDia { get; init; } = 10m;

    /// <summary>Queda do leite, de uma semana para a outra, que vai para "O que merece sua atenção?" (em %).</summary>
    public decimal QuedaDeAtencaoPct { get; init; } = 15m;
}

public static class RotulosLeite
{
    public static string Nome(this FinalidadeLote finalidade) => finalidade == FinalidadeLote.Leite ? "Leite" : "Carne ou cria";

    /// <summary>A categoria que pode ser ordenhada: vaca, cabra, ovelha, misto e outros.</summary>
    public static bool PodeDarLeite(this CategoriaLote categoria) =>
        categoria is CategoriaLote.Vaca or CategoriaLote.Cabra or CategoriaLote.Ovelha or CategoriaLote.Misto or CategoriaLote.Outro;

    /// <summary>A finalidade que vale para a categoria (bezerro, boi, touro... são sempre de corte).</summary>
    public static FinalidadeLote Ajustar(this FinalidadeLote finalidade, CategoriaLote categoria) =>
        categoria.PodeDarLeite() ? finalidade : FinalidadeLote.Corte;

    public static bool TentarLer(string? texto, out FinalidadeLote finalidade)
    {
        finalidade = default;
        return !string.IsNullOrWhiteSpace(texto) && Enum.GetNames<FinalidadeLote>().Any(n => n.Equals(texto.Trim(), StringComparison.OrdinalIgnoreCase))
            && Enum.TryParse(texto.Trim(), ignoreCase: true, out finalidade);
    }

    /// <summary>"12,5 litros", "1 litro".</summary>
    public static string Litros(decimal litros) =>
        Math.Round(litros, 1, MidpointRounding.AwayFromZero) == 1 ? "1 litro" : $"{Numeros.UmaCasa(Math.Round(litros, 1, MidpointRounding.AwayFromZero))} litros";
}
