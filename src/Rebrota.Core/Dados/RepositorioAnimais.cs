using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Animais do lote pelo brinco e as pesagens de cada um. Nada se apaga: o animal sai com saiu_em; a pesagem se corrige.</summary>
public sealed class RepositorioAnimais(FabricaConexao fabrica)
{
    private const string Colunas = """
        a.id, a.fazenda_id AS FazendaId, a.lote_id AS LoteId, a.brinco, a.sexo, a.raca, a.nascimento, a.saiu_em AS SaiuEm, a.saida_motivo AS SaidaMotivo
        """;

    public async Task<Animal?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaAnimal>($"SELECT {Colunas} FROM animal a WHERE a.id = @id", new { id });
        return linha?.ParaAnimal();
    }

    /// <summary>Os animais ativos do lote, pelo brinco, com a última pesagem que vale de cada um.</summary>
    public async Task<IReadOnlyList<AnimalNaLista>> DoLoteAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var animais = (await conexao.QueryAsync<LinhaAnimal>($"""
            SELECT {Colunas} FROM animal a WHERE a.lote_id = @loteId AND a.saiu_em IS NULL ORDER BY lower(a.brinco)
            """, new { loteId })).Select(l => l.ParaAnimal()).ToList();
        var pesagens = await PesagensDosAnimaisAsync(conexao, [.. animais.Select(a => a.Id)]);
        return [.. animais.Select(a => new AnimalNaLista(a, Servicos.ServicoAnimais.Validas(pesagens.Where(p => p.AnimalId == a.Id)) is { Count: > 0 } v ? v[0] : null))];
    }

    /// <summary>As pesagens (todas, com as corrigidas marcadas) dos animais ativos do lote.</summary>
    public async Task<IReadOnlyList<PesagemAnimal>> PesagensDoLoteAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var ids = (await conexao.QueryAsync<Guid>("SELECT id FROM animal WHERE lote_id = @loteId AND saiu_em IS NULL", new { loteId })).ToArray();
        return await PesagensDosAnimaisAsync(conexao, ids);
    }

    public async Task<IReadOnlyList<PesagemAnimal>> PesagensAsync(Guid animalId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await PesagensDosAnimaisAsync(conexao, [animalId]);
    }

    /// <summary>
    /// Cadastra o animal no lote. Devolve o id (o mesmo envio de novo devolve o já cadastrado) ou nulo quando o brinco já
    /// está em outro animal ativo da fazenda.
    /// </summary>
    public async Task<Guid?> CriarAsync(Guid fazendaId, Guid loteId, string brinco, SexoAnimal? sexo, string? raca, DateOnly? nascimento,
        Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        if (envio is not null && await conexao.ExecuteScalarAsync<Guid?>("SELECT id FROM animal WHERE fazenda_id = @fazendaId AND envio = @envio",
                new { fazendaId, envio }) is { } jaFeito)
            return jaFeito;
        try
        {
            return await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO animal (fazenda_id, lote_id, brinco, sexo, raca, nascimento, usuario_id, envio)
                VALUES (@fazendaId, @loteId, @brinco, @sexo, @raca, @nascimento, @usuarioId, @envio) RETURNING id
                """, new { fazendaId, loteId, brinco = brinco.Trim(), sexo = sexo?.Banco(), raca = Limpo(raca), nascimento, usuarioId, envio });
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName == "ux_animal_brinco")
        {
            return null;
        }
    }

    /// <summary>Corrige o cadastro (brinco, sexo, raça, nascimento) e o lote. Falso quando o brinco já é de outro animal ativo.</summary>
    public async Task<bool> EditarAsync(Guid fazendaId, Guid id, Guid loteId, string brinco, SexoAnimal? sexo, string? raca, DateOnly? nascimento,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            await conexao.ExecuteAsync("""
                UPDATE animal SET lote_id = @loteId, brinco = @brinco, sexo = @sexo, raca = @raca, nascimento = @nascimento
                WHERE id = @id AND fazenda_id = @fazendaId AND saiu_em IS NULL
                """, new { fazendaId, id, loteId, brinco = brinco.Trim(), sexo = sexo?.Banco(), raca = Limpo(raca), nascimento });
            return true;
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName == "ux_animal_brinco")
        {
            return false;
        }
    }

    /// <summary>Tira o animal do cadastro (vendido, morreu, outro). O histórico fica; o brinco fica livre.</summary>
    public async Task<bool> TirarAsync(Guid fazendaId, Guid id, DateOnly data, SaidaAnimal motivo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE animal SET saiu_em = @data, saida_motivo = @motivo WHERE id = @id AND fazenda_id = @fazendaId AND saiu_em IS NULL
            """, new { fazendaId, id, data, motivo = motivo.Banco() }) == 1;
    }

    /// <summary>Grava a pesagem (ou a correção de outra). Falso quando este envio já tinha sido gravado.</summary>
    public async Task<bool> PesarAsync(Guid fazendaId, Guid animalId, DateOnly data, decimal pesoKg, MetodoPesagem metodo, Guid usuarioId,
        long? corrige = null, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO pesagem_animal (fazenda_id, animal_id, data, peso_kg, metodo, corrige_id, usuario_id, envio)
            VALUES (@fazendaId, @animalId, @data, @pesoKg, @metodo, @corrige, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, animalId, data, pesoKg, metodo = metodo.Banco(), corrige, usuarioId, envio }) == 1;
    }

    private static async Task<IReadOnlyList<PesagemAnimal>> PesagensDosAnimaisAsync(NpgsqlConnection conexao, Guid[] ids)
    {
        if (ids.Length == 0) return [];
        var linhas = await conexao.QueryAsync<(long Id, Guid AnimalId, DateOnly Data, decimal PesoKg, string Metodo, long? CorrigeId, bool Corrigida)>("""
            SELECT p.id, p.animal_id, p.data, p.peso_kg, p.metodo, p.corrige_id,
                   EXISTS (SELECT 1 FROM pesagem_animal c WHERE c.corrige_id = p.id)
            FROM pesagem_animal p WHERE p.animal_id = ANY(@ids)
            ORDER BY p.data DESC, p.id DESC
            """, new { ids });
        return [.. linhas.Select(l => new PesagemAnimal(l.Id, l.AnimalId, l.Data, l.PesoKg, ValoresBanco.DoBanco<MetodoPesagem>(l.Metodo), l.CorrigeId, l.Corrigida))];
    }

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private sealed class LinhaAnimal
    {
        public Guid Id { get; init; }
        public Guid FazendaId { get; init; }
        public Guid LoteId { get; init; }
        public string Brinco { get; init; } = "";
        public string? Sexo { get; init; }
        public string? Raca { get; init; }
        public DateOnly? Nascimento { get; init; }
        public DateOnly? SaiuEm { get; init; }
        public string? SaidaMotivo { get; init; }

        public Animal ParaAnimal() => new(Id, FazendaId, LoteId, Brinco, Sexo is null ? null : ValoresBanco.DoBanco<SexoAnimal>(Sexo), Raca, Nascimento,
            SaiuEm, SaidaMotivo is null ? null : ValoresBanco.DoBanco<SaidaAnimal>(SaidaMotivo));
    }
}
