namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>
/// A inscrição do navegador, como <c>PushSubscription.toJSON()</c> dá: <c>endpoint</c> e as chaves <c>keys.p256dh</c> e
/// <c>keys.auth</c> (base64url), aqui sem o <c>keys</c> em volta.
/// </summary>
public sealed record RegistrarAparelhoRequest(string? Endpoint, string? P256dh, string? Auth);
