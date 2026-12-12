using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Nova fazenda (o KML vem depois): nome, município, UF, o dono e a área da planta do técnico em tarefas (vazia usa a do desenho).</summary>
public sealed record CriarFazendaNaAdminCommand(string? Nome, string? Municipio, string? Uf, Guid? DonoId, string? Tarefas) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Nova fazenda pelo número do CAR, para o produtor escolhido: já conferida (é o administrador quem cria).</summary>
public sealed record CriarFazendaPeloCarNaAdminCommand(string? Numero, string? Nome, Guid? DonoId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Novo acesso com senha temporária (troca no primeiro acesso).</summary>
public sealed record CriarAcessoCommand(string? Nome, string? Login, Perfil? Perfil, string? Senha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Redefinir a senha de um acesso (troca no próximo acesso; as sessões abertas se encerram).</summary>
public sealed record RedefinirSenhaCommand(Guid UsuarioId, string? Senha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Trocar o perfil de um acesso (as sessões abertas se encerram).</summary>
public sealed record TrocarPerfilCommand(Guid UsuarioId, Perfil? Perfil) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Aprovar ou recusar um pedido de acesso.</summary>
public sealed record DecidirAcessoCommand(Guid UsuarioId, bool Aprovar) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Desativar ou reativar um acesso.</summary>
public sealed record AtivarAcessoCommand(Guid UsuarioId, bool Ativo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Processar agora": grava um pedido na fila do job.</summary>
public sealed record PedirProcessamentoCommand : IRequest<BaseResult<AvisoDto>>;
