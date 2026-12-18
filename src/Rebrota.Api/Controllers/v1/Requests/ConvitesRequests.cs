namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>O convite novo: o e-mail de quem recebe, o nome (opcional) e a fazenda em nome da qual vai.</summary>
public sealed record ConvidarRequest(string? Email, string? Nome, Guid? FazendaId);
