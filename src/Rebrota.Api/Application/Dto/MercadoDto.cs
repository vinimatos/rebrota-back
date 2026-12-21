using System.Text.Json.Nodes;
using Rebrota.Api.Application.Servicos;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma linha do resumo do mercado e para onde ela leva (o bloco da bolsa, a conta do lote ou os lotes).</summary>
public sealed record LinhaDoMercadoDto(LinhaDoResumo Linha, string Link);

/// <summary>O que o cartão de cada lote de corte traz além da conta: quando vender, o preço da bolsa no mês da venda e o comparador.</summary>
public sealed record LoteNoMercadoDto(Guid LoteId, string? Venda, string? NaBolsa, string? LinkComparar);

/// <summary>Os avisos do mercado da pessoa: se recebe (e desde quando), a frase da caixa e o intervalo entre avisos.</summary>
public sealed record AvisosDoMercadoDto(bool Recebendo, DateOnly? Desde, string Texto, int DiasEntreAvisos);

/// <summary>Um mês de entrega na bolsa, com o nome do mês e os preços em reais redondos.</summary>
public sealed record MesDaBolsaDto(MesNaBolsa Mes, string MesTexto, string Preco, string? NaRegiao);

/// <summary>O boi na bolsa: os próximos meses de entrega, quanto a região costuma ficar dela, a fonte e o aviso de pregão velho.</summary>
public sealed record BolsaDto(DateOnly Pregao, IReadOnlyList<MesDaBolsaDto> Meses, bool ComRegiao, string? Regiao, string Fonte, string? Velho);

/// <summary>Um mês do histórico da praça: o nome e a média (ou "sem cotação no mês").</summary>
public sealed record MesDoPrecoDto(MesDoPreco Mes, string MesTexto, string Preco);

/// <summary>Como o preço andou em 12 meses: o gráfico (rótulos e preços; nulo com menos de dois meses), a frase do ano e os meses (o mais novo primeiro).</summary>
public sealed record HistoricoDoPrecoDto(JsonObject? Grafico, string? GraficoRotulo, string Ano, IReadOnlyList<MesDoPrecoDto> Meses);

/// <summary>Um ano da média do estado: o ano ("2027 (até março)" quando não fechou) e a média em reais redondos.</summary>
public sealed record AnoDoEstadoDto(MediaDoAno Ano, string AnoTexto, string Preco);

/// <summary>
/// Como a arroba andou em vários anos, pela média de cada mês no estado da fazenda: o título ("Média da Bahia desde 2017"),
/// o gráfico (um ponto por mês: rótulo, ano no eixo e preço), os meses em que ela costumou ficar mais alta e mais baixa
/// (nulo sem anos completos bastantes), os anos (o mais novo primeiro) e a fonte.
/// </summary>
public sealed record HistoricoDoEstadoDto(string Titulo, JsonObject Grafico, string GraficoRotulo, string? Epoca, IReadOnlyList<AnoDoEstadoDto> Anos,
    string Fonte);

/// <summary>Boi magro e boi gordo: a troca em palavras e de onde vêm os preços.</summary>
public sealed record TrocaDoMercadoDto(TrocaDoMagro Troca, string Linha, string Fonte);

/// <summary>Outra praça da região: onde e quando, o preço e o aviso de preço velho.</summary>
public sealed record OutraPracaDto(PracaComPreco Praca, string Onde, string Preco, string? Velho);

/// <summary>
/// O mercado do boi (tela de dinheiro): o cartão do preço, o resumo, os lotes de corte pela conta de hoje
/// (<see cref="Lotes"/>, a mesma da página do lote, e <see cref="DosLotes"/>), os avisos da pessoa (nulo: não pode pedir),
/// a bolsa, o histórico da praça, o de vários anos no estado (nulo: o estado não tem média de meses bastantes), o boi magro
/// e as outras praças. Só com o que está gravado.
/// </summary>
public sealed record MercadoDto(DateOnly Hoje, PrecoDoBoi Preco, IReadOnlyList<LinhaDoMercadoDto> Resumo, GadoQueDa? Lotes, string? SemCompra,
    IReadOnlyList<LoteNoMercadoDto> DosLotes, AvisosDoMercadoDto? Avisos, BolsaDto? Bolsa, HistoricoDoPrecoDto Historico,
    HistoricoDoEstadoDto? HistoricoDoEstado, TrocaDoMercadoDto? Troca, IReadOnlyList<OutraPracaDto> OutrasPracas, string? Atribuicao, bool SoLeitura,
    string? EmNomeDe);
