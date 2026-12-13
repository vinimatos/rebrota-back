namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Login e senha. <c>Lembrar</c> ("Lembrar de mim neste aparelho", ligado se não vier): desligado, o cookie de
/// renovação do front web some ao fechar o navegador.</summary>
public sealed record EntrarRequest(string? Login, string? Senha, bool? Lembrar = null);

/// <summary>O token de renovação (app nativo). Vazio: vale o do cookie (front web).</summary>
public sealed record TokenRenovacaoRequest(string? TokenRenovacao);

public sealed record TrocarSenhaRequest(string? Atual, string? Nova, string? Confirmacao);

/// <summary>As preferências: tema escuro, avisos do app e o que cria (códigos do banco).</summary>
public sealed record SalvarPreferenciasRequest(bool TemaEscuro, bool Notificacoes, IReadOnlyList<string>? Cria);

/// <summary>A versão do termo que a pessoa leu e aceitou.</summary>
public sealed record AceitarTermoRequest(string? Versao);

/// <summary>O que a pessoa cria (códigos do banco, os mesmos das preferências).</summary>
public sealed record ResponderCriaRequest(IReadOnlyList<string>? Cria);
