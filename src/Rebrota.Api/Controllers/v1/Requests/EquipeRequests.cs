using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Pessoa para a equipe: o nome (só quando ainda não tem acesso), o celular com DDD ou e-mail e o papel.</summary>
public sealed record MembroRequest(string? Nome, string? Login, PapelEquipe? Papel);
