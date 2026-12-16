using Rebrota.Core.Dominio;

namespace Rebrota.Api.Controllers.v1.Requests;

public sealed record SalobraRequest(bool Salobra);

/// <summary>Represa nova. Números como a pessoa digitou ("2,5"); latitude e longitude do toque no mapa ou do GPS.</summary>
public sealed record NovaRepresaRequest(string? Nome, Guid? Pasto, string? Tamanho, string? Profundidade, int? Nivel, Guid? Envio,
    string? Latitude, string? Longitude, bool SemPonto);

public sealed record ProfundidadeRequest(string? Profundidade);

public sealed record LotesDaRepresaRequest(IReadOnlyList<Guid>? Lotes);

/// <summary>O nível da água em % (um dos níveis da escolha) e o código do envio (sem sinal).</summary>
public sealed record NivelRequest(int? Nivel, Guid? Envio);

public sealed record CobertaRequest(bool Coberta);

public sealed record TamanhoRequest(string? Tamanho);

public sealed record PontoRequest(string? Latitude, string? Longitude);

public sealed record AnaliseAguaRequest(string? Fonte, DateOnly? Data, string? Laboratorio, string? Salinidade, string? Ph, string? Solidos,
    ConclusaoAgua? Conclusao, string? Observacao, Guid? Envio);

/// <summary>A ficha: de qual água ("r:{represa}" ou "e:{fonte}"), o dia (vazio: hoje) e as respostas (chave → valor).</summary>
public sealed record FichaFonteRequest(string? Fonte, DateOnly? Data, IReadOnlyDictionary<string, string?>? Respostas);

/// <summary>A leitura do medidor de sal como apareceu na tela ("1.200", "2,5"), a unidade (us_cm, ms_cm, ppm) e o envio.</summary>
public sealed record MedidaSalRequest(string? Fonte, DateOnly? Data, string? Valor, string? Unidade, Guid? Envio);
