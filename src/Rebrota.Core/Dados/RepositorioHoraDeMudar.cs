using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Os dados da hora de mudar o lote: o gado que está no pasto, as saídas (do histórico do app e as que o produtor
/// contou) e o registro de cada estimativa mostrada. A saída real entra na estimativa pelo gatilho do banco.
/// </summary>
public sealed class RepositorioHoraDeMudar(FabricaConexao fabrica)
{
    /// <summary>Lotes ativos que estão no pasto agora, com a entrada e o peso mais recente (sem o ganho, que vem das pesagens).</summary>
    public async Task<IReadOnlyList<LoteNoPasto>> LotesNoPastoAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid Id, string Nome, int Quantidade, DateOnly Desde, decimal? PesoKg)>("""
            SELECT l.id, l.nome, l.quantidade, ll.desde,
                   CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.peso_medio_kg ELSE l.peso_medio_kg END
            FROM lote l
            JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
            LEFT JOIN LATERAL (
              SELECT data, peso_medio_kg FROM pesagem pp
              WHERE pp.lote_id = l.id AND NOT pp.anula AND NOT EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = pp.id)
              ORDER BY data DESC, id DESC LIMIT 1
            ) p ON true
            WHERE ll.area_id = @areaId AND l.ativo
            ORDER BY ll.desde, lower(l.nome)
            """, new { areaId });
        return [.. linhas.Select(l => new LoteNoPasto(l.Id, l.Nome, l.Quantidade, l.Desde, l.PesoKg, null))];
    }

    /// <summary>As saídas do pasto: os dias em que um lote saiu dele (exatas) e as que o produtor contou (aproximadas).</summary>
    public async Task<IReadOnlyList<SaidaDoPasto>> SaidasAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var exatas = await conexao.QueryAsync<DateOnly>(
            "SELECT DISTINCT ate FROM lote_local WHERE area_id = @areaId AND ate IS NOT NULL", new { areaId });
        var contadas = await InformadasAsync(conexao, areaId);
        return [.. exatas.Select(d => new SaidaDoPasto(d, false)), .. contadas.Select(c => new SaidaDoPasto(c.Dia, true))];
    }

    /// <summary>O que o produtor contou em "Quando você tirou o gado?", da mais recente para a mais antiga.</summary>
    public async Task<IReadOnlyList<SaidaInformada>> InformadasAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await InformadasAsync(conexao, areaId);
    }

    private static async Task<IReadOnlyList<SaidaInformada>> InformadasAsync(Npgsql.NpgsqlConnection conexao, Guid areaId) =>
        [.. (await conexao.QueryAsync<(DateOnly Mes, string Parte)>(
            "SELECT mes, parte FROM saida_informada WHERE area_id = @areaId ORDER BY mes DESC, parte DESC", new { areaId }))
            .Select(s => new SaidaInformada(s.Mes, ValoresBanco.DoBanco<ParteDoMes>(s.Parte)))];

    /// <summary>Troca o que o produtor contou pelas respostas novas (vazio apaga: ele pode desistir de contar).</summary>
    public async Task SalvarInformadasAsync(Guid areaId, Guid usuarioId, IReadOnlyList<SaidaInformada> saidas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("DELETE FROM saida_informada WHERE area_id = @areaId", new { areaId }, transacao);
        foreach (var s in saidas.Distinct())
            await conexao.ExecuteAsync("""
                INSERT INTO saida_informada (area_id, mes, parte, usuario_id) VALUES (@areaId, @mes, @parte, @usuarioId)
                """, new { areaId, mes = s.Mes, parte = s.Parte.Banco(), usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>
    /// Guarda a faixa mostrada hoje para cada lote do pasto (uma por dia; se a conta mudar no mesmo dia, fica a
    /// última). Quando o lote sair do pasto, o banco grava a data real nela.
    /// </summary>
    public async Task RegistrarEstimativaAsync(Guid areaId, IEnumerable<Guid> lotes, DateOnly data, DateOnly de, DateOnly ate, int saidasUsadas,
        bool aproximada, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO estimativa_mudanca (area_id, lote_id, data, de, ate, saidas_usadas, aproximada)
            SELECT @areaId, lote, @data, @de, @ate, @saidasUsadas, @aproximada FROM unnest(@lotes) AS lote
            ON CONFLICT (area_id, lote_id, data) DO UPDATE
              SET de = excluded.de, ate = excluded.ate, saidas_usadas = excluded.saidas_usadas, aproximada = excluded.aproximada
              WHERE estimativa_mudanca.saida_real IS NULL
            """, new { areaId, lotes = lotes.ToArray(), data, de, ate, saidasUsadas, aproximada });
    }
}
