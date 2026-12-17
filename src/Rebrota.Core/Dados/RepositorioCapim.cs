using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Medida do capim e corte de 1 m², com a foto guardada no banco (como a do retorno de campo).</summary>
public sealed class RepositorioCapim(FabricaConexao fabrica)
{
    public async Task<IReadOnlyList<MedidaCapim>> MedidasAsync(Guid areaId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<(long Id, DateOnly Data, string Altura, bool TemFoto, string? Cobertura, string? Estado)>("""
            SELECT id, data, altura, foto IS NOT NULL, cobertura, estado FROM medida_capim
            WHERE area_id = @areaId ORDER BY data DESC, id DESC LIMIT @limite
            """, new { areaId, limite })).Select(m => new MedidaCapim(m.Id, m.Data, ValoresBanco.DoBanco<AlturaCapim>(m.Altura), m.TemFoto,
                m.Cobertura is { } c ? ValoresBanco.DoBanco<CoberturaDoChao>(c) : null, m.Estado is { } e ? ValoresBanco.DoBanco<EstadoDoCapim>(e) : null))];
    }

    /// <summary>
    /// A medida do capim na escala única (até onde chega, quanto do chão cobre e como está), venha ela da tela do pasto ou
    /// da lotação, numa transação só: em <c>medida_capim</c> (o lembrete de 15 dias e a calibração com os cortes, com o
    /// lote que estava no pasto e a foto) e em <c>area_forragem</c> com origem "altura" (a conta da lotação, com a faixa
    /// estimada; a ponta de baixo é a que a conta usa). O mesmo envio grava uma vez só nas duas.
    /// </summary>
    /// <returns>O número da medida; nulo quando este envio já tinha sido gravado ou a área não é da fazenda.</returns>
    public async Task<long?> RegistrarMedidaDoCapimAsync(Guid fazendaId, Guid areaId, DateOnly data, AlturaCapim altura, CoberturaDoChao cobertura,
        EstadoDoCapim estado, CapimPelaAltura estimativa, Guid? loteId, FotoRetorno? foto, string? observacao, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var valores = new
        {
            fazendaId, areaId, data, altura = altura.Banco(), cobertura = cobertura.Banco(), estado = estado.Banco(), loteId,
            tipo = foto?.Tipo, conteudo = foto?.Conteudo, usuarioId, envio, de = estimativa.De, ate = estimativa.Ate,
            observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
        };
        var id = await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO medida_capim (area_id, data, altura, cobertura, estado, lote_id, foto_tipo, foto, usuario_id, envio)
            SELECT a.id, @data, @altura, @cobertura, @estado, @loteId, @tipo, @conteudo, @usuarioId, @envio
            FROM area a WHERE a.id = @areaId AND a.fazenda_id = @fazendaId
            ON CONFLICT DO NOTHING RETURNING id
            """, valores, transacao);
        if (id is null)
        {
            await transacao.RollbackAsync(cancelamento);
            return null;
        }
        await conexao.ExecuteAsync("""
            INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, kg_ate, observacao, usuario_id, envio, origem, altura, cobertura, estado)
            VALUES (@areaId, @data, @de, @ate, @observacao, @usuarioId, @envio, 'altura', @altura, @cobertura, @estado)
            ON CONFLICT DO NOTHING
            """, valores, transacao);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>Só a altura, sem a cobertura e o estado (como as medidas de antes da escala única; usada nos testes e cenários).</summary>
    /// <param name="envio">Código do formulário: enviado de novo, não grava outra vez.</param>
    /// <returns>O número da medida; nulo quando este envio já tinha sido gravado.</returns>
    public async Task<long?> RegistrarMedidaAsync(Guid areaId, DateOnly data, AlturaCapim altura, Guid? loteId, FotoRetorno? foto, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO medida_capim (area_id, data, altura, lote_id, foto_tipo, foto, usuario_id, envio)
            VALUES (@areaId, @data, @altura, @loteId, @tipo, @conteudo, @usuarioId, @envio)
            ON CONFLICT DO NOTHING RETURNING id
            """, new { areaId, data, altura = altura.Banco(), loteId, tipo = foto?.Tipo, conteudo = foto?.Conteudo, usuarioId, envio });
    }

    /// <summary>Os cortes de 1 m² com peso seco dos pastos ativos da fazenda (os que servem para calibrar o satélite).</summary>
    public async Task<IReadOnlyList<(Guid AreaId, CorteCapim Corte)>> CortesSecosDaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaCorte>("""
            SELECT c.area_id, c.id, c.data, c.peso_kg, c.observacao, c.foto IS NOT NULL AS tem_foto, c.seco_m2_g, c.amostra_verde_g, c.amostra_seca_g
            FROM corte_capim c JOIN area a ON a.id = c.area_id
            WHERE a.fazenda_id = @fazendaId AND a.ativa
              AND (c.seco_m2_g IS NOT NULL OR (c.amostra_verde_g IS NOT NULL AND c.amostra_seca_g IS NOT NULL))
            ORDER BY c.data
            """, new { fazendaId });
        return [.. linhas.Select(l => (l.AreaId, new CorteCapim(l.Id, l.Data, l.PesoKg, l.Observacao, l.TemFoto, l.SecoM2G, l.AmostraVerdeG, l.AmostraSecaG)))];
    }

    private sealed class LinhaCorte
    {
        public Guid AreaId { get; init; }
        public long Id { get; init; }
        public DateOnly Data { get; init; }
        public decimal PesoKg { get; init; }
        public string? Observacao { get; init; }
        public bool TemFoto { get; init; }
        public decimal? SecoM2G { get; init; }
        public decimal? AmostraVerdeG { get; init; }
        public decimal? AmostraSecaG { get; init; }
    }

    public async Task<IReadOnlyList<CorteCapim>> CortesAsync(Guid areaId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<CorteCapim>("""
            SELECT id, data, peso_kg AS PesoKg, observacao, foto IS NOT NULL AS TemFoto,
                   seco_m2_g AS SecoM2G, amostra_verde_g AS AmostraVerdeG, amostra_seca_g AS AmostraSecaG
            FROM corte_capim WHERE area_id = @areaId ORDER BY data DESC, id DESC LIMIT @limite
            """, new { areaId, limite })];
    }

    /// <param name="envio">Código do formulário: enviado de novo, não grava outra vez.</param>
    /// <returns>O número do corte; nulo quando este envio já tinha sido gravado.</returns>
    /// <param name="pesoSeco">O peso seco em gramas, opcional (sem ele, o corte fica só com o peso verde, como sempre).</param>
    public async Task<long?> RegistrarCorteAsync(Guid areaId, DateOnly data, decimal pesoKg, string? observacao, FotoRetorno? foto, Guid usuarioId,
        Guid? envio = null, PesoSecoDoCorte? pesoSeco = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            INSERT INTO corte_capim (area_id, data, peso_kg, observacao, foto_tipo, foto, usuario_id, envio, seco_m2_g, amostra_verde_g, amostra_seca_g)
            VALUES (@areaId, @data, @pesoKg, @observacao, @tipo, @conteudo, @usuarioId, @envio, @secoM2G, @amostraVerdeG, @amostraSecaG)
            ON CONFLICT DO NOTHING RETURNING id
            """, new { areaId, data, pesoKg, observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
                tipo = foto?.Tipo, conteudo = foto?.Conteudo, usuarioId, envio,
                secoM2G = pesoSeco?.SecoM2G, amostraVerdeG = pesoSeco?.AmostraVerdeG, amostraSecaG = pesoSeco?.AmostraSecaG });
    }

    /// <summary>A foto de uma medida ("medida") ou de um corte ("corte") desta área (nula: 404).</summary>
    public async Task<FotoRetorno?> FotoAsync(string de, long id, Guid areaId, CancellationToken cancelamento = default)
    {
        var tabela = de switch { "medida" => "medida_capim", "corte" => "corte_capim", _ => null };
        if (tabela is null) return null;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<(string? Tipo, byte[]? Conteudo)>(
            $"SELECT foto_tipo, foto FROM {tabela} WHERE id = @id AND area_id = @areaId", new { id, areaId });
        return linha is { Tipo: { } tipo, Conteudo: { } conteudo } ? new FotoRetorno(tipo, conteudo) : null;
    }
}
