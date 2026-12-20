using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// As respostas do produtor sobre a comida do lote: "Nada no cocho, só pasto" (<c>lote.so_pasto_desde</c>) e a troca
/// combinada para quando a comida de agora acabar (<c>lote_troca_de_comida</c>). O que o lote come continua em
/// <c>suplemento</c> (<see cref="RepositorioGado"/>).
/// </summary>
public sealed class RepositorioComidaDoLote(FabricaConexao fabrica)
{
    /// <summary>Os lotes ativos da fazenda que o produtor disse que estão só no pasto.</summary>
    public async Task<IReadOnlySet<Guid>> SoPastoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QueryAsync<Guid>(
            "SELECT id FROM lote WHERE fazenda_id = @fazendaId AND ativo AND so_pasto_desde IS NOT NULL", new { fazendaId })).ToHashSet();
    }

    /// <summary>"Nada no cocho, só pasto". Falso se o lote não é ativo ou já come alguma coisa lançada.</summary>
    public async Task<bool> MarcarSoPastoAsync(Guid loteId, DateOnly hoje, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE lote SET so_pasto_desde = @hoje
            WHERE id = @loteId AND ativo AND so_pasto_desde IS NULL
              AND NOT EXISTS (SELECT 1 FROM suplemento s WHERE s.lote_id = lote.id AND s.ate IS NULL AND s.desde <= @hoje)
            """, new { loteId, hoje }) == 1;
    }

    /// <summary>As trocas combinadas (e as recusadas) dos lotes ativos da fazenda, cuja comida de agora não foi corrigida para fora.</summary>
    public async Task<IReadOnlyList<TrocaDeComida>> TrocasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaTroca>("""
            SELECT t.id, t.lote_id, t.depois_de, t.tipo, t.nome, t.kg_dia_por_animal, t.preco_kg, t.tem_ureia, t.perguntar_a_partir, t.feita_em
            FROM lote_troca_de_comida t JOIN lote l ON l.id = t.lote_id
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY t.id
            """, new { fazendaId });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    /// <summary>
    /// Combina a troca (ou, com <paramref name="novo"/> nulo, guarda que o lote não troca) para quando a comida
    /// <paramref name="depoisDe"/> do lote acabar. Responder de novo substitui a resposta. Falso se o registro não é do
    /// lote ou já foi encerrado.
    /// </summary>
    public async Task<bool> CombinarTrocaAsync(Guid loteId, long depoisDe, Suplemento? novo, DateOnly perguntarAPartir,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO lote_troca_de_comida (lote_id, depois_de, tipo, nome, kg_dia_por_animal, preco_kg, tem_ureia, perguntar_a_partir)
            SELECT @loteId, s.id, @tipo, @nome, @kg, @preco, @temUreia, @perguntarAPartir
            FROM suplemento s WHERE s.id = @depoisDe AND s.lote_id = @loteId AND s.ate IS NULL
            ON CONFLICT (depois_de) DO UPDATE SET tipo = EXCLUDED.tipo, nome = EXCLUDED.nome, kg_dia_por_animal = EXCLUDED.kg_dia_por_animal,
                preco_kg = EXCLUDED.preco_kg, tem_ureia = EXCLUDED.tem_ureia, perguntar_a_partir = EXCLUDED.perguntar_a_partir, feita_em = NULL
            """, new
        {
            loteId, depoisDe, tipo = novo?.Tipo.Banco(), nome = novo?.Nome, kg = novo?.KgDiaPorAnimal, preco = novo?.PrecoKg,
            temUreia = novo?.TemUreia, perguntarAPartir,
        }) == 1;
    }

    /// <summary>"Ainda não": a pergunta "Acabou?" volta em <paramref name="data"/>.</summary>
    public async Task<bool> AdiarAsync(Guid loteId, long trocaId, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "UPDATE lote_troca_de_comida SET perguntar_a_partir = @data WHERE id = @trocaId AND lote_id = @loteId AND feita_em IS NULL AND tipo IS NOT NULL",
            new { loteId, trocaId, data }) == 1;
    }

    /// <summary>
    /// Faz a troca combinada a partir de <paramref name="desde"/>, numa transação: encerra a comida de agora (se ainda está
    /// em uso), começa a nova e marca a troca como feita. Falso se a troca não é do lote, já foi feita ou foi recusada, ou
    /// se a comida de agora começou depois de <paramref name="desde"/>.
    /// </summary>
    public async Task<bool> FazerTrocaAsync(Guid loteId, long trocaId, DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("SELECT 1 FROM lote WHERE id = @loteId FOR UPDATE", new { loteId }, transacao);
        var troca = await conexao.QuerySingleOrDefaultAsync<LinhaTroca>("""
            SELECT id, lote_id, depois_de, tipo, nome, kg_dia_por_animal, preco_kg, tem_ureia, perguntar_a_partir, feita_em
            FROM lote_troca_de_comida WHERE id = @trocaId AND lote_id = @loteId
            """, new { trocaId, loteId }, transacao);
        if (troca?.ParaDominio() is not { Pendente: true } t) return false;
        var comecou = await conexao.ExecuteScalarAsync<DateOnly?>("SELECT desde FROM suplemento WHERE id = @id", new { id = t.DepoisDe }, transacao);
        if (comecou is not { } inicio || inicio > desde) return false;
        await conexao.ExecuteAsync("UPDATE suplemento SET ate = @desde WHERE id = @id AND ate IS NULL", new { id = t.DepoisDe, desde }, transacao);
        await conexao.ExecuteAsync("""
            INSERT INTO suplemento (lote_id, tipo, nome, kg_dia_por_animal, preco_kg, desde, tem_ureia)
            VALUES (@loteId, @tipo, @nome, @kg, @preco, @desde, @temUreia)
            """, new { loteId, tipo = t.Tipo!.Value.Banco(), nome = t.Nome, kg = t.KgDiaPorAnimal, preco = t.PrecoKg, desde, temUreia = t.TemUreia },
            transacao);
        await conexao.ExecuteAsync("UPDATE lote_troca_de_comida SET feita_em = @desde WHERE id = @trocaId", new { trocaId, desde }, transacao);
        await conexao.ExecuteAsync("UPDATE lote SET so_pasto_desde = NULL WHERE id = @loteId", new { loteId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return true;
    }

    // O tipo vem do banco com sublinhado (proteico_energetico), que o Dapper não converte em enum sozinho
    private sealed class LinhaTroca
    {
        public long Id { get; init; }
        public Guid LoteId { get; init; }
        public long DepoisDe { get; init; }
        public string? Tipo { get; init; }
        public string? Nome { get; init; }
        public decimal? KgDiaPorAnimal { get; init; }
        public decimal? PrecoKg { get; init; }
        public bool? TemUreia { get; init; }
        public DateOnly PerguntarAPartir { get; init; }
        public DateOnly? FeitaEm { get; init; }

        public TrocaDeComida ParaDominio() => new(Id, LoteId, DepoisDe, Tipo is null ? null : ValoresBanco.DoBanco<TipoSuplemento>(Tipo), Nome,
            KgDiaPorAnimal, PrecoKg, TemUreia, PerguntarAPartir, FeitaEm);
    }
}
