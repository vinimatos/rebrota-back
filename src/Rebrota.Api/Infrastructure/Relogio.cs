namespace Rebrota.Api.Infrastructure;

/// <summary>
/// "Hoje" no fuso da fazenda (Bahia, UTC-3), independente do fuso do servidor. "Foto de até 10 dias" depende do dia
/// certo: às 22h na Bahia já é o dia seguinte em UTC. Toda regra recebe o "hoje" daqui.
/// </summary>
public sealed class Relogio(TimeProvider tempo, IConfiguration configuracao, ILogger<Relogio> logger)
{
    public const string FusoPadrao = "America/Bahia";

    public TimeZoneInfo Fuso { get; } = ObterFuso(configuracao["Sistema:FusoHorario"], logger);

    public DateTimeOffset Agora => tempo.GetUtcNow();

    public DateOnly Hoje => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(tempo.GetUtcNow(), Fuso).DateTime);

    // Um valor errado na configuração não derruba o sistema: avisa no log e usa o fuso da Bahia
    private static TimeZoneInfo ObterFuso(string? configurado, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(configurado))
            return TimeZoneInfo.FindSystemTimeZoneById(FusoPadrao);
        if (TimeZoneInfo.TryFindSystemTimeZoneById(configurado.Trim(), out var fuso))
            return fuso;
        logger.FusoInvalido(configurado, FusoPadrao);
        return TimeZoneInfo.FindSystemTimeZoneById(FusoPadrao);
    }
}
