using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A aba Gastos: o mês ("2026-11"; sem ele, o de agora) e o lote destacado.</summary>
public sealed record GastosQuery(string? Mes, Guid? Lote) : IRequest<BaseResult<GastosDto>>;

/// <summary>Os gastos de todo mês, com o filtro (tipo pelo código do banco; situação "valendo", "parados", "excluidos") e a página.</summary>
public sealed record CustosFixosQuery(string? Categoria, string? Situacao, int? Pagina) : IRequest<BaseResult<CustosFixosDto>>;

/// <summary>Um custo fixo (nulo: o novo).</summary>
public sealed record CustoFixoQuery(long? Custo) : IRequest<BaseResult<CustoFixoFormDto>>;

/// <summary>As despesas, com o filtro (tipo; lote ou "fazenda"; mês "2026-11"; excluídas) e a página.</summary>
public sealed record DespesasQuery(string? Categoria, string? Lote, string? Mes, bool Excluidas, int? Pagina) : IRequest<BaseResult<DespesasDto>>;

/// <summary>Uma despesa (nula: a nova, com o que vem de outra tela: lote, engorda, tipo, descrição, estrutura comprada, obra).</summary>
public sealed record DespesaQuery(long? Despesa, Guid? Lote, Guid? Engorda, string? Categoria, string? Descricao, long? Estrutura, long? Obra)
    : IRequest<BaseResult<DespesaFormDto>>;

/// <summary>A ida à fazenda (nula: a nova).</summary>
public sealed record DeslocamentoQuery(long? Despesa) : IRequest<BaseResult<DeslocamentoFormDto>>;

/// <summary>Os caminhos salvos da ida à fazenda.</summary>
public sealed record CaminhosQuery : IRequest<BaseResult<CaminhosDto>>;

/// <summary>O relatório financeiro do ano (sem ele, ou sem gasto nele, o de agora).</summary>
public sealed record RelatorioFinanceiroQuery(int? Ano) : IRequest<BaseResult<RelatorioFinanceiroDto>>;

/// <summary>A planilha do relatório financeiro do ano (ponto e vírgula, vírgula decimal, UTF-8 com BOM).</summary>
public sealed record PlanilhaFinanceiraQuery(int? Ano) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>O relatório financeiro do ano em PDF, com a marca do Rebrota (para guardar, imprimir ou mandar).</summary>
public sealed record PdfFinanceiroQuery(int? Ano) : IRequest<BaseResult<ArquivoDto>>;
