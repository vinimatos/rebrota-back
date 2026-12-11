using System.Globalization;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Lê a cotação pública da AgroDoc AI (<c>agrodocai.com.br/api/v1/cotacao?uf=XX</c>, sem chave, licença CC-BY-4.0 com
/// atribuição "AgroDoc AI"): a média do boi gordo por arroba no estado, no campo <c>boi_gordo_uf</c>, que só vem para
/// alguns estados (a Bahia e o Nordeste não têm). O dia é o da atualização da página (<c>atualizado</c>), no fuso do
/// sistema. Os outros campos (o boi de São Paulo, a vaca, os grãos) não entram: a origem deles não é clara. Puro: só monta
/// o endereço e lê a resposta.
/// </summary>
public static class LeitorAgroDoc
{
    public const string FormatoMudou = "a AgroDoc respondeu num formato diferente do esperado";
    public const string SemConsultas = "acabaram as consultas do dia na AgroDoc";

    /// <summary>O nome da fonte gravado em cada cotação (é também a atribuição que a licença pede).</summary>
    public const string Fonte = "AgroDoc AI";

    /// <summary>O código da fonte em <c>cotacao_busca</c>.</summary>
    public const string CodigoBusca = "agrodoc";

    /// <summary>A praça de cada estado: a média do estado, sem ponto no mapa (fica sem distância para o produtor).</summary>
    private static readonly Dictionary<string, string> Pracas = new(StringComparer.Ordinal)
    {
        ["AC"] = "Média do Acre", ["AL"] = "Média de Alagoas", ["AM"] = "Média do Amazonas", ["AP"] = "Média do Amapá",
        ["BA"] = "Média da Bahia", ["CE"] = "Média do Ceará", ["DF"] = "Média do Distrito Federal",
        ["ES"] = "Média do Espírito Santo", ["GO"] = "Média de Goiás", ["MA"] = "Média do Maranhão",
        ["MG"] = "Média de Minas Gerais", ["MS"] = "Média de Mato Grosso do Sul", ["MT"] = "Média de Mato Grosso",
        ["PA"] = "Média do Pará", ["PB"] = "Média da Paraíba", ["PE"] = "Média de Pernambuco", ["PI"] = "Média do Piauí",
        ["PR"] = "Média do Paraná", ["RJ"] = "Média do Rio de Janeiro", ["RN"] = "Média do Rio Grande do Norte",
        ["RO"] = "Média de Rondônia", ["RR"] = "Média de Roraima", ["RS"] = "Média do Rio Grande do Sul",
        ["SC"] = "Média de Santa Catarina", ["SE"] = "Média de Sergipe", ["SP"] = "Média de São Paulo",
        ["TO"] = "Média do Tocantins",
    };

    /// <summary>A praça da média do estado ("Média de Minas Gerais"); nula se a sigla não é de um estado.</summary>
    public static string? Praca(string uf) => Pracas.GetValueOrDefault(uf.Trim().ToUpperInvariant());

    public static string Endereco(string baseUrl, string uf) => $"{baseUrl.TrimEnd('/')}?uf={Uri.EscapeDataString(uf.Trim().ToUpperInvariant())}";

    /// <summary>O que veio de um estado: a cotação (nula: o estado não tem preço na fonte) e as consultas que ainda restam no dia.</summary>
    public sealed record Leitura(CotacaoLida? Cotacao, int? Restantes);

    /// <summary>
    /// A média do boi gordo do estado pedido. Sem <c>boi_gordo_uf</c>: o estado não tem preço (não é falha). Resposta sem o
    /// dia da atualização, de outro estado, ou com preço fora da faixa de uma arroba (R$ 50 a R$ 2.000): formato mudou
    /// ("fora do ar" com o motivo, nunca "nada encontrado").
    /// </summary>
    public static ResultadoFonte<Leitura> Ler(string json, string uf, TimeZoneInfo fuso)
    {
        var pedida = uf.Trim().ToUpperInvariant();
        if (Praca(pedida) is not { } praca) return Dominio.Fonte.ForaDoAr<Leitura>($"estado desconhecido: {uf}");
        try
        {
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object) return Dominio.Fonte.ForaDoAr<Leitura>(FormatoMudou);
            int? restantes = raiz.TryGetProperty("rate_limit", out var limite) && limite.ValueKind == JsonValueKind.Object
                && limite.TryGetProperty("restante", out var r) && r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out var n) ? n : null;
            if (!raiz.TryGetProperty("atualizado", out var atualizado) || atualizado.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(atualizado.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var quando))
                return Dominio.Fonte.ForaDoAr<Leitura>(FormatoMudou);
            if (!raiz.TryGetProperty("boi_gordo_uf", out var estado) || estado.ValueKind == JsonValueKind.Null)
                return Dominio.Fonte.Certo(new Leitura(null, restantes));
            if (estado.ValueKind != JsonValueKind.Object
                || !estado.TryGetProperty("uf", out var ufLida) || ufLida.ValueKind != JsonValueKind.String
                || !string.Equals(ufLida.GetString()?.Trim(), pedida, StringComparison.OrdinalIgnoreCase)
                || !estado.TryGetProperty("preco", out var preco) || preco.ValueKind != JsonValueKind.Number
                || !preco.TryGetDecimal(out var valor) || valor is < 50 or > 2_000)
                return Dominio.Fonte.ForaDoAr<Leitura>(FormatoMudou);
            var dia = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, fuso).DateTime);
            var cotacao = new CotacaoLida(dia, praca, pedida, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba,
                Math.Round(valor, 2, MidpointRounding.AwayFromZero));
            return Dominio.Fonte.Certo(new Leitura(cotacao, restantes));
        }
        catch (JsonException) { return Dominio.Fonte.ForaDoAr<Leitura>(FormatoMudou); }
    }
}

