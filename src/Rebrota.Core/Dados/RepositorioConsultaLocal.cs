using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Pontos marcados na fazenda para achar o CAR (consulta pela localização). O ponto não muda nem se apaga (o banco
/// confere); só a busca anda. A distância de cada CAR até o ponto sai do PostGIS.
/// </summary>
public sealed class RepositorioConsultaLocal(FabricaConexao fabrica)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Grava o ponto; o mesmo envio de novo (reenvio do celular) devolve o já gravado e <c>Novo</c> falso.</summary>
    public async Task<(Guid Id, bool Novo)> CriarAsync(Guid usuarioId, PontoMarcado ponto, DateTimeOffset recebidoEm, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<Guid?>("""
            INSERT INTO consulta_local (usuario_id, envio, marcado_em, recebido_em, geom, precisao_m, nota)
            VALUES (@usuarioId, @envio, @marcadoEm, @recebidoEm, ST_SetSRID(ST_MakePoint(@lon, @lat), 4674), @precisao, @nota)
            ON CONFLICT (usuario_id, envio) DO NOTHING
            RETURNING id
            """, new
        {
            usuarioId, envio = ponto.Envio, marcadoEm = ponto.MarcadoEm, recebidoEm, lon = ponto.Lon, lat = ponto.Lat,
            precisao = ponto.PrecisaoM, nota = ponto.Nota,
        });
        if (id is { } novo) return (novo, true);
        return (await conexao.ExecuteScalarAsync<Guid>("SELECT id FROM consulta_local WHERE usuario_id = @usuarioId AND envio = @envio",
            new { usuarioId, envio = ponto.Envio }), false);
    }

    private const string Colunas = """
        id, usuario_id, marcado_em, recebido_em, ST_Y(geom) AS lat, ST_X(geom) AS lon, precisao_m, nota, situacao, motivo,
        candidatos::text AS candidatos, consulta_id, tentativas, processado_em
        """;

    public async Task<ConsultaLocal?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<Linha>($"SELECT {Colunas} FROM consulta_local WHERE id = @id", new { id });
        return linha?.Converter();
    }

    /// <summary>Os pontos da pessoa que ainda não viraram consulta, os mais novos primeiro.</summary>
    public async Task<IReadOnlyList<ConsultaLocal>> PendentesAsync(Guid usuarioId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT {Colunas} FROM consulta_local
            WHERE usuario_id = @usuarioId AND situacao <> 'consultado'
            ORDER BY recebido_em DESC LIMIT @limite
            """, new { usuarioId, limite });
        return [.. linhas.Select(l => l.Converter())];
    }

    /// <summary>
    /// A distância de cada imóvel até o ponto, em metros inteiros (geodésica): 0 com o ponto dentro do desenho (ou na
    /// linha), pelo menos 1 fora dele. O desenho do CAR passa pelo mesmo conserto da consulta (ST_MakeValid).
    /// </summary>
    public async Task<IReadOnlyDictionary<string, int>> DistanciasAsync(Ponto ponto, IReadOnlyList<ImovelSicar> imoveis, CancellationToken cancelamento = default)
    {
        if (imoveis.Count == 0) return new Dictionary<string, int>();
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(string Codigo, int Distancia)>("""
            SELECT x.codigo,
                   CASE WHEN ST_Intersects(l.geom, x.g) THEN 0
                        ELSE greatest(1, ceil(ST_Distance(l.geom::geography, x.g::geography)))::int END
            FROM (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4674) AS geom) l,
                 LATERAL (SELECT i.codigo, ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_SetSRID(ST_GeomFromGeoJSON(i.geometria), 4674)), 3)) AS g
                          FROM unnest(@codigos, @geometrias) AS i(codigo, geometria)) x
            WHERE NOT ST_IsEmpty(x.g)
            """, new { lon = ponto.Lon, lat = ponto.Lat, codigos = imoveis.Select(i => i.Codigo).ToArray(), geometrias = imoveis.Select(i => i.GeometriaGeoJson).ToArray() });
        return linhas.GroupBy(l => l.Codigo, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Min(l => l.Distancia), StringComparer.Ordinal);
    }

    /// <summary>
    /// Grava o resultado da busca. Só anda o que ainda não virou consulta: devolve falso se outra busca (toque duplo)
    /// chegou antes. <paramref name="buscou"/>: foi ao SICAR (conta para o limite por hora e nas tentativas).
    /// </summary>
    public async Task<bool> RegistrarAsync(Guid id, SituacaoLocal situacao, string? motivo, IReadOnlyList<CandidatoLocal>? candidatos,
        Guid? consultaId, bool buscou, DateTimeOffset agora, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE consulta_local
            SET situacao = @situacao, motivo = @motivo, candidatos = coalesce(@candidatos::jsonb, candidatos), consulta_id = @consultaId,
                tentativas = tentativas + CASE WHEN @buscou THEN 1 ELSE 0 END,
                processado_em = CASE WHEN @buscou THEN @agora ELSE processado_em END
            WHERE id = @id AND situacao <> 'consultado'
            """, new
        {
            id, situacao = situacao.Banco(), motivo = motivo is { Length: > 300 } m ? m[..300] : motivo,
            candidatos = candidatos is null ? null : JsonSerializer.Serialize(candidatos.Select(c => new CandidatoGravado(c.Codigo, c.Municipio, c.AreaHa, c.Status, c.DistanciaM)), Json),
            consultaId, buscou, agora,
        }) == 1;
    }

    /// <summary>
    /// Quantas buscas no SICAR pela localização a pessoa fez desde o instante (o limite por hora): as tentativas dos pontos
    /// buscados nesse tempo (o ponto buscado de novo conta de novo; as tentativas antigas dele também, o que só aperta).
    /// </summary>
    public async Task<int> BuscasDesdeAsync(Guid usuarioId, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>(
            "SELECT coalesce(sum(tentativas), 0) FROM consulta_local WHERE usuario_id = @usuarioId AND processado_em >= @desde", new { usuarioId, desde });
    }

    /// <summary>Os pontos que viraram esta consulta (ou a reaproveitaram), com a distância até o imóvel (0 dentro).</summary>
    public async Task<IReadOnlyList<LocalDaConsulta>> DaConsultaAsync(Guid consultaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LocalDaConsulta>("""
            SELECT l.marcado_em, l.recebido_em, ST_Y(l.geom) AS lat, ST_X(l.geom) AS lon, l.precisao_m, l.nota,
                   CASE WHEN ST_Intersects(l.geom, c.geom) THEN 0
                        ELSE greatest(1, round(ST_Distance(l.geom::geography, c.geom::geography)::numeric)) END AS distancia_m
            FROM consulta_local l JOIN consulta_car c ON c.id = l.consulta_id
            WHERE l.consulta_id = @consultaId
            ORDER BY l.marcado_em
            """, new { consultaId });
        return [.. linhas];
    }

    /// <summary>As consultas da pessoa que vieram de um ponto marcado (o selo "No local" em "Minhas consultas").</summary>
    public async Task<IReadOnlySet<Guid>> ConsultasNoLocalAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QueryAsync<Guid>(
            "SELECT DISTINCT consulta_id FROM consulta_local WHERE usuario_id = @usuarioId AND consulta_id IS NOT NULL", new { usuarioId })).ToHashSet();
    }

    /// <summary>Como cada candidato vai no jsonb (codigo, municipio, area_ha, status, distancia_m).</summary>
    private sealed record CandidatoGravado(string Codigo, string? Municipio, decimal? AreaHa, string? Status, int DistanciaM);

    private sealed class Linha
    {
        public Guid Id { get; init; }
        public Guid UsuarioId { get; init; }
        public DateTimeOffset MarcadoEm { get; init; }
        public DateTimeOffset RecebidoEm { get; init; }
        public double Lat { get; init; }
        public double Lon { get; init; }
        public int PrecisaoM { get; init; }
        public string? Nota { get; init; }
        public string Situacao { get; init; } = "";
        public string? Motivo { get; init; }
        public string? Candidatos { get; init; }
        public Guid? ConsultaId { get; init; }
        public int Tentativas { get; init; }
        public DateTimeOffset? ProcessadoEm { get; init; }

        public ConsultaLocal Converter() => new()
        {
            Id = Id, UsuarioId = UsuarioId, MarcadoEm = MarcadoEm, RecebidoEm = RecebidoEm, Lat = Lat, Lon = Lon, PrecisaoM = PrecisaoM,
            Nota = Nota, Situacao = ValoresBanco.DoBanco<SituacaoLocal>(Situacao), Motivo = Motivo,
            Candidatos = Candidatos is null ? []
                : [.. (JsonSerializer.Deserialize<List<CandidatoGravado>>(Candidatos, Json) ?? [])
                    .Select(c => new CandidatoLocal(c.Codigo, c.Municipio, c.AreaHa, c.Status, c.DistanciaM))],
            ConsultaId = ConsultaId, Tentativas = Tentativas, ProcessadoEm = ProcessadoEm,
        };
    }
}
