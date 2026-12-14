using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>
/// Cadastra o lote com as quatro respostas (nome, categoria, quantos, onde e peso; o leite para a categoria que pode
/// dar leite). <c>DaCalculadora</c>: veio do "É uma boa compra?", e falta conferir a compra na conta do lote.
/// </summary>
public sealed record CadastrarLoteCommand(string? Nome, string? Categoria, string? Quantidade, string? Local, string? Peso, string? Finalidade,
    bool DaCalculadora) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Edita o nome, a categoria, a quantidade e a finalidade do lote (cada mudança vai para o histórico).</summary>
public sealed record EditarLoteCommand(Guid LoteId, string? Nome, string? Categoria, string? Quantidade, string? Finalidade)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Encerra o lote (vendido, abatido...): sai da lista e das contas, o histórico fica.</summary>
public sealed record EncerrarLoteCommand(Guid LoteId, string? Motivo, DateOnly? Data) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Suporte: apaga o lote e tudo o que foi lançado nele, sem volta (confirma digitando o nome).</summary>
public sealed record ApagarLoteDeVezCommand(Guid LoteId, string? Confirmacao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Muda o lote de lugar (área, curral ou "nao-sei") a partir de um dia. <c>Envio</c>: o reenvio não muda de novo.</summary>
public sealed record MudarLoteCommand(Guid LoteId, string? Local, DateOnly? Data, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Registra (ou corrige, com <c>Corrigir</c>) uma pesagem: dia, peso médio e quantos foram pesados.</summary>
public sealed record RegistrarPesagemCommand(Guid LoteId, DateOnly? Data, string? Peso, string? Animais, Guid? Envio, long? Corrigir)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Apaga a pesagem lançada por engano (fica guardada como anulada e sai das contas).</summary>
public sealed record ApagarPesagemCommand(Guid LoteId, long PesagemId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Apaga a nota do corpo lançada por engano.</summary>
public sealed record ApagarEscoreCommand(Guid LoteId, long EscoreId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Apaga o que o lote come, lançado por engano.</summary>
public sealed record ApagarComidaCommand(Guid LoteId, long SuplementoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Parou de dar": encerra o registro do que o lote come no dia em que parou (sem <c>Data</c>, hoje).</summary>
public sealed record PararComidaCommand(Guid LoteId, long SuplementoId, DateOnly? Data) : IRequest<BaseResult<AvisoDto>>;
