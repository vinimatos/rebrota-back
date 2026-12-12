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

/// <summary>Uma área: nome, tipo, ativa, reserva legal e a área da planta em tarefas, como digitada.</summary>
public sealed record AlterarAreaNaAdminRequest(string? Nome, TipoArea? Tipo, bool Ativa, bool ReservaLegal, string? Tarefas);

/// <summary>Quem entra na equipe (um acesso de produtor já criado) e o papel.</summary>
public sealed record PorNaEquipeRequest(Guid? UsuarioId, PapelEquipe? Papel);

/// <summary>A correção de um alimento do catálogo (os números como digitados, com vírgula).</summary>
public sealed record CorrigirAlimentoRequest(string? Nome, ClasseIngrediente? Classe, bool NaoUsual, string? Ms, string? Pb, string? Ndt, string? Fdn,
    string? Ee, string? Fonte, bool AValidar);
