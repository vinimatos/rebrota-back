using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Vender animais do lote: o que vem preenchido (o lote todo, ou quantos vieram do simulador; o peso das pesagens; o
/// preço do simulador ou o da praça mais perto, com o aviso de trocar pelo que pagaram), as praças, a carência em aberto
/// hoje (só grava com a confirmação de que não vão para o abate) e a engorda que vender todos encerra.
/// </summary>
public sealed record VendaDto(string Lote, int Quantidade, DateOnly Hoje, decimal KgPorArroba, string Animais, string? Peso, string? PrecoArroba,
    string? SugeridoTexto, PrecosNasPracas? Pracas, EventoSaude? Carencia, string? CarenciaTexto, string? EngordaTexto, string DescricaoSemSinal);

/// <summary>Uma venda no histórico: o preço por arroba (o informado ou o que sai do valor e do peso; nulo sem os dois) e por cabeça.</summary>
public sealed record VendaNaListaDto(long Id, Guid LoteId, string LoteNome, DateOnly Data, int Animais, decimal? PorArroba, decimal PorCabeca, decimal Valor,
    string? Comprador, bool EncerrouLote);

/// <summary>A margem de um lote vendido, com o que está lançado no app (o valor pago pelos animais não entra).</summary>
public sealed record MargemNaListaDto(Guid LoteId, string Lote, decimal Margem, decimal Receita, decimal Racao, decimal Despesas, decimal Saude, decimal Fixos,
    bool FaltaPrecoDaRacao);

/// <summary>Vendas e margem: as margens por lote e os preços recebidos (mais nova primeiro), com as notas da conta.</summary>
public sealed record VendasDto(IReadOnlyList<MargemNaListaDto> Margens, IReadOnlyList<VendaNaListaDto> Vendas, string NotaDaMargem, string? NotaSemPreco,
    DateOnly Hoje, string Fazenda, bool SoLeitura, string? EmNomeDe);

/// <summary>
/// Vender (a venda combinada com o comprador): o lote, o peso médio da última pesagem do lote e o ganho por dia (para a
/// simulação de uma venda mais à frente), os animais com brinco, quando houver (o último peso que vale, o dia, como foi
/// medido e se o peso é velho), quantos não têm brinco, os números de partida (do confinamento da fazenda) e os preços da
/// região. <c>DescricaoSemSinal</c>: como a venda aparece na fila do celular.
/// </summary>
public sealed record VendaPorAnimalDto(string Lote, int Quantidade, DateOnly Hoje, IReadOnlyList<AnimalParaVendaDto> Animais, int SemBrinco,
    PadroesDaVendaDto Padroes, string? SugeridoTexto, string? CarenciaTexto, string? EngordaTexto, string? PesoMedio, DateOnly? PesadoEm,
    decimal? GanhoKgDia, PrecosNasPracas? Pracas, string DescricaoSemSinal);

/// <summary>Um animal do lote para a venda. <c>PesoVelho</c>: a pesagem tem mais de 30 dias.</summary>
public sealed record AnimalParaVendaDto(Guid Id, string Brinco, decimal? PesoKg, DateOnly? PesadoEm, string? Metodo, bool PesoVelho);

/// <summary>Os números com que a tela abre (como texto, do jeito que a pessoa digita).</summary>
public sealed record PadroesDaVendaDto(string Forma, string? Preco, string Rendimento, string Funrural, string Comissao, int MaximoParcelas,
    int IntervaloParcelasDias);

/// <summary>
/// A conta da venda: os erros por campo (vazio: tudo certo) e, sem erro, a conta. <c>Simulacao</c>: com o dia depois de
/// hoje, a frase do peso projetado (a conta já sai com ele); nula na venda de hoje ou de um dia que passou.
/// </summary>
public sealed record ContaDaVendaDto(IReadOnlyDictionary<string, string> Erros, ResumoDaVendaDto? Conta, string? Simulacao = null);

/// <summary>A conta pronta: a resposta em palavras, as linhas (o bruto e cada desconto, com sinal), o líquido e as parcelas.</summary>
public sealed record ResumoDaVendaDto(string Resposta, int Animais, decimal PesoKg, decimal PesoMedioKg, decimal? Arrobas, decimal Bruto, decimal Liquido,
    decimal PorCabeca, IReadOnlyList<LinhaDaVendaDto> Linhas, IReadOnlyList<ParcelaDaVendaDto> Parcelas);

/// <summary>Uma linha da conta: o texto e o valor (negativo nos descontos).</summary>
public sealed record LinhaDaVendaDto(string Texto, decimal Valor);

public sealed record ParcelaDaVendaDto(int Numero, DateOnly Data, decimal Valor);
