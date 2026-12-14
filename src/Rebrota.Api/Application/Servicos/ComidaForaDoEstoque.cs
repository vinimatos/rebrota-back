using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// O aviso de um produto que o lote come e o estoque não tem (<see cref="ServicoEstoque.SemEstoque"/>): a frase e o que
/// fazer. Mesmo tipo com outro nome: ligar ("O que ele come" abre para corrigir, já com o produto do estoque escolhido).
/// Outro tipo com nome parecido: ver a compra, para corrigir o tipo. Nada parecido: registrar a compra, já preenchida.
/// </summary>
/// <param name="Acao">O texto do botão (nulo para quem só lê).</param>
public sealed record AvisoSemEstoqueDto(Guid LoteId, long? SuplementoId, string Frase, string? Acao, string? Link);

public static class ComidaForaDoEstoque
{
    public static AvisoSemEstoqueDto Aviso(ComidaSemEstoque comida, Guid fazendaId, bool soLeitura, FrasesEstoque t)
    {
        var produto = comida.Produto.NomeNaTela.ToLowerInvariant();
        var (frase, acao, link) = (comida.Parecidos.Count > 0 ? comida.Parecidos[0] : null) switch
        {
            { } mesmoTipo when mesmoTipo.Tipo == comida.Produto.Tipo => (
                Frases.Preencher(t.SemEstoqueOutroNome, ("produto", produto), ("parecido", mesmoTipo.NomeNaTela)),
                Frases.Preencher(t.SemEstoqueLigar, ("parecido", mesmoTipo.NomeNaTela)),
                comida.SuplementoId is { } id
                    ? $"/lote/{comida.LoteId}/racao?corrigir={id}&produto={Uri.EscapeDataString(mesmoTipo.Nome?.Trim() ?? "")}"
                    : $"/lote/{comida.LoteId}#come"),
            { } outroTipo => (
                Frases.Preencher(t.SemEstoqueOutroTipo, ("produto", produto), ("parecido", outroTipo.NomeNaTela),
                    ("tipo", outroTipo.Tipo.Nome().ToLowerInvariant())),
                t.SemEstoqueVerCompra,
                ProdutosDoEstoque.Link(fazendaId, outroTipo)),
            null => (
                Frases.Preencher(t.SemEstoque, ("produto", produto)),
                t.SemEstoqueRegistrar,
                $"/fazenda/{fazendaId}/estoque/compra?tipoProduto={comida.Produto.Tipo}"
                + (comida.Produto.Nome is { } nome ? $"&nome={Uri.EscapeDataString(nome.Trim())}" : "")),
        };
        return new(comida.LoteId, comida.SuplementoId, Datas.Maiuscula(frase), soLeitura ? null : acao, soLeitura ? null : link);
    }
}
