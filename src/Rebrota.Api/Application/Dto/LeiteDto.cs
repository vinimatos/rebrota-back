using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// O leite do dia de um lote de leite: o que vem preenchido (novo: hoje e os animais do último lançamento; correção: o
/// lançamento e a versão), o lançamento aberto e o rastro dele, se só consulta (excluído ou sem gravar) e os últimos.
/// </summary>
public sealed record LeiteDoLoteDto(string Lote, int Quantidade, DateOnly Hoje, DateOnly Data, string? Litros, string Animais, DateTimeOffset? Versao,
    ProducaoLancada? Atual, bool SoConsulta, IReadOnlyList<AlteracaoDto> Historico, IReadOnlyList<ProducaoLancada> Ultimos,
    CategoriaLote Categoria, bool SoLeitura, string? EmNomeDe);

/// <summary>
/// Uma venda do leite: o título, o que vem preenchido (nova: hoje e o comprador da última venda; correção: a venda e a
/// versão), se só consulta (excluída) e o rastro.
/// </summary>
public sealed record VendaLeiteDto(string Titulo, DateOnly Hoje, DateOnly Data, string? Litros, string? Valor, string? Comprador, DateTimeOffset? Versao,
    VendaLeiteLancada? Atual, bool SoConsulta, IReadOnlyList<AlteracaoDto> Historico, string Fazenda, bool SoLeitura, string? EmNomeDe);

/// <summary>Um lote de leite com quanto está dando (a semana, a anterior, a média por animal).</summary>
public sealed record LoteDoLeiteDto(LoteDeLeite Lote, ResumoLeite Resumo);

/// <summary>
/// O leite da fazenda: os lotes, quanto a fazenda dá por dia, o preço do litro das vendas, o mês a mês (lançado, vendido,
/// recebido), as vendas e o histórico de correções (até 30).
/// </summary>
public sealed record VendasLeiteDto(IReadOnlyList<LoteDoLeiteDto> Lotes, decimal? LitrosDia, decimal? PrecoLitro, IReadOnlyList<MesDoLeite> Meses,
    IReadOnlyList<VendaLeiteLancada> Vendas, IReadOnlyList<AlteracaoDto> Alteracoes, DateOnly Hoje, string Fazenda, bool SoLeitura, string? EmNomeDe);
