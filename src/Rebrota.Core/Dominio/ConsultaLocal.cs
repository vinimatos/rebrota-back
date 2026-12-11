namespace Rebrota.Core.Dominio;

/// <summary>
/// Em que pé está a busca do CAR de um ponto marcado. Gravado em minúsculas: esperando (ainda não buscou ou a fonte estava
/// fora do ar), escolher (mais de um CAR), nenhum (nenhum CAR no ponto nem perto) ou consultado (virou consulta).
/// </summary>
public enum SituacaoLocal { Esperando, Escolher, Nenhum, Consultado }

/// <summary>Um CAR achado no ponto marcado ou perto dele. <see cref="DistanciaM"/> 0: o ponto está dentro do desenho.</summary>
public sealed record CandidatoLocal(string Codigo, string? Municipio, decimal? AreaHa, string? Status, int DistanciaM)
{
    public bool Dentro => DistanciaM == 0;
}

/// <summary>
/// Os CARs achados no ponto, sem gravar nada: <see cref="SituacaoLocal.Consultado"/> quer dizer um só, com o ponto dentro
/// (o primeiro da lista). <see cref="ForaDoAr"/>, o motivo quando o SICAR não respondeu (situação "esperando").
/// </summary>
public sealed record CarsNoPonto(SituacaoLocal Situacao, IReadOnlyList<CandidatoLocal> Candidatos, string? ForaDoAr);

/// <summary>O ponto que chegou do celular (com sinal na hora ou guardado sem sinal e enviado depois).</summary>
/// <param name="MarcadoEm">Hora do GPS no celular.</param>
/// <param name="Envio">Código do formulário: o reenvio do mesmo ponto não grava duas vezes.</param>
public sealed record PontoMarcado(double Lat, double Lon, int PrecisaoM, DateTimeOffset MarcadoEm, string? Nota, Guid Envio);

/// <summary>
/// Um ponto marcado na fazenda pelo técnico de campo ou pelo agente de crédito para achar o CAR do imóvel. O ponto fica
/// gravado (comprova a visita) e não muda; só a busca anda até virar uma consulta por CAR.
/// </summary>
public sealed class ConsultaLocal
{
    public Guid Id { get; init; }
    public Guid UsuarioId { get; init; }
    public DateTimeOffset MarcadoEm { get; init; }
    public DateTimeOffset RecebidoEm { get; init; }
    public double Lat { get; init; }
    public double Lon { get; init; }
    public int PrecisaoM { get; init; }
    public string? Nota { get; init; }
    public SituacaoLocal Situacao { get; init; }
    public string? Motivo { get; init; }
    public IReadOnlyList<CandidatoLocal> Candidatos { get; init; } = [];
    public Guid? ConsultaId { get; init; }
    public int Tentativas { get; init; }
    public DateTimeOffset? ProcessadoEm { get; init; }

    public Ponto Ponto => new(Lon, Lat);
}

/// <summary>Um ponto marcado que virou (ou reaproveitou) a consulta, para o relatório: a distância até o imóvel sai do banco.</summary>
public sealed record LocalDaConsulta(DateTimeOffset MarcadoEm, DateTimeOffset RecebidoEm, double Lat, double Lon, int PrecisaoM,
    string? Nota, decimal DistanciaM)
{
    public bool Dentro => DistanciaM == 0;
}
