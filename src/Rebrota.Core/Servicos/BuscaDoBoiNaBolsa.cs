using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O preço de ajuste de um mês de entrega do boi gordo na bolsa, num pregão (reais por arroba).</summary>
public sealed record PrecoFuturo(DateOnly Vencimento, DateOnly Pregao, decimal Ajuste);

/// <summary>
/// Lê o Boletim Diário da B3 (<c>arquivos.b3.com.br/bdi</c>), a página pública e gratuita do site da bolsa: o último
/// pregão publicado, os pregões que ainda estão lá (cerca de 21) e o ajuste de um contrato do boi gordo (BGI) num
/// pregão, na tabela "Negócios consolidados do pregão" dos derivativos. Puro: só monta os endereços e lê as respostas.
/// </summary>
public static class LeitorB3
{
    public const string FormatoMudou = "o boletim da bolsa veio num formato diferente do esperado";
    public const string Fonte = "B3";
    public const string CodigoBusca = "b3_boi_futuro";
    public const string Tabela = "ConsolidatedTradesDerivatives";

    /// <summary>As letras dos meses nos códigos da bolsa (janeiro F … dezembro Z).</summary>
    private const string Letras = "FGHJKMNQUVXZ";

    /// <summary>O código do boi gordo de um mês: janeiro de 2027 → BGIF27.</summary>
    public static string Contrato(DateOnly mes) => $"BGI{Letras[mes.Month - 1]}{mes.Year % 100:00}";

    /// <summary>O mês de entrega de um código (BGIF27 → 1º de janeiro de 2027); nulo se não é um código do boi gordo.</summary>
    public static DateOnly? Vencimento(string contrato)
    {
        if (contrato.Length != 6 || !contrato.StartsWith("BGI", StringComparison.Ordinal)) return null;
        var mes = Letras.IndexOf(contrato[3], StringComparison.Ordinal);
        if (mes < 0 || !int.TryParse(contrato.AsSpan(4), NumberStyles.None, CultureInfo.InvariantCulture, out var ano)) return null;
        return new DateOnly(2000 + ano, mes + 1, 1);
    }

    public static string EnderecoUltimoPregao(string baseUrl) => $"{baseUrl.TrimEnd('/')}/table/workday";

    public static string EnderecoPregoes(string baseUrl, DateOnly hoje) => $"{baseUrl.TrimEnd('/')}/table/workdays?date={hoje:yyyy-MM-dd}";

    /// <summary>A tabela do pregão filtrada pelo código exato do contrato (o filtro da página vai em base64).</summary>
    public static string EnderecoContrato(string baseUrl, DateOnly pregao, string contrato) =>
        $"{baseUrl.TrimEnd('/')}/table/{Tabela}/{pregao:yyyy-MM-dd}/{pregao:yyyy-MM-dd}/1/20?filter={Uri.EscapeDataString(Convert.ToBase64String(Encoding.ASCII.GetBytes(contrato)))}";

