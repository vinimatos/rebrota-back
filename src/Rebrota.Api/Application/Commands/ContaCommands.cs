using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;

namespace Rebrota.Api.Application.Commands;

/// <summary>Entrar com login (celular ou e-mail) e senha; <paramref name="TokenAparelho"/>: o do aparelho lembrado, se houver.</summary>
public sealed record EntrarCommand(string? Login, string? Senha, string? TokenAparelho = null) : IRequest<BaseResult<EntradaDto>>;

/// <summary>
/// A segunda etapa: o código do e-mail (ou "entrar sem o código", só com o e-mail ainda não confirmado).
/// <paramref name="LembrarAparelho"/>: não pedir o código neste aparelho pelos próximos dias.
/// </summary>
public sealed record VerificarEntradaCommand(string? TokenVerificacao, string? Codigo, bool SemCodigo, bool LembrarAparelho)
    : IRequest<BaseResult<EntradaDto>>;

/// <summary>Mandar outro código para a etapa em andamento.</summary>
public sealed record ReenviarCodigoCommand(string? TokenVerificacao) : IRequest<BaseResult<VerificacaoDto>>;

/// <summary>Trocar (ou tirar, com vazio) o e-mail da conta. Pede a senha atual.</summary>
public sealed record TrocarEmailCommand(string? Email, string? Senha) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Trocar o token de renovação por uma sessão nova (o app faz sozinho quando o token de acesso vence).</summary>
public sealed record RenovarSessaoCommand(string? TokenRenovacao) : IRequest<BaseResult<SessaoDto>>;

/// <summary>Sair neste aparelho: o token de renovação para de valer.</summary>
public sealed record SairCommand(string? TokenRenovacao) : IRequest<BaseResult<bool>>;

/// <summary>Trocar a própria senha. As sessões dos outros aparelhos terminam; este recebe uma sessão nova.</summary>
public sealed record TrocarSenhaCommand(string? Atual, string? Nova, string? Confirmacao) : IRequest<BaseResult<SessaoDto>>;

/// <summary>Salvar as preferências: tema escuro, avisos e o que cria (códigos do banco; os que não existem são ignorados).</summary>
public sealed record SalvarPreferenciasCommand(bool TemaEscuro, bool Notificacoes, IReadOnlyList<string>? Cria) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Li e aceito" o termo na versão mostrada (outra versão: 409, o termo mudou).</summary>
public sealed record AceitarTermoCommand(string? Versao) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A resposta de "O que você cria?" (códigos do banco; nenhum válido: erro no campo <c>cria</c>).</summary>
public sealed record ResponderCriaCommand(IReadOnlyList<string>? Cria) : IRequest<BaseResult<AvisoDto>>;
