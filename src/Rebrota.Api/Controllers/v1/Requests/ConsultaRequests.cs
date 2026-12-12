namespace Rebrota.Api.Controllers.v1.Requests;

/// <summary>Consultar pelo número do CAR; <c>deNovo</c> não reaproveita a consulta das últimas horas.</summary>
public sealed record ConsultarCarRequest(string? Numero, bool DeNovo);

/// <summary>O ponto marcado na fazenda: latitude e longitude com ponto decimal, precisão em metros, hora do GPS (milissegundos), nota e o envio.</summary>
public sealed record MarcarPontoRequest(string? Lat, string? Lon, string? Precisao, string? MarcadoEm, string? Nota, Guid Envio);

/// <summary>O CAR escolhido entre os achados em volta do ponto.</summary>
public sealed record EscolherCarRequest(string? Codigo);

/// <summary>Para quem vai: o celular do produtor ou uma fazenda da equipe (<c>fazendaId</c>); <c>envio</c>: o reenvio não grava duas vezes.</summary>
public sealed record EnviarRelatorioRequest(string? Celular, Guid? FazendaId, Guid? Envio);

/// <summary>A anotação da visita (formulário com a foto opcional).</summary>
public sealed class AnotarVisitaRequest
{
    public string? Texto { get; init; }
    public Guid? Envio { get; init; }
    public IFormFile? Foto { get; init; }
}

/// <summary>Pedir de novo: o código do envio.</summary>
public sealed record PedirDeNovoRequest(Guid? Envio);
