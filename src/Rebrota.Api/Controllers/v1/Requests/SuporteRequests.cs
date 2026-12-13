using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Um acesso novo criado pelo suporte (sem senha: a temporária vem na resposta).</summary>
public sealed record CriarAcessoPeloSuporteRequest(string? Nome, string? Login, Perfil? Perfil);

/// <summary>
/// Um convite novo para o "Criar meu acesso": para quem (anotação), o e-mail (opcional: só ele usa), por quantos dias
/// vale (texto, padrão 30) e quantas contas cria (texto, padrão 1; com e-mail, sempre 1).
/// </summary>
public sealed record CriarConviteRequest(string? Para, string? Email, string? Dias, string? Usos);

/// <summary>A fazenda e o papel na equipe.</summary>
public sealed record EntrarNaEquipeRequest(Guid? FazendaId, PapelEquipe? Papel);

/// <summary>O papel novo na equipe.</summary>
public sealed record MudarPapelRequest(PapelEquipe? Papel);
