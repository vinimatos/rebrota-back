using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>A ficha das fontes de água, as medidas do sal e os pastos longe da água (tela Qualidade da água).</summary>
public sealed class RepositorioQualidadeAgua(FabricaConexao fabrica)
{
    /// <summary>A última ficha de cada fonte da fazenda.</summary>
    public async Task<IReadOnlyList<FichaDaFonte>> FichasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid? AreaId, long? EstruturaId, DateOnly Data, bool? GadoEntra, string? Cor, bool? BichoMorto,
            string? Bebedouro, bool? Piso, bool? Sombra)>("""
            SELECT DISTINCT ON (area_id, estrutura_id) area_id, estrutura_id, data, gado_entra, cor, bicho_morto, bebedouro, piso, sombra
            FROM ficha_fonte_agua WHERE fazenda_id = @fazendaId
            ORDER BY area_id, estrutura_id, data DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new FichaDaFonte(l.AreaId, l.EstruturaId, new FichaFonte(l.Data, l.GadoEntra,
            l.Cor is null ? null : ValoresBanco.DoBanco<CorAgua>(l.Cor), l.BichoMorto,
            l.Bebedouro is null ? null : ValoresBanco.DoBanco<EstadoBebedouro>(l.Bebedouro), l.Piso, l.Sombra)))];
    }

    /// <summary>Grava a ficha do dia (uma por fonte por dia: a de novo no mesmo dia troca a anterior).</summary>
    public async Task SalvarFichaAsync(Guid fazendaId, Guid? areaId, long? estruturaId, FichaFonte ficha, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        var conflito = areaId is not null ? "(area_id, data) WHERE area_id IS NOT NULL" : "(estrutura_id, data) WHERE estrutura_id IS NOT NULL";
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync($"""
            INSERT INTO ficha_fonte_agua (fazenda_id, area_id, estrutura_id, data, gado_entra, cor, bicho_morto, bebedouro, piso, sombra, usuario_id)
            VALUES (@fazendaId, @areaId, @estruturaId, @data, @gadoEntra, @cor, @bichoMorto, @bebedouro, @piso, @sombra, @usuarioId)
            ON CONFLICT {conflito} DO UPDATE SET gado_entra = EXCLUDED.gado_entra, cor = EXCLUDED.cor, bicho_morto = EXCLUDED.bicho_morto,
              bebedouro = EXCLUDED.bebedouro, piso = EXCLUDED.piso, sombra = EXCLUDED.sombra, usuario_id = EXCLUDED.usuario_id, atualizado_em = now()
            """, new
        {
            fazendaId, areaId, estruturaId, data = ficha.Data, gadoEntra = ficha.GadoEntra, cor = ficha.Cor?.Banco(), bichoMorto = ficha.BichoMorto,
            bebedouro = ficha.Bebedouro?.Banco(), piso = ficha.Piso, sombra = ficha.Sombra, usuarioId,
        });
    }

    /// <summary>As medidas do sal não excluídas, a mais nova primeiro.</summary>
    public async Task<IReadOnlyList<MedidaSal>> MedidasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(long Id, Guid? AreaId, long? EstruturaId, DateOnly Data, decimal Valor, string Unidade)>("""
            SELECT id, area_id, estrutura_id, data, valor, unidade FROM medida_sal_agua
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL
            ORDER BY data DESC, id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => new MedidaSal(l.Id, l.AreaId, l.EstruturaId, l.Data, l.Valor, ValoresBanco.DoBanco<UnidadeSal>(l.Unidade)))];
    }

    /// <summary>Guarda a medida. Falso: o mesmo envio já tinha chegado (reenvio da fila do celular).</summary>
    public async Task<bool> RegistrarMedidaAsync(Guid fazendaId, Guid? areaId, long? estruturaId, DateOnly data, decimal valor, UnidadeSal unidade,
        Guid usuarioId, Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO medida_sal_agua (fazenda_id, area_id, estrutura_id, data, valor, unidade, usuario_id, envio)
            VALUES (@fazendaId, @areaId, @estruturaId, @data, @valor, @unidade, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, areaId, estruturaId, data, valor, unidade = unidade.Banco(), usuarioId, envio }) == 1;
    }

    public async Task<bool> ExcluirMedidaAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE medida_sal_agua SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>Os lotes ativos e as fontes onde bebem (a principal e as outras).</summary>
    public async Task<IReadOnlyList<LoteNaFonte>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<(Guid Id, string Nome, string Categoria, Guid? Represa, long? Estrutura)>("""
            SELECT l.id, l.nome, l.categoria, l.represa_id, l.estrutura_agua_id FROM lote l WHERE l.fazenda_id = @fazendaId AND l.ativo
            UNION ALL
            SELECT l.id, l.nome, l.categoria, o.represa_id, o.estrutura_id
            FROM lote_agua_outra o JOIN lote l ON l.id = o.lote_id WHERE l.fazenda_id = @fazendaId AND l.ativo
            """, new { fazendaId })).ToList();
        return [.. linhas.GroupBy(l => l.Id).Select(g => new LoteNaFonte(g.Key, g.First().Nome, g.First().Categoria,
                [.. g.Select(l => new FonteDoLote(l.Represa, l.Estrutura)).Where(f => !f.Vazia).Distinct()]))
            .OrderBy(l => l.Nome, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// Os pastos (e caatinga, piquete) com parte a mais de <paramref name="metros"/> da água marcada no mapa: as represas
    /// ativas e as fontes da manutenção e bebedouros com o ponto marcado. Nulo: a fazenda não tem água nenhuma no mapa.
    /// A conta é no banco, sobre o elipsoide (a faixa de cada água em metros, a área em tarefas).
    /// </summary>
    public async Task<IReadOnlyList<PastoLongeDaAgua>?> PastosLongeDaAguaAsync(Guid fazendaId, int metros, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<(Guid? Id, string? Nome, int? Numero, decimal? Tarefas, decimal? Longe)>("""
            WITH agua AS (
              SELECT ST_Union(ST_SetSRID(ST_Buffer(g::geography, @metros)::geometry, 4674)) AS perto FROM (
                SELECT a.geom AS g FROM area a WHERE a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa
                UNION ALL
                SELECT e.ponto FROM estrutura e
                WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL AND e.ponto IS NOT NULL
                  AND e.tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada', 'bebedouro')
              ) fontes
            )
            SELECT p.id, p.nome, p.numero::int, p.tarefas,
                   coalesce(area_em_tarefas(ST_CollectionExtract(ST_Difference(p.geom, agua.perto), 3)), 0) AS longe
            FROM agua LEFT JOIN area p ON agua.perto IS NOT NULL AND p.fazenda_id = @fazendaId AND p.ativa
              AND p.tipo IN ('pasto', 'caatinga', 'piquete')
            """, new { fazendaId, metros })).ToList();
        // Sem água no mapa, a linha única do "agua" vem sem pasto
        if (linhas.All(l => l.Id is null) && !await TemAguaNoMapaAsync(conexao, fazendaId)) return null;
        return [.. linhas.Where(l => l.Id is not null && l.Longe >= RegraQualidadeAgua.TarefasLongeMinimas
                && l.Longe >= (l.Tarefas ?? 0) * RegraQualidadeAgua.FracaoLongeMinima)
            .Select(l => new PastoLongeDaAgua(l.Id!.Value, l.Nome!, l.Numero, l.Tarefas ?? 0, l.Longe!.Value))
            .OrderByDescending(l => l.TarefasLonge)];
    }

    private static async Task<bool> TemAguaNoMapaAsync(System.Data.Common.DbConnection conexao, Guid fazendaId) =>
        await conexao.ExecuteScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM area WHERE fazenda_id = @fazendaId AND tipo = 'represa' AND ativa)
                OR EXISTS (SELECT 1 FROM estrutura WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL AND ponto IS NOT NULL
                             AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada', 'bebedouro'))
            """, new { fazendaId });
}
