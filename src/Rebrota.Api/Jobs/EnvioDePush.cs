using System.Text.Json;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Jobs;

/// <summary>
/// O aviso com o app fechado: de minuto em minuto, manda cada aviso novo do sino aos navegadores inscritos de quem o vê e
/// marcou "Receber avisos do app no celular" (<see cref="RepositorioAparelhos.DestinosAsync"/>). Cada aviso sai uma vez só;
/// o que não sai em <see cref="RepositorioAparelhos.HorasParaMandar"/> horas não sai mais (fica só no sino). A inscrição
/// que o serviço de push diz que acabou sai da lista. Sem as chaves VAPID, não faz nada. Só roda com <c>Rotinas:Ligadas</c>.
/// </summary>
public sealed class EnvioDePush(IServiceScopeFactory escopos, ILogger<EnvioDePush> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(1);

    /// <summary>Avisos por rodada: o resto vai na próxima.</summary>
    public const int PorRodada = 200;

    /// <summary>O texto vai cortado: o serviço de push aceita até uns 4 KB, e a tela do celular mostra poucas linhas.</summary>
    public const int MaximoDoTexto = 600;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(50), stoppingToken);
        using var relogio = new PeriodicTimer(Intervalo);
        do
        {
            await MandarAsync(stoppingToken);
        } while (await relogio.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Uma rodada; devolve quantos avisos chegaram a algum aparelho. Uma falha só espera a próxima.</summary>
    public async Task<int> MandarAsync(CancellationToken parar)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var push = escopo.ServiceProvider.GetRequiredService<IEnvioDePush>();
            if (!push.Ligado) return 0;
            var aparelhos = escopo.ServiceProvider.GetRequiredService<RepositorioAparelhos>();
            var entregues = 0;
            foreach (var aviso in await aparelhos.ParaMandarAsync(PorRodada, parar))
            {
                if (!await aparelhos.ReservarAsync(aviso.Id, parar)) continue;
                var conteudo = Conteudo(aviso);
                var chegou = false;
                foreach (var aparelho in await aparelhos.DestinosAsync(aviso, parar))
                {
                    switch (await push.MandarAsync(aparelho, conteudo, parar))
                    {
                        case ResultadoDoPush.Entregue: chegou = true; break;
                        case ResultadoDoPush.Sumiu: await aparelhos.RemoverAsync(aparelho.Id, parar); break;
                    }
                }
                if (chegou) entregues++;
            }
            return entregues;
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.PushDaRodadaFalhou(erro);
            return 0;
        }
    }

    /// <summary>
    /// O que vai cifrado para o navegador: o service worker do front mostra o título e o texto, com a fazenda quando a pessoa
    /// tem mais de uma, e tocar abre o aviso pelo id (que marca como visto e leva à tela dele).
    /// </summary>
    public static string Conteudo(AvisoParaMandar aviso)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        return JsonSerializer.Serialize(new ConteudoDoPush(aviso.Id, Cortar(aviso.Titulo, 120), Cortar(aviso.Texto, MaximoDoTexto),
            Cortar(aviso.Fazenda, 120)), Json);
    }

    private static string Cortar(string texto, int maximo) =>
        texto.Length <= maximo ? texto : string.Concat(texto.AsSpan(0, maximo - 1).TrimEnd(), "…");

    private sealed record ConteudoDoPush(long Id, string Titulo, string Texto, string Fazenda);
}
