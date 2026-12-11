namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>A chuva do pluviômetro: os milímetros (como digitados) e o dia.</summary>
public sealed record ChuvaRequest(string? Mm, DateOnly? Data);
