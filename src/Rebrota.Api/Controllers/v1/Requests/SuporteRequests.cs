using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um acesso novo criado pelo suporte (sem senha: a temporária vem na resposta).</summary>
public sealed record CriarAcessoPeloSuporteRequest(string? Nome, string? Login, Perfil? Perfil);

/// <summary>A fazenda e o papel na equipe.</summary>
public sealed record EntrarNaEquipeRequest(Guid? FazendaId, PapelEquipe? Papel);

/// <summary>O papel novo na equipe.</summary>
public sealed record MudarPapelRequest(PapelEquipe? Papel);
