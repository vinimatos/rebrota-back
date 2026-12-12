using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Nova fazenda: nome, município, UF (duas letras), o dono e a área da planta em tarefas, como digitada ("329,5").</summary>
public sealed record CriarFazendaNaAdminRequest(string? Nome, string? Municipio, string? Uf, Guid? DonoId, string? Tarefas);

/// <summary>Nova fazenda pelo número do CAR: o número, o nome e o dono.</summary>
public sealed record CriarFazendaPeloCarNaAdminRequest(string? Numero, string? Nome, Guid? DonoId);

/// <summary>Novo acesso: nome, login (celular com DDD ou e-mail), perfil e a senha temporária.</summary>
public sealed record CriarAcessoRequest(string? Nome, string? Login, Perfil? Perfil, string? Senha);

/// <summary>A senha nova (temporária).</summary>
public sealed record RedefinirSenhaRequest(string? Senha);

/// <summary>O perfil novo.</summary>
public sealed record TrocarPerfilRequest(Perfil? Perfil);

/// <summary>Aprovar (verdadeiro) ou recusar o pedido.</summary>
public sealed record DecidirAcessoRequest(bool Aprovar);

/// <summary>Ativo (verdadeiro) ou desativado.</summary>
public sealed record AtivarAcessoRequest(bool Ativo);
