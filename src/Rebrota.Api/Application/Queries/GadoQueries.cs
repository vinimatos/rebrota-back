using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Queries;

/// <summary>"Rebanho": os lotes da fazenda.</summary>
public sealed record RebanhoQuery : IRequest<BaseResult<RebanhoDto>>;

/// <summary>"Cadastrar lote": em que pergunta está, com as respostas que já vieram (nada é gravado).</summary>
public sealed record NovoLoteQuery(string? Nome, string? Categoria, string? Quantidade, bool NomeEnviado, bool QuantidadeEnviada, int? Para)
    : IRequest<BaseResult<NovoLoteDto>>;

/// <summary>A ficha do lote (também do encerrado, só para consulta).</summary>
public sealed record LoteDetalheQuery(Guid LoteId) : IRequest<BaseResult<LoteDetalheDto>>;

/// <summary>O que vem preenchido em "Editar lote".</summary>
public sealed record EditarLoteQuery(Guid LoteId) : IRequest<BaseResult<EditarLoteDto>>;

/// <summary>"Mudar de área": as áreas e os currais.</summary>
public sealed record MudarLoteQuery(Guid LoteId) : IRequest<BaseResult<MudarLoteDto>>;

/// <summary>A pesagem nova ou a correção de uma pesagem (<c>Corrigir</c>).</summary>
public sealed record PesagemQuery(Guid LoteId, long? Corrigir) : IRequest<BaseResult<PesagemDto>>;
