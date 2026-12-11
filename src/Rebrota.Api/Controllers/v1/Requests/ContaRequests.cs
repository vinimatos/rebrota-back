namespace Rebrota.Api.Controllers.v1.Requests;

public sealed record EntrarRequest(string? Login, string? Senha);

public sealed record TokenRenovacaoRequest(string? TokenRenovacao);

public sealed record TrocarSenhaRequest(string? Atual, string? Nova, string? Confirmacao);
