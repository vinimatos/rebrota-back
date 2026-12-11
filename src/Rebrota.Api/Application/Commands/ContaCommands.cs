using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Entrar com login (celular ou e-mail) e senha.</summary>
public sealed record EntrarCommand(string? Login, string? Senha) : IRequest<BaseResult<SessaoDto>>;

/// <summary>Trocar o token de renovação por uma sessão nova (o app faz sozinho quando o token de acesso vence).</summary>
public sealed record RenovarSessaoCommand(string? TokenRenovacao) : IRequest<BaseResult<SessaoDto>>;

/// <summary>Sair neste aparelho: o token de renovação para de valer.</summary>
public sealed record SairCommand(string? TokenRenovacao) : IRequest<BaseResult<bool>>;

/// <summary>Trocar a própria senha. As sessões dos outros aparelhos terminam; este recebe uma sessão nova.</summary>
public sealed record TrocarSenhaCommand(string? Atual, string? Nova, string? Confirmacao) : IRequest<BaseResult<SessaoDto>>;
