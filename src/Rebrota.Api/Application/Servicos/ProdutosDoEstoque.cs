using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O produto do estoque no endereço e nas escolhas do front: "racao|Boi Forte" (o tipo como o banco grava e o nome).
/// Compara-se pela <see cref="ProdutoRacao.Chave"/>, sem diferença de maiúscula ou espaço.
/// </summary>
public static class ProdutosDoEstoque
{
    public static string Valor(ProdutoRacao p) => $"{p.Tipo.Banco()}|{p.Nome?.Trim()}";

    /// <summary>O contrário de <see cref="Valor"/> (nulo se não é um produto).</summary>
    public static ProdutoRacao? Ler(string? valor)
    {
        var partes = (valor ?? "").Split('|', 2);
        return partes.Length == 2 && Enum.GetValues<TipoSuplemento>().Cast<TipoSuplemento?>().FirstOrDefault(t => t!.Value.Banco() == partes[0]) is { } tipo
            ? new ProdutoRacao(tipo, string.IsNullOrWhiteSpace(partes[1]) ? null : partes[1])
            : null;
    }

    /// <summary>O produto da lista que bate com o valor (nulo: não está na lista).</summary>
    public static ProdutoRacao? Escolher(IEnumerable<ProdutoRacao> lista, string? valor) =>
        Ler(valor) is { } pedido ? lista.FirstOrDefault(p => p.Chave == pedido.Chave) : null;

    /// <summary>"Ver lançamentos" de um produto.</summary>
    public static string Link(Guid fazendaId, ProdutoRacao p) => $"/fazenda/{fazendaId}/estoque?produto={Uri.EscapeDataString(Valor(p))}#lancamentos";

    /// <summary>
    /// Quantidade com o sentido: "+ 30.000 kg" (compra), "+ 1.560 kg · 52 sacos de 30 kg" (compra em sacos), "− 250 kg"
    /// (saída), "1.200 kg contados".
    /// </summary>
    public static string Quantidade(MovimentoEstoque m) => m.Tipo switch
    {
        TipoMovimento.Compra when m.KgSaco is { } saco => $"+ {Numeros.Kg(m.Kg)} · {QuantidadeDaComida.Sacos(m.Kg / saco, saco, Frases.Padrao.Gado)}",
        TipoMovimento.Compra => $"+ {Numeros.Kg(m.Kg)}",
        TipoMovimento.Saida => $"− {Numeros.Kg(m.Kg)}",
        _ => $"{Numeros.Kg(m.Kg)} contados",
    };

    /// <summary>Valor para o campo: "30000" vira "30.000", "0,5" fica "0,5" (o mesmo jeito que o produtor digita).</summary>
    public static string Numero(decimal valor) => valor.ToString("#,##0.###", Numeros.PtBr);
}
