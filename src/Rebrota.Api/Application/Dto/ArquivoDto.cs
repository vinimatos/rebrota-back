namespace Rebrota.Api.Application.Dto;

/// <summary>Um arquivo para baixar (foto do retorno, do capim): sai como o próprio arquivo, não no envelope JSON.</summary>
public sealed record ArquivoDto(byte[] Conteudo, string Tipo, string? Nome = null);
