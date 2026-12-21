using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Números da busca automática de cotações: seção "Cotacoes" do appsettings, com estes padrões.</summary>
public sealed class ConfiguracaoCotacoes
{
    /// <summary>Desligada: a rotina do dia não roda (o "Buscar agora" da área técnica continua).</summary>
    public bool Ligada { get; init; } = true;
    public string UrlSeagri { get; init; } = "https://www.ba.gov.br/seagri/cotacao";
    /// <summary>A primeira busca traz o histórico desde este dia.</summary>
    public DateOnly DesdeInicial { get; init; } = new(2026, 1, 1);
    /// <summary>A página da SEAGRI responde em 2 a 5 s; mais que isso é serviço com problema.</summary>
    public int TempoLimiteSegundos { get; init; } = 20;
    /// <summary>Pausa entre uma página e outra, para não pesar no site do governo.</summary>
    public int PausaEntrePaginasMs { get; init; } = 1000;
    /// <summary>Teto de páginas por rodada (50 cotações cada; o ano inteiro de 2026 deu 28).</summary>
    public int MaximoPaginas { get; init; } = 80;
    /// <summary>A rotina do dia só roda a partir desta hora (no fuso do sistema).</summary>
    public int HoraDaBusca { get; init; } = 7;
    /// <summary>Depois de uma rodada "fora do ar", espera isso para tentar de novo no mesmo dia.</summary>
    public int HorasAposFalha { get; init; } = 3;
    /// <summary>Falso: a rotina do dia não lê a bolsa (a SEAGRI continua); a tela deixa de mostrar a bolsa quando o
    /// último fechamento passa de <see cref="ServicoBoiNaBolsa.DiasParaSumir"/> dias.</summary>
    public bool BolsaLigada { get; init; } = true;
    /// <summary>O Boletim Diário da B3 (página pública), de onde vem o boi gordo na bolsa.</summary>
    public string UrlB3 { get; init; } = "https://arquivos.b3.com.br/bdi";
    /// <summary>Quantos meses de entrega o boi na bolsa traz, a partir do mês do pregão.</summary>
    public int MesesDaBolsa { get; init; } = 12;
    /// <summary>Quantos pregões para trás a busca completa (o boletim só guarda uns 21), para comparar a região com a bolsa.</summary>
    public int DiasDeHistoricoDaBolsa { get; init; } = 20;
    /// <summary>Falso: a rotina do dia não lê a média dos estados na AgroDoc AI (as outras fontes continuam).</summary>
    public bool AgroDocLigada { get; init; } = true;
    /// <summary>A cotação pública da AgroDoc AI (sem chave, 100 consultas por dia), de onde vem a média do boi gordo por estado.</summary>
    public string UrlAgroDoc { get; init; } = "https://agrodocai.com.br/api/v1/cotacao";
    /// <summary>
    /// Os estados pedidos à AgroDoc, separados por vírgula, um pedido cada (só estes têm a média do boi gordo lá; a Bahia
    /// não tem). Texto e não lista: a configuração soma a lista do appsettings à padrão em vez de trocar.
    /// </summary>
    public string UfsAgroDoc { get; init; } = "MG,GO,TO,SP,MS,MT,PA,RO,PR";

    /// <summary>O programa que lê o texto dos prints de cotação ("Ler de prints" do "Lançar o dia"): o Tesseract.</summary>
    public string Tesseract { get; init; } = "tesseract";
    /// <summary>Tempo máximo para ler um print (a tabela do Agrolink leva menos de 1 s).</summary>
    public int SegundosParaLerPrint { get; init; } = 30;

    /// <summary>Os estados de <see cref="UfsAgroDoc"/>, em maiúsculas, sem repetir.</summary>
    public IReadOnlyList<string> EstadosAgroDoc =>
        [.. UfsAgroDoc.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(u => u.ToUpperInvariant()).Distinct()];
}

/// <summary>Baixa uma página da consulta de cotações da SEAGRI-BA (boi gordo, período, página).</summary>
public interface IClienteSeagri
{
    Task<ResultadoFonte<string>> PaginaAsync(DateOnly desde, DateOnly ate, int pagina, CancellationToken cancelamento = default);
}

/// <summary>Cliente da SEAGRI-BA, com tempo limite curto; queda ou demora voltam como "fora do ar" com o motivo.</summary>
public sealed class ClienteSeagri(HttpClient http, ConfiguracaoCotacoes configuracao) : ClienteFonte(http), IClienteSeagri
{
    public async Task<ResultadoFonte<string>> PaginaAsync(DateOnly desde, DateOnly ate, int pagina, CancellationToken cancelamento = default)
    {
        var (corpo, falha) = await BaixarAsync(LeitorSeagri.Endereco(configuracao.UrlSeagri, desde, ate, pagina), configuracao.TempoLimiteSegundos, cancelamento);
        return corpo is null ? Fonte.ForaDoAr<string>(falha!) : Fonte.Certo(corpo);
    }
}

