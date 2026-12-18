using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Criar um acesso de qualquer perfil (inclusive administrador), com senha temporária.</summary>
public sealed record CriarAcessoPeloSuporteCommand(string? Nome, string? Login, Perfil? Perfil) : IRequest<BaseResult<SenhaTemporariaDto>>;

/// <summary>Gerar um código de convite para o "Criar meu acesso" (o código vem só nesta resposta).</summary>
public sealed record CriarConviteCommand(string? Para, string? Email, string? Dias, string? Usos) : IRequest<BaseResult<ConviteCriadoDto>>;

/// <summary>Revogar um convite: ninguém mais cria conta com ele (as contas já criadas continuam).</summary>
public sealed record RevogarConviteCommand(long Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Quantos convites o produtor e o administrador podem ter ao mesmo tempo (texto; em branco: sem limite).</summary>
public sealed record SalvarLimitesDeConviteCommand(string? Produtor, string? Admin) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A regra de convites de uma pessoa: o padrão do perfil, sem limite ou um número (texto) só dela.</summary>
public sealed record GravarRegraDeConvitesCommand(Guid Id, RegraDeConvites? Regra, string? Limite) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Desbloquear o acesso (zera as falhas seguidas). Vale também para si.</summary>
public sealed record DesbloquearAcessoCommand(Guid Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Gerar senha temporária (troca no próximo acesso).</summary>
public sealed record GerarSenhaTemporariaCommand(Guid Id) : IRequest<BaseResult<SenhaTemporariaDto>>;

/// <summary>Encerrar as sessões abertas em todos os aparelhos.</summary>
public sealed record EncerrarSessoesCommand(Guid Id) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Desativar ou reativar o acesso.</summary>
public sealed record AtivarAcessoPeloSuporteCommand(Guid Id, bool Ativo) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Mudar o perfil.</summary>
public sealed record MudarPerfilPeloSuporteCommand(Guid Id, Perfil? Perfil) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Pôr o acesso na equipe de uma fazenda, como gerente ou vaqueiro.</summary>
public sealed record EntrarNaEquipePeloSuporteCommand(Guid Id, Guid? FazendaId, PapelEquipe? Papel) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Mudar o papel na equipe de uma fazenda (o vínculo pelo id).</summary>
public sealed record MudarPapelPeloSuporteCommand(Guid Id, long AcessoId, PapelEquipe? Papel) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tirar da equipe de uma fazenda.</summary>
public sealed record TirarDaEquipePeloSuporteCommand(Guid Id, long AcessoId) : IRequest<BaseResult<AvisoDto>>;
