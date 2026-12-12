using MediatR;
using Rebrota.Core.Dominio;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>A área técnica: as fazendas, os donos, as divisões esperando e as tentativas de cerca.</summary>
public sealed record FazendasDaAdminQuery : IRequest<BaseResult<FazendasDaAdminDto>>;

/// <summary>Os acessos e os pedidos de acesso.</summary>
public sealed record AcessosDaAdminQuery : IRequest<BaseResult<AcessosDaAdminDto>>;

/// <summary>As execuções do job do satélite (<paramref name="Pagina"/> começa em 1).</summary>
public sealed record ProcessamentosQuery(int Pagina) : IRequest<BaseResult<ProcessamentosDto>>;

/// <summary>A fazenda na área técnica.</summary>
public sealed record FazendaDaAdminQuery(Guid Id) : IRequest<BaseResult<FazendaDaAdminDto>>;

/// <summary>O KML das áreas para o <c>analisar_fazenda.py</c> (não sai enquanto a fazenda está "a conferir").</summary>
public sealed record ZonasKmlQuery(Guid Id) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>O gado de todas as fazendas numa tabela (lotes, locais, pesagens ou suplementos). Só o suporte.</summary>
public sealed record GadoDaAdminQuery(string? Tabela) : IRequest<BaseResult<GadoDaAdminDto>>;

/// <summary>A mesma tabela em CSV para planilha brasileira.</summary>
public sealed record GadoCsvQuery(string? Tabela) : IRequest<BaseResult<ArquivoDto>>;

/// <summary>O catálogo de alimentos do confinamento.</summary>
public sealed record AlimentosDaAdminQuery : IRequest<BaseResult<AlimentosDaAdminDto>>;

/// <summary>Os números de uma área (as leituras em páginas).</summary>
public sealed record AreaDaAdminQuery(Guid Id, int Pagina) : IRequest<BaseResult<AreaDaAdminDto>>;

/// <summary>Os parâmetros do confinamento.</summary>
public sealed record ConfinamentoDaAdminQuery : IRequest<BaseResult<ConfinamentoDaAdminDto>>;

/// <summary>Os parâmetros do pasto e do rebanho.</summary>
public sealed record PastoDaAdminQuery : IRequest<BaseResult<PastoDaAdminDto>>;

/// <summary>O catálogo de protocolos e orientações.</summary>
public sealed record ProtocolosDaAdminQuery : IRequest<BaseResult<ProtocolosDaAdminDto>>;

/// <summary>As notas do clima na região.</summary>
public sealed record ClimaDaAdminQuery : IRequest<BaseResult<ClimaDaAdminDto>>;

/// <summary>As cotações na área técnica. Com <see cref="Praca"/> (do "Lançar cotação" de uma praça sem atualização), o formulário vem preenchido.</summary>
public sealed record CotacoesDaAdminQuery(int Pagina, string? Praca, string? Uf) : IRequest<BaseResult<CotacoesDaAdminDto>>;

/// <summary>"Lançar o dia" de uma categoria.</summary>
public sealed record CotacoesDoDiaQuery(CategoriaCotacao? Categoria) : IRequest<BaseResult<CotacoesDoDiaDto>>;
