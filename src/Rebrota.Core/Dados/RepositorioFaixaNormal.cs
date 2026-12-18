using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// A faixa normal de cada área, calculada sempre pelo <see cref="CalculoFaixaNormal"/>: na importação do arquivo do
/// script (na mesma transação) e pela rotina <c>RecalculoDaFaixaNormal</c>, depois que o job diário do satélite grava
/// leituras direto no banco, e na virada do ano (a faixa usa só os anos anteriores ao atual).
/// </summary>
public sealed class RepositorioFaixaNormal(FabricaConexao fabrica)
{
    /// <summary>
    /// As áreas cuja faixa precisa ser feita de novo: ganharam leitura válida depois da última conta, ou a última conta
    /// foi num ano anterior ao <paramref name="anoAtual"/> (no fuso da fazenda, <paramref name="fuso"/> em IANA).
    /// </summary>
    public async Task<IReadOnlyList<Guid>> AreasParaRecalcularAsync(int anoAtual, string fuso, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Guid>("""
            SELECT a.id FROM area a
            WHERE EXISTS (SELECT 1 FROM leitura l WHERE l.area_id = a.id AND l.valida
                            AND (a.faixa_calculada_em IS NULL OR l.criado_em > a.faixa_calculada_em))
               OR (a.faixa_calculada_em IS NOT NULL
                   AND extract(year FROM a.faixa_calculada_em AT TIME ZONE @fuso) < @anoAtual
                   AND EXISTS (SELECT 1 FROM leitura l WHERE l.area_id = a.id AND l.valida))
            ORDER BY a.id
            """, new { anoAtual, fuso })];
    }

    /// <summary>As fazendas das <paramref name="areas"/>, para avisar a foto nova logo depois de refazer a faixa.</summary>
    public async Task<IReadOnlyList<Guid>> FazendasDasAreasAsync(IReadOnlyCollection<Guid> areas, CancellationToken cancelamento = default)
    {
        if (areas.Count == 0) return [];
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Guid>(
            "SELECT DISTINCT fazenda_id FROM area WHERE id = ANY(@areas) ORDER BY fazenda_id", new { areas = areas.ToArray() })];
    }

    /// <summary>Recalcula a faixa das áreas numa transação só.</summary>
    public async Task RecalcularAsync(IReadOnlyCollection<Guid> areas, int anoAtual, CancellationToken cancelamento = default)
    {
        if (areas.Count == 0) return;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RecalcularAsync(conexao, transacao, [.. areas], anoAtual);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>
    /// Apaga e grava de novo a faixa das áreas com o histórico inteiro de leituras válidas (uma por dia: o Sentinel-2
    /// antes do Landsat e, no mesmo satélite, a mais limpa) e marca a conta em <c>area.faixa_calculada_em</c>.
    /// </summary>
    public static async Task RecalcularAsync(NpgsqlConnection conexao, DbTransaction transacao, Guid[] areas, int anoAtual)
    {
        if (areas.Length == 0) return;
        var historico = (await conexao.QueryAsync<LinhaHistorico>("""
            SELECT DISTINCT ON (l.area_id, i.data) l.area_id, i.data, l.ndvi, l.ndti
            FROM leitura l JOIN imagem i ON i.id = l.imagem_id
            WHERE l.area_id = ANY(@areas) AND l.valida
            ORDER BY l.area_id, i.data, i.satelite LIKE 'landsat%', l.pct_limpa DESC, i.cena_id
            """, new { areas }, transacao)).ToLookup(l => l.AreaId);

        await conexao.ExecuteAsync("DELETE FROM faixa_normal WHERE area_id = ANY(@areas)", new { areas }, transacao);
        var faixas = areas
            .SelectMany(a => CalculoFaixaNormal.Calcular(historico[a].Select(l => new LeituraDoDia(l.Data, l.Ndvi, l.Ndti)), anoAtual)
                .Select(f => (Area: a, Faixa: f)))
            .ToList();
        await conexao.ExecuteAsync("""
            INSERT INTO faixa_normal (area_id, indice, mes, p25, mediana, p75, menor, maior, valores_anuais, anos_usados, ultimo_ano)
            SELECT area_id, indice, mes, p25, mediana, p75, menor, maior, valores::jsonb, anos, ultimo
            FROM unnest(@areas::uuid[], @indices::text[], @meses::int[], @p25s::float8[], @medianas::float8[], @p75s::float8[],
                        @menores::float8[], @maiores::float8[], @valores::text[], @anos::int[], @ultimos::int[])
                 AS f(area_id, indice, mes, p25, mediana, p75, menor, maior, valores, anos, ultimo)
            """, new
        {
            areas = faixas.Select(f => f.Area).ToArray(),
            indices = faixas.Select(f => f.Faixa.Indice.Banco()).ToArray(),
            meses = faixas.Select(f => f.Faixa.Mes).ToArray(),
            p25s = faixas.Select(f => f.Faixa.P25).ToArray(),
            medianas = faixas.Select(f => f.Faixa.Mediana).ToArray(),
            p75s = faixas.Select(f => f.Faixa.P75).ToArray(),
            menores = faixas.Select(f => f.Faixa.Menor).ToArray(),
            maiores = faixas.Select(f => f.Faixa.Maior).ToArray(),
            valores = faixas.Select(f => JsonSerializer.Serialize(f.Faixa.ValoresAnuais.ToDictionary(v => v.Key.ToString(CultureInfo.InvariantCulture), v => v.Value))).ToArray(),
            anos = faixas.Select(f => f.Faixa.AnosUsados).ToArray(),
            ultimos = faixas.Select(f => f.Faixa.ValoresAnuais.Keys.Max()).ToArray(),
        }, transacao);
        await conexao.ExecuteAsync("UPDATE area SET faixa_calculada_em = now() WHERE id = ANY(@areas)", new { areas }, transacao);
    }

    private sealed class LinhaHistorico
    {
        public Guid AreaId { get; init; }
        public DateOnly Data { get; init; }
        public double Ndvi { get; init; }
        public double Ndti { get; init; }
    }
}
