namespace Rebrota.Api.Application.Dto;

/// <summary>
/// A chave pública VAPID para o navegador inscrever o aparelho no aviso com o app fechado (<c>pushManager.subscribe</c>).
/// Nula: o servidor está sem as chaves, e o front não inscreve (o sino e o aviso com o app aberto seguem iguais).
/// </summary>
public sealed record ChaveDoPushDto(string? ChavePublica);