/// <summary>O que uma rodada trouxe. <see cref="Rodou"/> falso: outra rodada já estava executando.</summary>
public sealed record ResultadoBuscaCotacao(bool Rodou, int Lidas, int Novas, DateOnly? UltimaData, string? Motivo)
{
    public bool ForaDoAr => Motivo is not null;
}

/// <summary>
/// Uma rodada da busca automática na SEAGRI-BA: pede o período desde uma semana antes da última cotação gravada até
/// hoje, página por página (da mais nova para a mais velha), e grava o que veio (a já gravada fica como está). Falha da
/// fonte não vira erro: a rodada fecha "fora do ar" com o motivo e o que já veio fica gravado.
/// </summary>
public sealed class BuscaDeCotacoes(RepositorioCotacoes repositorio, IClienteSeagri cliente, ConfiguracaoCotacoes configuracao)
{
    public const string MotivoInterrompida = "a busca foi interrompida (o sistema desligou)";

    /// <summary>
    /// A rotina do dia deve rodar agora? Só a partir de <see cref="ConfiguracaoCotacoes.HoraDaBusca"/>; uma vez por dia
    /// quando dá certo; depois de "fora do ar", de novo só após <see cref="ConfiguracaoCotacoes.HorasAposFalha"/>.
    /// </summary>
    public static bool DeveBuscar(BuscaCotacao? ultima, DateTimeOffset agora, TimeZoneInfo fuso, ConfiguracaoCotacoes configuracao)
    {
        var local = TimeZoneInfo.ConvertTime(agora, fuso);
        if (local.Hour < configuracao.HoraDaBusca) return false;
        if (ultima is null) return true;
        if (ultima.Status == StatusBuscaCotacao.Executando) return false;
        var hoje = DateOnly.FromDateTime(local.DateTime);
        var diaDaUltima = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ultima.Inicio, fuso).DateTime);
        if (diaDaUltima < hoje) return true;
        return ultima.Status == StatusBuscaCotacao.ForaDoAr && agora - ultima.Inicio >= TimeSpan.FromHours(configuracao.HorasAposFalha);
    }

    /// <summary>Uma rodada. <paramref name="usuarioId"/>: quem pediu "Buscar agora" (nulo: a rotina do dia).</summary>
    public async Task<ResultadoBuscaCotacao> BuscarAsync(DateOnly hoje, Guid? usuarioId, CancellationToken cancelamento = default)
    {
        var ultimaGravada = await repositorio.UltimaAutomaticaAsync(LeitorSeagri.Fonte, cancelamento);
        var desde = ServicoCotacao.DesdeDaBusca(ultimaGravada, hoje, configuracao.DesdeInicial);
        if (await repositorio.IniciarBuscaAsync(LeitorSeagri.CodigoBusca, desde, hoje, usuarioId, cancelamento) is not { } id)
            return new ResultadoBuscaCotacao(false, 0, 0, null, null);

        int lidas = 0, novas = 0;
        DateOnly? ultimaData = null;
        string? motivo = null;
        var endereco = $"{configuracao.UrlSeagri}?produto={LeitorSeagri.ProdutoBoiGordo}";
        try
        {
            var ultimaPagina = 0;
            for (var pagina = 0; pagina <= ultimaPagina && pagina < configuracao.MaximoPaginas; pagina++)
            {
                if (pagina > 0 && configuracao.PausaEntrePaginasMs > 0)
                    await Task.Delay(configuracao.PausaEntrePaginasMs, cancelamento);
                var baixada = await cliente.PaginaAsync(desde, hoje, pagina, cancelamento);
                if (baixada.Situacao != SituacaoFonte.Ok || baixada.Valor is null)
                {
                    motivo = baixada.Motivo ?? "não respondeu";
                    break;
                }
                var lido = LeitorSeagri.Ler(baixada.Valor);
                if (lido.Situacao != SituacaoFonte.Ok || lido.Valor is null)
                {
                    motivo = lido.Motivo ?? LeitorSeagri.FormatoMudou;
                    break;
                }
                if (pagina == 0) ultimaPagina = LeitorSeagri.UltimaPagina(baixada.Valor);
                var cotacoes = lido.Valor.Where(c => c.Data >= desde && c.Data <= hoje).ToList();
                lidas += cotacoes.Count;
                novas += await repositorio.GravarAutomaticasAsync(cotacoes, LeitorSeagri.Fonte, endereco, cancelamento);
                if (cotacoes.Count > 0 && (ultimaData is null || cotacoes.Max(c => c.Data) > ultimaData))
                    ultimaData = cotacoes.Max(c => c.Data);
            }
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            await repositorio.FecharBuscaAsync(id, lidas, novas, ultimaData, MotivoInterrompida, CancellationToken.None);
            throw;
        }
        catch (Exception erro)
        {
            await repositorio.FecharBuscaAsync(id, lidas, novas, ultimaData, $"erro ao gravar: {erro.GetType().Name}", CancellationToken.None);
            throw;
        }

        await repositorio.FecharBuscaAsync(id, lidas, novas, ultimaData, motivo, CancellationToken.None);
        return new ResultadoBuscaCotacao(true, lidas, novas, ultimaData, motivo);
    }
}