/// <summary>Baixa a cotação da AgroDoc AI de um estado.</summary>
public interface IClienteAgroDoc
{
    Task<ResultadoFonte<string>> EstadoAsync(string uf, CancellationToken cancelamento = default);
}

/// <summary>Cliente da AgroDoc AI, com tempo limite curto; queda, demora ou limite do dia voltam como "fora do ar" com o motivo.</summary>
public sealed class ClienteAgroDoc(HttpClient http, ConfiguracaoCotacoes configuracao) : ClienteFonte(http), IClienteAgroDoc
{
    public async Task<ResultadoFonte<string>> EstadoAsync(string uf, CancellationToken cancelamento = default)
    {
        var (corpo, falha) = await BaixarAsync(LeitorAgroDoc.Endereco(configuracao.UrlAgroDoc, uf), configuracao.TempoLimiteSegundos, cancelamento);
        return corpo is null ? Fonte.ForaDoAr<string>(falha!) : Fonte.Certo(corpo);
    }
}

/// <summary>
/// Uma rodada da busca da média do boi gordo por estado na AgroDoc AI: um pedido por estado de
/// <see cref="ConfiguracaoCotacoes.EstadosAgroDoc"/> (a fonte dá 100 consultas por dia), gravando o que veio como cotação
/// automática (a do mesmo dia já gravada fica como está). Estado que falha não para os outros: a rodada fecha "fora do
/// ar" com o motivo de cada um e o que veio fica gravado. Acabaram as consultas do dia: para ali.
/// </summary>
public sealed class BuscaDaAgroDoc(RepositorioCotacoes repositorio, IClienteAgroDoc cliente, ConfiguracaoCotacoes configuracao)
{
    /// <summary>Uma rodada. <paramref name="fuso"/>: o do sistema, para o dia da atualização. <paramref name="usuarioId"/>: quem pediu "Buscar agora" (nulo: a rotina do dia).</summary>
    public async Task<ResultadoBuscaCotacao> BuscarAsync(DateOnly hoje, TimeZoneInfo fuso, Guid? usuarioId, CancellationToken cancelamento = default)
    {
        if (await repositorio.IniciarBuscaAsync(LeitorAgroDoc.CodigoBusca, hoje, hoje, usuarioId, cancelamento) is not { } id)
            return new ResultadoBuscaCotacao(false, 0, 0, null, null);

        int novas = 0;
        var vieram = new List<CotacaoLida>();
        var falhas = new List<string>();
        try
        {
            var pedidos = 0;
            foreach (var uf in configuracao.EstadosAgroDoc)
            {
                if (pedidos++ > 0 && configuracao.PausaEntrePaginasMs > 0) await Task.Delay(configuracao.PausaEntrePaginasMs, cancelamento);
                var baixado = await cliente.EstadoAsync(uf, cancelamento);
                var lido = baixado.Situacao == SituacaoFonte.Ok && baixado.Valor is not null ? LeitorAgroDoc.Ler(baixado.Valor, uf, fuso)
                    : Dominio.Fonte.ForaDoAr<LeitorAgroDoc.Leitura>(baixado.Motivo ?? "não respondeu");
                if (lido.Situacao != SituacaoFonte.Ok)
                {
                    falhas.Add($"{uf}: {lido.Motivo ?? LeitorAgroDoc.FormatoMudou}");
                    continue;
                }
                // Preço de um dia que ainda não chegou (relógio da fonte adiantado) não entra
                if (lido.Valor!.Cotacao is { } cotacao && cotacao.Data <= hoje) vieram.Add(cotacao);
                if (lido.Valor.Restantes is 0)
                {
                    falhas.Add(LeitorAgroDoc.SemConsultas);
                    break;
                }
            }
            novas = await repositorio.GravarAutomaticasAsync(vieram, LeitorAgroDoc.Fonte, configuracao.UrlAgroDoc, cancelamento);
        }
        catch (OperationCanceledException) when (cancelamento.IsCancellationRequested)
        {
            await repositorio.FecharBuscaAsync(id, vieram.Count, novas, Ultima(vieram), BuscaDeCotacoes.MotivoInterrompida, CancellationToken.None);
            throw;
        }
        catch (Exception erro)
        {
            await repositorio.FecharBuscaAsync(id, vieram.Count, novas, Ultima(vieram), $"erro ao gravar: {erro.GetType().Name}", CancellationToken.None);
            throw;
        }

        var motivo = falhas.Count > 0 ? string.Join("; ", falhas) : null;
        await repositorio.FecharBuscaAsync(id, vieram.Count, novas, Ultima(vieram), motivo, CancellationToken.None);
        return new ResultadoBuscaCotacao(true, vieram.Count, novas, Ultima(vieram), motivo);
    }

    private static DateOnly? Ultima(List<CotacaoLida> lidas) => lidas.Count > 0 ? lidas.Max(l => l.Data) : null;
}
