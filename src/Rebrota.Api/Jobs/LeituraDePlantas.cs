using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Planta;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Jobs;

/// <summary>
/// Lê as plantas da fila em segundo plano (umas poucas ao mesmo tempo): pega o arquivo, manda ler e grava a leitura ou a
/// falha. Falha passageira (o serviço não respondeu) volta para a fila depois de um tempo, até
/// <see cref="RepositorioPlantas.MaximoTentativas"/> vezes. Liga sempre que a leitura de planta tem chave (não depende de
/// <c>Rotinas:Ligadas</c>: o protótipo não tem planta).
/// </summary>
public sealed class LeituraDePlantas(IServiceScopeFactory escopos, FilaDePlantas fila, ILeitorDePlanta leitor,
    Microsoft.Extensions.Options.IOptions<ConfiguracaoLeituraDePlanta> opcoes, ILogger<LeituraDePlantas> logger) : BackgroundService
{
    /// <summary>Quanto esperar antes de tentar de novo (vezes o número da tentativa).</summary>
    public static TimeSpan Espera { get; set; } = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // As que ficaram no meio quando o servidor parou
        await using (var escopo = escopos.CreateAsyncScope())
        {
            try
            {
                foreach (var id in await escopo.ServiceProvider.GetRequiredService<RepositorioPlantas>().EsperandoAsync(stoppingToken))
                    fila.Por(id);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                logger.PlantaComErro(0, erro);
            }
        }

        using var vagas = new SemaphoreSlim(Math.Max(1, opcoes.Value.AoMesmoTempo));
        var emAndamento = new List<Task>();
        await foreach (var id in fila.Leitor.ReadAllAsync(stoppingToken))
        {
            await vagas.WaitAsync(stoppingToken);
            emAndamento.RemoveAll(t => t.IsCompleted);
            emAndamento.Add(Task.Run(async () =>
            {
                try { await LerAsync(id, stoppingToken); }
                finally { vagas.Release(); }
            }, stoppingToken));
        }
        await Task.WhenAll(emAndamento);
    }

    /// <summary>Lê uma planta da fila.</summary>
    public async Task LerAsync(long id, CancellationToken parar)
    {
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var plantas = escopo.ServiceProvider.GetRequiredService<RepositorioPlantas>();
            if (await plantas.PegarParaLerAsync(id, parar) is not { } planta) return;
            var resultado = await leitor.LerAsync(planta.Tipo, planta.Conteudo, parar);
            if (resultado.Json is { } json)
            {
                await plantas.LidaAsync(id, json, resultado.Modelo, parar);
                logger.PlantaLida(id, resultado.Modelo);
                return;
            }
            var falha = resultado.Falha ?? FalhaPlanta.NaoEntendida;
            if (resultado.Passageira && planta.Tentativas < RepositorioPlantas.MaximoTentativas)
            {
                _ = VoltarDepoisAsync(id, Espera * planta.Tentativas, parar);
                return;
            }
            await plantas.FalhouAsync(id, falha, parar);
            if (logger.IsEnabled(LogLevel.Information)) logger.PlantaFalhou(id, falha.Banco());
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            logger.PlantaComErro(id, erro);
        }
    }

    private async Task VoltarDepoisAsync(long id, TimeSpan espera, CancellationToken parar)
    {
        try
        {
            await Task.Delay(espera, parar);
            fila.Por(id);
        }
        catch (OperationCanceledException)
        {
            // O servidor está parando: a planta continua "lendo" e volta quando ele subir
        }
    }
}
