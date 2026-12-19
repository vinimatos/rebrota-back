using Rebrota.Api.Application.Servicos;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Um produto na escolha (filtro, saída, contagem, mínimo): o valor ("racao|Boi Forte") e o nome na tela.
/// <see cref="SaldoKg"/>: quanto deve ter pela conta, no lançamento novo de saída e de contagem.
/// </summary>
public sealed record ProdutoDoEstoqueDto(string Valor, string Nome, TipoSuplemento Tipo, decimal? SaldoKg = null);

/// <summary>Como está um produto, com o valor dele, o link dos lançamentos e o do mínimo (nulo para quem só lê).</summary>
public sealed record SituacaoDoProdutoDto(SituacaoEstoque Situacao, string Valor, string LinkLancamentos, string? LinkMinimo);

/// <summary>Um lançamento na lista: o tipo, o produto, a quantidade com o sentido ("+ 30.000 kg"), o valor, o dia, o rastro e o link da tela dele.</summary>
public sealed record MovimentoNaListaDto(TipoMovimento Tipo, string TipoNome, long Id, string Produto, string Quantidade, decimal Kg, decimal? Valor,
    MotivoSaida? Motivo, string? Descricao, DateOnly Data, Rastro Rastro, string Link);

/// <summary>O filtro aplicado (valor desconhecido no endereço: sem aquele filtro).</summary>
public sealed record FiltroEstoqueDto(string? Produto, TipoMovimento? Tipo, bool Excluidos, bool MaisAntigos, bool ComFiltro);

/// <summary>
/// Alimentação e estoque: a situação de cada produto, os produtos dos lançamentos (para o filtro), o filtro aplicado,
/// as somas dos filtrados que valem (comprado, quanto custou, saídas), a página dos lançamentos (20 por página), se há
/// algum lançamento, as últimas 30 correções, os lotes que comem algo que o estoque não desconta e os avisos por e-mail
/// da pessoa (nulo: o e-mail está desligado no servidor, a pessoa só consulta ou não é da fazenda).
/// </summary>
public sealed record EstoqueDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<SituacaoDoProdutoDto> Situacao, IReadOnlyList<ProdutoDoEstoqueDto> Produtos,
    FiltroEstoqueDto Filtro, decimal KgComprados, decimal ValorComprado, decimal KgSaidas, int Total, int Pagina, int TotalPaginas, bool TemLancamento,
    IReadOnlyList<MovimentoNaListaDto> Lancamentos, IReadOnlyList<AlteracaoDto> Alteracoes, IReadOnlyList<LoteSemEstoqueDto> SemEstoque,
    AvisosPorEmailDto? AvisosPorEmail);

/// <summary>Os avisos do estoque por e-mail da pessoa: se recebe e o e-mail da conta (nulo: não tem, e precisa cadastrar).</summary>
public sealed record AvisosPorEmailDto(bool Recebe, string? Email);

/// <summary>Um lote que come um produto que o estoque não desconta: o nome do lote, o link para o "O que ele come" dele e o aviso.</summary>
public sealed record LoteSemEstoqueDto(string Lote, string LinkDoLote, AvisoSemEstoqueDto Aviso);

/// <summary>Um motivo de saída com o texto.</summary>
public sealed record MotivoSaidaDto(MotivoSaida Motivo, string Nome);

/// <summary>Um tipo de produto (compra) com o texto.</summary>
public sealed record TipoProdutoDto(TipoSuplemento Tipo, string Nome);

/// <summary>
/// Um lançamento do estoque: o título, o que vem preenchido (novo: hoje, o produto pedido e, na compra vinda do simulador,
/// tipo, nome, kg e valor; correção: o lançamento e a versão), os produtos para a saída e a contagem, os tipos (compra),
/// os motivos (saída), se só consulta (excluído ou sem gravar), o rastro, para onde voltar e a descrição da fila sem sinal.
/// <c>Insumos</c> (compra): os nomes para sugerir no "Outro", os da fazenda primeiro e depois os mais comuns.
/// </summary>
public sealed record MovimentoEstoqueDto(TipoMovimento Tipo, string Titulo, DateOnly Hoje, TipoSuplemento? TipoProduto, string? Nome, string? Produto,
    string? Kg, string? Valor, MotivoSaida? Motivo, string? Descricao, DateOnly Data, DateTimeOffset? Versao, MovimentoNaListaDto? Atual, bool SoConsulta,
    IReadOnlyList<ProdutoDoEstoqueDto> Produtos, IReadOnlyList<TipoProdutoDto> Tipos, IReadOnlyList<MotivoSaidaDto> Motivos,
    IReadOnlyList<AlteracaoDto> Historico, string Voltar, string? DescricaoSemSinal, string? Sacos = null, string? KgSaco = null,
    DateOnly? VenceEm = null, IReadOnlyList<string>? Insumos = null);

/// <summary>O mínimo de um produto: o valor, o nome, o mínimo que vale (como o produtor digita) e a situação.</summary>
public sealed record MinimoDoProdutoDto(string Valor, string Nome, string? Kg, SituacaoEstoque Situacao);

/// <summary>O estoque mínimo de cada produto do estoque (o pedido vem primeiro; vazio: comece pela compra, <see cref="LinkCompra"/>).</summary>
public sealed record MinimoEstoqueDto(bool SoLeitura, IReadOnlyList<MinimoDoProdutoDto> Produtos, string? Escolhido, string Voltar, string LinkCompra);

/// <summary>Uma reserva no campo: o que resta (kg) e a descrição do corte na fila sem sinal.</summary>
public sealed record ReservaDto(ReservaNoCampo Reserva, string TipoNome, decimal RestaKg, string DescricaoCorte);

/// <summary>Palma e capineira no campo: as reservas, os pastos para escolher, hoje e a descrição da fila sem sinal.</summary>
public sealed record CampoDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<ReservaDto> Reservas, IReadOnlyList<LoteNaEscolhaDto> Areas,
    string DescricaoSemSinal);

/// <summary>Os números das calculadoras, como digitados ou sugeridos pelo que já está lançado.</summary>
public sealed record NumerosDasCalculadorasDto(string? SilagemTarefas, string? SilagemPorTarefa, string? SilagemPerdas, string? SilagemKgDia,
    string? PalmaKgAnimal, string? PalmaAnimais, string? PalmaDias, string? PalmaPorTarefa, string? ProduzirCusto, string? ProduzirToneladas,
    string? ComprarPrecoKg);

/// <summary>Comprar ou produzir: o preço por kg de cada um e a diferença (positiva: produzir sai mais barato).</summary>
public sealed record ComprarProduzirDto(decimal ProduzirKg, decimal ComprarKg, decimal DiferencaKg);

/// <summary>
/// As calculadoras de comida (nada é gravado): os números (o consumo de silagem, o rebanho e o último preço vêm
/// sugeridos), os resultados quando há o que calcular e as referências de consumo de palma das espécies do rebanho.
/// </summary>
public sealed record CalculadorasDto(NumerosDasCalculadorasDto Numeros, ResultadoSilagem? Silagem, ResultadoPalma? Palma, ComprarProduzirDto? ComprarProduzir,
    IReadOnlyList<SugestaoPalma> SugestoesPalma, string FontePalma, string SoPalma);
