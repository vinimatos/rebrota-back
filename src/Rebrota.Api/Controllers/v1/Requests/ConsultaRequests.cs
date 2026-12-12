namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Consultar pelo número do CAR; <c>deNovo</c> não reaproveita a consulta das últimas horas.</summary>
public sealed record ConsultarCarRequest(string? Numero, bool DeNovo);

/// <summary>O ponto marcado na fazenda: latitude e longitude com ponto decimal, precisão em metros, hora do GPS (milissegundos), nota e o envio.</summary>
public sealed record MarcarPontoRequest(string? Lat, string? Lon, string? Precisao, string? MarcadoEm, string? Nota, Guid Envio);

/// <summary>O CAR escolhido entre os achados em volta do ponto.</summary>
public sealed record EscolherCarRequest(string? Codigo);
