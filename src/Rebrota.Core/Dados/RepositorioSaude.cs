using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Saúde do rebanho: os registros de cada lote e os remédios guardados. Nada se apaga: o registro e o remédio saem com
/// exclusão lógica (cancelado_em), e a morte, que mexe na quantidade do lote, não se exclui (corrige-se o lote).
/// </summary>
public sealed class RepositorioSaude(FabricaConexao fabrica)
{
    private const string ColunasEvento = """
        e.id, e.lote_id AS LoteId, l.nome AS LoteNome, e.tipo, e.data, e.produto, e.dose, e.animais, e.custo, e.observacao, e.proxima_dose AS ProximaDose,
        e.carencia_dias AS CarenciaDias
        """;

    /// <summary>Os registros que valem da fazenda (os excluídos ficam de fora), do mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<EventoSaude>> EventosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaEvento>($"""
            SELECT {ColunasEvento} FROM evento_saude e JOIN lote l ON l.id = e.lote_id
            WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL
            ORDER BY e.data DESC, e.id DESC
            """, new { fazendaId });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    /// <summary>
    /// Grava o registro. A morte, na mesma transação e com o lote travado, baixa a quantidade (registrando a mudança como
    /// a edição do lote) ou, se morreram todos, encerra o lote com o motivo "morreram".
    /// </summary>
    /// <param name="envio">Código do formulário: enviado de novo (sem sinal, toque duplo), não grava outra vez.</param>
    /// <param name="carenciaDias">Dias de carência da bula (vacina, vermífugo e remédio): sem abate enquanto durar.</param>
    public async Task<ResultadoSaude> RegistrarAsync(Guid fazendaId, Guid loteId, TipoSaude tipo, DateOnly data, string? produto, string? dose,
        int? animais, decimal? custo, string? observacao, DateOnly? proximaDose, Guid usuarioId, Guid? envio = null, int? carenciaDias = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var quantidade = await conexao.QuerySingleOrDefaultAsync<int?>(
            "SELECT quantidade FROM lote WHERE id = @loteId AND fazenda_id = @fazendaId AND ativo FOR UPDATE", new { loteId, fazendaId }, transacao);
        if (envio is not null && await conexao.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM evento_saude WHERE lote_id = @loteId AND envio = @envio)", new { loteId, envio }, transacao))
            return ResultadoSaude.JaRegistrado;
        if (quantidade is null || (tipo == TipoSaude.Morte && animais > quantidade)) return ResultadoSaude.LoteMudou;

        await conexao.ExecuteAsync("""
            INSERT INTO evento_saude (fazenda_id, lote_id, tipo, data, produto, dose, animais, custo, observacao, proxima_dose, usuario_id, envio,
                                      carencia_dias)
            VALUES (@fazendaId, @loteId, @tipo, @data, @produto, @dose, @animais, @custo, @observacao, @proximaDose, @usuarioId, @envio, @carencia)
            """, new
        {
            fazendaId, loteId, tipo = tipo.Banco(), data, produto = Limpo(produto), dose = Limpo(dose), animais, custo,
            observacao = Limpo(observacao), proximaDose, usuarioId, envio, carencia = (short?)carenciaDias,
        }, transacao);

        var resultado = ResultadoSaude.Gravado;
        if (tipo == TipoSaude.Morte && animais is { } mortos)
        {
            if (mortos >= quantidade)
            {
                await conexao.ExecuteAsync("UPDATE lote_local SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
                await conexao.ExecuteAsync("UPDATE suplemento SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
                await conexao.ExecuteAsync("UPDATE lote SET ativo = false, encerrado_em = @data, motivo_encerramento = 'morreram' WHERE id = @loteId",
                    new { loteId, data }, transacao);
                resultado = ResultadoSaude.LoteEncerrado;
            }
            else
            {
                await conexao.ExecuteAsync("UPDATE lote SET quantidade = quantidade - @mortos WHERE id = @loteId", new { loteId, mortos }, transacao);
                await conexao.ExecuteAsync("""
                    INSERT INTO lote_alteracao (lote_id, campo, antes, depois, data, usuario_id)
                    VALUES (@loteId, 'quantidade', @antes, @depois, @data, @usuarioId)
                    """, new { loteId, antes = quantidade.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), depois = (quantidade.Value - mortos).ToString(System.Globalization.CultureInfo.InvariantCulture), data, usuarioId }, transacao);
            }
        }
        await transacao.CommitAsync(cancelamento);
        return resultado;
    }

    /// <summary>Exclui o registro (sai das listas e das contas, fica guardado). Falso se não é da fazenda, já saiu ou é morte.</summary>
    public async Task<bool> ExcluirAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE evento_saude SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND tipo <> 'morte'
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>Os remédios guardados (os que acabaram ficam de fora), do que vence primeiro para o sem validade.</summary>
    public async Task<IReadOnlyList<Remedio>> RemediosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaRemedio>("""
            SELECT id, nome, quantidade, validade FROM remedio
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL
            ORDER BY validade NULLS LAST, lower(nome)
            """, new { fazendaId })).Select(r => new Remedio(r.Id, r.Nome, r.Quantidade, r.Validade))];
    }

    /// <summary>Guarda o remédio. Falso quando este envio já tinha sido gravado.</summary>
    public async Task<bool> RegistrarRemedioAsync(Guid fazendaId, string nome, string? quantidade, DateOnly? validade, Guid usuarioId,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO remedio (fazenda_id, nome, quantidade, validade, usuario_id, envio)
            VALUES (@fazendaId, @nome, @quantidade, @validade, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, nome = nome.Trim(), quantidade = Limpo(quantidade), validade, usuarioId, envio }) == 1;
    }

    /// <summary>"Acabou" ou "joguei fora": sai da lista e fica guardado. Falso se não é da fazenda ou já tinha saído.</summary>
    public async Task<bool> RemedioAcabouAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE remedio SET cancelado_em = now(), cancelado_por = @usuarioId WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private sealed class LinhaRemedio
    {
        public long Id { get; init; }
        public string Nome { get; init; } = "";
        public string? Quantidade { get; init; }
        public DateOnly? Validade { get; init; }
    }

    private sealed class LinhaEvento
    {
        public long Id { get; init; }
        public Guid LoteId { get; init; }
        public string LoteNome { get; init; } = "";
        public string Tipo { get; init; } = "";
        public DateOnly Data { get; init; }
        public string? Produto { get; init; }
        public string? Dose { get; init; }
        public int? Animais { get; init; }
        public decimal? Custo { get; init; }
        public string? Observacao { get; init; }
        public DateOnly? ProximaDose { get; init; }
        public int? CarenciaDias { get; init; }

        public EventoSaude ParaDominio() =>
            new(Id, LoteId, LoteNome, ValoresBanco.DoBanco<TipoSaude>(Tipo), Data, Produto, Dose, Animais, Custo, Observacao, ProximaDose)
            { CarenciaDias = CarenciaDias };
    }
}
