using System.Threading.Channels;

namespace Rebrota.Api.Infrastructure.Planta;

/// <summary>
/// A fila das plantas para ler (o número de cada uma). A rota guarda a planta e põe aqui; a rotina
/// (<see cref="Jobs.LeituraDePlantas"/>) lê em segundo plano. O que estava na fila quando o servidor parou continua no
/// banco como "lendo" e volta para a fila quando ele sobe.
/// </summary>
public sealed class FilaDePlantas
{
    private readonly Channel<long> _fila = Channel.CreateUnbounded<long>(new UnboundedChannelOptions { SingleReader = true });

    public void Por(long planta) => _fila.Writer.TryWrite(planta);

    public ChannelReader<long> Leitor => _fila.Reader;
}
