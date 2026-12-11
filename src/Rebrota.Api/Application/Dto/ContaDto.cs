namespace Rebrota.Api.Application.Dto;

/// <summary>Quem entrou. <see cref="Papeis"/>: Produtor, Admin, Tecnico, Credito e Suporte (o front decide o menu por eles).</summary>
public sealed record UsuarioDto(
    Guid Id,
    string Nome,
    string Login,
    IReadOnlyList<string> Papeis,
    bool TrocarSenha,
    bool TemaEscuro,
    bool Notificacoes);

/// <summary>
/// Resposta do login e da renovação. O <see cref="TokenAcesso"/> vai no cabeçalho <c>Authorization: Bearer</c>; o
/// <see cref="TokenRenovacao"/> fica guardado no aparelho (no app, no armazenamento seguro) e só vai para
/// <c>/auth/renovar</c> e <c>/auth/sair</c>. Cada renovação devolve um token de renovação novo: o antigo não vale mais.
/// </summary>
public sealed record SessaoDto(
    string TokenAcesso,
    DateTimeOffset AcessoExpiraEm,
    string TokenRenovacao,
    DateTimeOffset RenovacaoExpiraEm,
    UsuarioDto Usuario);
