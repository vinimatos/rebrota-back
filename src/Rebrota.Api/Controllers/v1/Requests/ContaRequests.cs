namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Login e senha. <c>Lembrar</c> ("Lembrar de mim neste aparelho", ligado se não vier): desligado, o cookie de
/// renovação do front web some ao fechar o navegador. <c>TokenAparelho</c>: o do aparelho lembrado (app nativo; o front
/// web manda no cookie).</summary>
public sealed record EntrarRequest(string? Login, string? Senha, bool? Lembrar = null, string? TokenAparelho = null);

/// <summary>
/// A etapa do código: o token da etapa (de <c>/auth/entrar</c>), o código e as escolhas. <c>SemCodigo</c>: entrar sem o
/// código (só com o e-mail ainda não confirmado). <c>LembrarAparelho</c>: não pedir o código neste aparelho pelos
/// próximos dias. <c>Lembrar</c>: como no entrar.
/// </summary>
public sealed record VerificarRequest(string? TokenVerificacao, string? Codigo, bool? SemCodigo = null, bool? LembrarAparelho = null,
    bool? Lembrar = null);

/// <summary>O token da etapa do código, para mandar outro código.</summary>
public sealed record ReenviarCodigoRequest(string? TokenVerificacao);

/// <summary>O e-mail novo da conta (vazio: tirar o e-mail) e a senha atual.</summary>
public sealed record TrocarEmailRequest(string? Email, string? Senha);

/// <summary>O token de renovação (app nativo). Vazio: vale o do cookie (front web).</summary>
public sealed record TokenRenovacaoRequest(string? TokenRenovacao);

public sealed record TrocarSenhaRequest(string? Atual, string? Nova, string? Confirmacao);

/// <summary>As preferências: avisos do app e o que cria (códigos do banco). O tema escuro fica no aparelho (front).</summary>
public sealed record SalvarPreferenciasRequest(bool Notificacoes, IReadOnlyList<string>? Cria);

/// <summary>A versão do termo que a pessoa leu e aceitou.</summary>
public sealed record AceitarTermoRequest(string? Versao);

/// <summary>O que a pessoa cria (códigos do banco, os mesmos das preferências).</summary>
public sealed record ResponderCriaRequest(IReadOnlyList<string>? Cria);