    /// <summary>O último pregão publicado: <c>"2026-12-07T00:00:00"</c>.</summary>
    public static ResultadoFonte<DateOnly> LerPregao(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.String && Dia(doc.RootElement.GetString()) is { } dia
                ? Dominio.Fonte.Certo(dia) : Dominio.Fonte.ForaDoAr<DateOnly>(FormatoMudou);
        }
        catch (JsonException) { return Dominio.Fonte.ForaDoAr<DateOnly>(FormatoMudou); }
    }

    /// <summary>Os pregões que o boletim ainda tem, do mais novo para o mais velho.</summary>
    public static ResultadoFonte<IReadOnlyList<DateOnly>> LerPregoes(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return Dominio.Fonte.ForaDoAr<IReadOnlyList<DateOnly>>(FormatoMudou);
            var dias = doc.RootElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? Dia(e.GetString()) : null)
                .OfType<DateOnly>().OrderDescending().ToList();
            return Dominio.Fonte.Certo<IReadOnlyList<DateOnly>>(dias);
        }
        catch (JsonException) { return Dominio.Fonte.ForaDoAr<IReadOnlyList<DateOnly>>(FormatoMudou); }
    }

    /// <summary>
    /// Os ajustes do boi gordo na tabela do pregão (as colunas pelo nome: a ordem pode mudar). Tabela sem a coluna do
    /// código ou do ajuste: "fora do ar" com o motivo. Contrato sem ajuste no dia: lista vazia.
    /// </summary>
    public static ResultadoFonte<IReadOnlyList<PrecoFuturo>> LerAjustes(string json, DateOnly pregao)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("table", out var tabela)
                || !tabela.TryGetProperty("columns", out var colunas) || colunas.ValueKind != JsonValueKind.Array
                || !tabela.TryGetProperty("values", out var linhas) || linhas.ValueKind != JsonValueKind.Array)
                return Dominio.Fonte.ForaDoAr<IReadOnlyList<PrecoFuturo>>(FormatoMudou);
            var nomes = colunas.EnumerateArray().Select(c => c.TryGetProperty("name", out var n) ? n.GetString() : null).ToList();
            var (codigo, ajuste, data) = (nomes.IndexOf("TckrSymb"), nomes.IndexOf("AdjstdQt"), nomes.IndexOf("RptDt"));
            if (codigo < 0 || ajuste < 0) return Dominio.Fonte.ForaDoAr<IReadOnlyList<PrecoFuturo>>(FormatoMudou);

            var lista = new List<PrecoFuturo>();
            foreach (var linha in linhas.EnumerateArray())
            {
                var valores = linha.EnumerateArray().ToList();
                if (valores.Count <= Math.Max(codigo, ajuste)) continue;
                if (valores[codigo].ValueKind != JsonValueKind.String || Vencimento(valores[codigo].GetString()!) is not { } vencimento) continue;
                if (valores[ajuste].ValueKind != JsonValueKind.Number || !valores[ajuste].TryGetDecimal(out var preco) || preco <= 0) continue;
                // A linha diz o dia dela; se não bate com o pedido, a página não respeitou o filtro
                if (data >= 0 && valores.Count > data && valores[data].ValueKind == JsonValueKind.String && Dia(valores[data].GetString()) is { } dia && dia != pregao)
                    continue;
                if (vencimento < new DateOnly(pregao.Year, pregao.Month, 1)) continue;
                lista.Add(new PrecoFuturo(vencimento, pregao, Math.Round(preco, 2, MidpointRounding.AwayFromZero)));
            }
            return Dominio.Fonte.Certo<IReadOnlyList<PrecoFuturo>>(lista);
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException or FormatException)
        {
            return Dominio.Fonte.ForaDoAr<IReadOnlyList<PrecoFuturo>>(FormatoMudou);
        }
    }

    private static DateOnly? Dia(string? texto) =>
        texto is { Length: >= 10 } && DateOnly.TryParseExact(texto[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
            ? dia : null;
}

/// <summary>Baixa do Boletim Diário da B3 o último pregão, os pregões disponíveis e o ajuste de um contrato.</summary>
public interface IClienteB3
{
    Task<ResultadoFonte<string>> UltimoPregaoAsync(CancellationToken cancelamento = default);
    Task<ResultadoFonte<string>> PregoesAsync(DateOnly hoje, CancellationToken cancelamento = default);
    Task<ResultadoFonte<string>> ContratoAsync(DateOnly pregao, string contrato, CancellationToken cancelamento = default);
}

/// <summary>Cliente do Boletim Diário da B3, com tempo limite curto; queda ou demora voltam como "fora do ar" com o motivo.</summary>
public sealed class ClienteB3(HttpClient http, ConfiguracaoCotacoes configuracao) : ClienteFonte(http), IClienteB3
{
    public async Task<ResultadoFonte<string>> UltimoPregaoAsync(CancellationToken cancelamento = default) =>
        Resultado(await BaixarAsync(LeitorB3.EnderecoUltimoPregao(configuracao.UrlB3), configuracao.TempoLimiteSegundos, cancelamento));

    public async Task<ResultadoFonte<string>> PregoesAsync(DateOnly hoje, CancellationToken cancelamento = default) =>
        Resultado(await BaixarAsync(LeitorB3.EnderecoPregoes(configuracao.UrlB3, hoje), configuracao.TempoLimiteSegundos, cancelamento));

    public async Task<ResultadoFonte<string>> ContratoAsync(DateOnly pregao, string contrato, CancellationToken cancelamento = default)
    {
        using var corpo = new StringContent("{}", Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        var (texto, falha, _) = await PostarAsync(LeitorB3.EnderecoContrato(configuracao.UrlB3, pregao, contrato), corpo,
            configuracao.TempoLimiteSegundos, cancelamento);
        return Resultado((texto, falha));
    }

    private static ResultadoFonte<string> Resultado((string? Corpo, string? Falha) r) =>
        r.Corpo is null ? Dominio.Fonte.ForaDoAr<string>(r.Falha!) : Dominio.Fonte.Certo(r.Corpo);
}

/// <summary>
/// Uma rodada da busca do boi gordo na bolsa: o último pregão publicado, o ajuste de cada mês de entrega dos próximos
/// <see cref="ConfiguracaoCotacoes.MesesDaBolsa"/> meses e, para comparar com a praça da região, o ajuste do mês de cada
/// pregão que o boletim ainda tem e o Rebrota não (a primeira rodada traz uns 20 pregões). O que já está gravado não é
/// pedido de novo. Falha da fonte não vira erro: a rodada fecha "fora do ar" com o motivo e o que já veio fica gravado.
/// </summary>
public sealed class BuscaDoBoiNaBolsa(RepositorioPrecoFuturo repositorio, RepositorioCotacoes cotacoes, IClienteB3 cliente,
    ConfiguracaoCotacoes configuracao)
{
    /// <summary>Uma rodada. <paramref name="usuarioId"/>: quem pediu "Buscar agora" (nulo: a rotina do dia).</summary>
    public async Task<ResultadoBuscaCotacao> BuscarAsync(DateOnly hoje, Guid? usuarioId, CancellationToken cancelamento = default)
    {
        var desde = hoje.AddDays(-configuracao.DiasDeHistoricoDaBolsa * 7 / 5 - 7);
        if (await cotacoes.IniciarBuscaAsync(LeitorB3.CodigoBusca, desde, hoje, usuarioId, cancelamento) is not { } id)
            return new ResultadoBuscaCotacao(false, 0, 0, null, null);

        int lidas = 0, novas = 0;
        DateOnly? ultimo = null;
        string? motivo = null;
        var pedidos = 0;
        try
        {
            async Task<ResultadoFonte<IReadOnlyList<PrecoFuturo>>> Pedir(DateOnly pregao, DateOnly mes)
            {
                if (pedidos++ > 0 && configuracao.PausaEntrePaginasMs > 0) await Task.Delay(configuracao.PausaEntrePaginasMs, cancelamento);
                var baixado = await cliente.ContratoAsync(pregao, LeitorB3.Contrato(mes), cancelamento);
                return baixado.Situacao == SituacaoFonte.Ok && baixado.Valor is not null
                    ? LeitorB3.LerAjustes(baixado.Valor, pregao)
                    : Dominio.Fonte.ForaDoAr<IReadOnlyList<PrecoFuturo>>(baixado.Motivo ?? "não respondeu");
            }

            var dia = await cliente.UltimoPregaoAsync(cancelamento);
            var pregao = dia.Situacao == SituacaoFonte.Ok && dia.Valor is not null ? LeitorB3.LerPregao(dia.Valor)
                : Dominio.Fonte.ForaDoAr<DateOnly>(dia.Motivo ?? "não respondeu");
            if (pregao.Situacao != SituacaoFonte.Ok) motivo = pregao.Motivo ?? LeitorB3.FormatoMudou;
            else
            {
                ultimo = pregao.Valor;
                var gravados = await repositorio.GravadosAsync(desde, cancelamento);
                var vieram = new List<PrecoFuturo>();

                // A curva do último pregão: um pedido por mês de entrega
                var primeiro = new DateOnly(pregao.Valor.Year, pregao.Valor.Month, 1);
                for (var m = 0; m < configuracao.MesesDaBolsa && motivo is null; m++)
                {
                    var mes = primeiro.AddMonths(m);
                    if (gravados.Contains((mes, pregao.Valor))) continue;
                    var lido = await Pedir(pregao.Valor, mes);
                    if (lido.Situacao != SituacaoFonte.Ok) motivo = lido.Motivo;
                    else vieram.AddRange(lido.Valor!);
                }

                // Para a diferença da região: o mês de cada pregão que ainda está no boletim e falta aqui
                if (motivo is null)
                {
                    var lista = await cliente.PregoesAsync(hoje, cancelamento);
                    var pregoes = lista.Situacao == SituacaoFonte.Ok && lista.Valor is not null ? LeitorB3.LerPregoes(lista.Valor)
                        : Dominio.Fonte.ForaDoAr<IReadOnlyList<DateOnly>>(lista.Motivo ?? "não respondeu");
                    if (pregoes.Situacao != SituacaoFonte.Ok) motivo = pregoes.Motivo;
                    else
                        foreach (var d in pregoes.Valor!.Where(d => d < pregao.Valor && d >= desde).Take(configuracao.DiasDeHistoricoDaBolsa))
                        {
                            var mes = new DateOnly(d.Year, d.Month, 1);
                            if (gravados.Contains((mes, d))) continue;
                            var lido = await Pedir(d, mes);
                            if (lido.Situacao != SituacaoFonte.Ok) { motivo = lido.Motivo; break; }
                            vieram.AddRange(lido.Valor!);
                        }
                }
                lidas = vieram.Count;
                novas = await repositorio.GravarAsync(vieram, LeitorB3.Fonte, cancelamento);
            }
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            await cotacoes.FecharBuscaAsync(id, lidas, novas, ultimo, BuscaDeCotacoes.MotivoInterrompida, CancellationToken.None);
            throw;
        }
        catch (Exception erro)
        {
            await cotacoes.FecharBuscaAsync(id, lidas, novas, ultimo, $"erro ao gravar: {erro.GetType().Name}", CancellationToken.None);
            throw;
        }

        await cotacoes.FecharBuscaAsync(id, lidas, novas, ultimo, motivo, CancellationToken.None);
        return new ResultadoBuscaCotacao(true, lidas, novas, ultimo, motivo);
    }
}
