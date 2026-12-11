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
    DateOnly Hoje);
