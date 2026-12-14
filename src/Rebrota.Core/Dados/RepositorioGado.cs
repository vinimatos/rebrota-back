using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Lotes e onde eles estão. Nada é apagado: mudar de área fecha o registro aberto e abre outro (o banco
/// recusa qualquer outra alteração no histórico). Quem pode ver cada lote é decidido na página
/// (<see cref="ServicoGado.PodeVerDados"/>), a partir da fazenda do lote.
/// </summary>
public sealed class RepositorioGado(FabricaConexao fabrica)
{
    private const string ColunasLote =
        "l.id, l.fazenda_id, l.nome, l.categoria, l.finalidade, l.quantidade, l.peso_medio_kg, l.data_peso, l.ativo, l.criado_em, l.encerrado_em, l.motivo_encerramento";

    // Lote com o lugar aberto e o peso mais recente conhecido: a última pesagem, ou o peso do cadastro
    // se ele for mais novo (ou se não houver pesagem)
    private const string ConsultaResumo = """
        SELECT l.id, l.fazenda_id, l.nome, l.categoria, l.finalidade, l.quantidade, l.criado_em,
               ll.area_id, a.nome AS area_nome, ll.curral_id, cu.nome AS curral_nome, ll.desde,
               CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.peso_medio_kg ELSE l.peso_medio_kg END AS peso_kg,
               CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.data ELSE l.data_peso END AS data_peso
        FROM lote l
        LEFT JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
        LEFT JOIN area a ON a.id = ll.area_id
        LEFT JOIN curral cu ON cu.id = ll.curral_id
        LEFT JOIN LATERAL (
          SELECT data, peso_medio_kg FROM pesagem pp
          WHERE pp.lote_id = l.id AND NOT pp.anula AND NOT EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = pp.id)
          ORDER BY data DESC, id DESC LIMIT 1
        ) p ON true
        """;

    public async Task<IReadOnlyList<LoteResumo>> ListarDaFazendaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LoteResumo>($"""
            {ConsultaResumo}
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY lower(l.nome)
            """, new { fazendaId })];
    }

    public async Task<Lote?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Lote>($"SELECT {ColunasLote} FROM lote l WHERE l.id = @id", new { id });
    }

    public async Task<LoteResumo?> ResumoAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<LoteResumo>($"{ConsultaResumo} WHERE l.id = @id", new { id });
    }

    /// <summary>Onde o lote esteve, do lugar mais antigo para o atual.</summary>
    /// <summary>Onde cada lote esteve, por lote (para a linha do tempo da fazenda).</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<LoteLocal>>> LocaisDosLotesAsync(IEnumerable<Guid> loteIds, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LoteLocal>("""
            SELECT ll.id, ll.lote_id, ll.area_id, a.nome AS area_nome, ll.curral_id, cu.nome AS curral_nome, ll.desde, ll.ate
            FROM lote_local ll LEFT JOIN area a ON a.id = ll.area_id LEFT JOIN curral cu ON cu.id = ll.curral_id
            WHERE ll.lote_id = ANY(@ids)
            ORDER BY ll.desde, ll.id
            """, new { ids = loteIds.ToArray() });
        return linhas.GroupBy(l => l.LoteId).ToDictionary(g => g.Key, g => (IReadOnlyList<LoteLocal>)[.. g]);
    }

    public async Task<IReadOnlyList<LoteLocal>> LocaisAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LoteLocal>("""
            SELECT ll.id, ll.lote_id, ll.area_id, a.nome AS area_nome, ll.curral_id, cu.nome AS curral_nome, ll.desde, ll.ate
            FROM lote_local ll LEFT JOIN area a ON a.id = ll.area_id LEFT JOIN curral cu ON cu.id = ll.curral_id
            WHERE ll.lote_id = @loteId
            ORDER BY ll.desde, ll.id
            """, new { loteId })];
    }

    /// <summary>
    /// Os períodos de cada lote em cada pasto da fazenda que ainda estavam abertos em <paramref name="desde"/> ou
    /// começaram depois (para "O que mudou": gado ou descanso entre duas fotos). Inclui os lotes encerrados.
    /// </summary>
    public async Task<IReadOnlyList<OcupacaoDaArea>> OcupacoesAsync(Guid fazendaId, DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid AreaId, string Lote, int Quantidade, DateOnly Desde, DateOnly? Ate)>("""
            SELECT ll.area_id, l.nome AS lote, l.quantidade, ll.desde, ll.ate
            FROM lote_local ll JOIN lote l ON l.id = ll.lote_id
            WHERE l.fazenda_id = @fazendaId AND ll.area_id IS NOT NULL
              -- Também os que saíram antes: dizem há quantos dias o pasto descansa
              AND (ll.ate IS NULL OR ll.ate >= @desde - 365)
            ORDER BY ll.desde, ll.id
            """, new { fazendaId, desde });
        return [.. linhas.Select(l => new OcupacaoDaArea(l.AreaId, l.Lote, l.Quantidade, l.Desde, l.Ate))];
    }

    /// <summary>Lotes ativos que estão agora em cada área (para as UA e as frases do painel).</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<LoteParaLotacao>>> NasAreasAsync(IEnumerable<Guid> areaIds,
        CancellationToken cancelamento = default)
    {
        var ids = areaIds.ToArray();
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid AreaId, int Quantidade, decimal? PesoKg)>($"""
            SELECT r.area_id, r.quantidade, r.peso_kg
            FROM ({ConsultaResumo} WHERE l.ativo) r
            WHERE r.area_id = ANY(@ids)
            """, new { ids });
        var porArea = linhas.GroupBy(l => l.AreaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<LoteParaLotacao>)[.. g.Select(l => new LoteParaLotacao(l.Quantidade, l.PesoKg))]);
        return ids.ToDictionary(id => id, id => porArea.GetValueOrDefault(id) ?? []);
    }

    public async Task<bool> NomeEmUsoAsync(Guid fazendaId, string nome, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM lote WHERE fazenda_id = @fazendaId AND ativo AND lower(btrim(nome)) = lower(btrim(@nome)))",
            new { fazendaId, nome });
    }

    /// <summary>Cria o lote e o primeiro lugar dele (área escolhida, ou "não sei"), a partir de <paramref name="hoje"/>.</summary>
    public async Task<Guid> CriarAsync(Guid fazendaId, string nome, CategoriaLote categoria, int quantidade, decimal? pesoKg,
        Guid? areaId, DateOnly hoje, FinalidadeLote finalidade = FinalidadeLote.Corte, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO lote (fazenda_id, nome, categoria, finalidade, quantidade, peso_medio_kg, data_peso)
            VALUES (@fazendaId, @nome, @categoria, @finalidade, @quantidade, @pesoKg, @dataPeso)
            RETURNING id
            """, new { fazendaId, nome = nome.Trim(), categoria = categoria.Banco(), finalidade = finalidade.Ajustar(categoria).Banco(), quantidade, pesoKg, dataPeso = pesoKg is null ? (DateOnly?)null : hoje },
            transacao);
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@id, @areaId, @hoje)",
            new { id, areaId, hoje }, transacao);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>Este envio (código do formulário) já mudou o lote de lugar: enviado de novo, não muda outra vez.</summary>
    public async Task<bool> MudancaJaGravadaAsync(Guid loteId, Guid envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM lote_local WHERE lote_id = @loteId AND envio = @envio)",
            new { loteId, envio });
    }

    /// <summary>Grava a mudança de área numa transação: fecha o lugar aberto e abre o novo.</summary>
    /// <param name="envio">Código do formulário; o índice único recusa a mesma mudança gravada duas vezes.</param>
    public async Task MudarDeAreaAsync(Guid loteId, MudancaDeArea mudanca, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        // Uma mudança por vez no mesmo lote
        await conexao.ExecuteAsync("SELECT 1 FROM lote WHERE id = @loteId FOR UPDATE", new { loteId }, transacao);
        if (mudanca.FecharLocalId is { } fechar)
        {
            var fechados = await conexao.ExecuteAsync(
                "UPDATE lote_local SET ate = @data WHERE id = @fechar AND lote_id = @loteId AND ate IS NULL",
                new { fechar, loteId, data = mudanca.Data }, transacao);
            if (fechados != 1) throw new InvalidOperationException("O lugar do lote mudou enquanto a mudança era gravada.");
        }
        await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, curral_id, desde, envio) VALUES (@loteId, @areaId, @curralId, @data, @envio)",
            new { loteId, areaId = mudanca.NovaAreaId, curralId = mudanca.NovoCurralId, data = mudanca.Data, envio }, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    // ------------------------------------------------------------------ pesagem e ração (Bloco B)

    public async Task<IReadOnlyList<Pesagem>> PesagensAsync(Guid loteId, CancellationToken cancelamento = default) =>
        (await PesagensDosLotesAsync([loteId], cancelamento)).GetValueOrDefault(loteId) ?? [];

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Pesagem>>> PesagensDosLotesAsync(IEnumerable<Guid> loteIds,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaPesagem>("""
            SELECT id, lote_id, data, peso_medio_kg, qtd_animais FROM pesagem p
            WHERE lote_id = ANY(@ids) AND NOT p.anula AND NOT EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = p.id)
            ORDER BY data, id
            """, new { ids = loteIds.ToArray() });
        return linhas.GroupBy(l => l.LoteId).ToDictionary(g => g.Key,
            g => (IReadOnlyList<Pesagem>)[.. g.Select(l => new Pesagem(l.Data, l.PesoMedioKg, l.QtdAnimais, l.Id))]);
    }

    /// <param name="corrige">Pesagem que esta corrige (a antiga fica guardada e sai das contas).</param>
    /// <param name="envio">Código do formulário: enviado de novo (sem sinal, toque duplo), não grava outra vez.</param>
    /// <returns>Falso se a pesagem a corrigir já tinha sido corrigida por outra, ou se este envio já tinha sido gravado.</returns>
    public async Task<bool> RegistrarPesagemAsync(Guid loteId, DateOnly data, decimal pesoMedioKg, int qtdAnimais, Guid usuarioId,
        long? corrige = null, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id, corrige_id, envio)
            VALUES (@loteId, @data, @pesoMedioKg, @qtdAnimais, @usuarioId, @corrige, @envio)
            ON CONFLICT DO NOTHING
            """, new { loteId, data, pesoMedioKg, qtdAnimais, usuarioId, corrige, envio }) == 1;
    }

    public async Task<IReadOnlyList<Suplemento>> SuplementosAsync(Guid loteId, CancellationToken cancelamento = default) =>
        (await SuplementosDosLotesAsync([loteId], cancelamento)).GetValueOrDefault(loteId) ?? [];

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Suplemento>>> SuplementosDosLotesAsync(IEnumerable<Guid> loteIds,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaSuplemento>("""
            SELECT id, lote_id, tipo, nome, kg_dia_por_animal, preco_kg, desde, ate, protocolo_id, kg_dia_lote, kg_saco
            FROM suplemento WHERE lote_id = ANY(@ids) AND (ate IS NULL OR ate > desde)
            ORDER BY desde, id
            """, new { ids = loteIds.ToArray() });
        return linhas.GroupBy(l => l.LoteId).ToDictionary(g => g.Key, g => (IReadOnlyList<Suplemento>)[.. g.Select(l => l.ParaDominio())]);
    }

    /// <summary>
    /// Começa a dar um suplemento. Com <paramref name="trocar"/>, é troca: o registro em uso é encerrado
    /// na mesma data, na mesma transação (nada é sobrescrito).
    /// </summary>
    /// <returns>Falso se o registro a trocar já não estava em uso (ou é de outro lote) ou se a data é anterior ao início dele.</returns>
    public Task<bool> ComecarSuplementoAsync(Guid loteId, TipoSuplemento tipo, string? nome, decimal kgDiaPorAnimal, decimal? precoKg,
        DateOnly desde, long? trocar, CancellationToken cancelamento = default) =>
        ComecarSuplementosAsync(loteId, [new NovoSuplemento(tipo, nome, kgDiaPorAnimal, precoKg)], desde, trocar, null, cancelamento);

    /// <summary>Este envio (código do formulário) já registrou o que o lote come: enviado de novo, não grava outra vez.</summary>
    public async Task<bool> SuplementoJaGravadoAsync(Guid loteId, Guid envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM suplemento WHERE lote_id = @loteId AND envio = @envio)",
            new { loteId, envio });
    }

    /// <summary>
    /// Começa a dar um ou mais suplementos de uma vez (sal mineral, proteinado, silagem…). Com
    /// <paramref name="trocar"/>, é troca: o registro em uso é encerrado na mesma data e os novos entram no lugar.
    /// </summary>
    /// <param name="envio">Código do formulário: o mesmo envio gravado antes (com o lote travado) não grava de novo.</param>
    public async Task<bool> ComecarSuplementosAsync(Guid loteId, IReadOnlyList<NovoSuplemento> itens, DateOnly desde, long? trocar,
        Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("SELECT 1 FROM lote WHERE id = @loteId FOR UPDATE", new { loteId }, transacao);
        if (envio is not null && await conexao.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM suplemento WHERE lote_id = @loteId AND envio = @envio)", new { loteId, envio }, transacao))
            return true;
        if (trocar is { } id && await conexao.ExecuteAsync(
                "UPDATE suplemento SET ate = @desde WHERE id = @id AND lote_id = @loteId AND ate IS NULL AND desde <= @desde",
                new { id, loteId, desde }, transacao) != 1)
            return false;
        foreach (var item in itens)
            await conexao.ExecuteAsync("""
                INSERT INTO suplemento (lote_id, tipo, nome, kg_dia_por_animal, preco_kg, desde, protocolo_id, envio, kg_dia_lote, kg_saco)
                VALUES (@loteId, @tipo, @nome, @kgDiaPorAnimal, @precoKg, @desde, @protocoloId, @envio, @kgDiaLote, @kgSaco)
                """, new
            {
                loteId, tipo = item.Tipo.Banco(), nome = string.IsNullOrWhiteSpace(item.Nome) ? null : item.Nome.Trim(),
                kgDiaPorAnimal = item.KgDiaPorAnimal, precoKg = item.PrecoKg, desde, protocoloId = item.ProtocoloId, envio,
                kgDiaLote = item.KgDiaDoLote, kgSaco = item.KgSaco,
            }, transacao);
        await transacao.CommitAsync(cancelamento);
        return true;
    }

    /// <summary>Parou de dar: encerra o registro em uso na data. Falso se ele já não estava em uso ou a data é anterior ao início.</summary>
    public async Task<bool> PararSuplementoAsync(Guid loteId, long id, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "UPDATE suplemento SET ate = @data WHERE id = @id AND lote_id = @loteId AND ate IS NULL AND desde <= @data",
            new { id, loteId, data }) == 1;
    }

    private sealed class LinhaPesagem
    {
        public long Id { get; init; }
        public Guid LoteId { get; init; }
        public DateOnly Data { get; init; }
        public decimal PesoMedioKg { get; init; }
        public int QtdAnimais { get; init; }
    }

    // O tipo vem do banco com sublinhado (proteico_energetico), que o Dapper não converte em enum sozinho
    private sealed class LinhaSuplemento
    {
        public long Id { get; init; }
        public Guid LoteId { get; init; }
        public string Tipo { get; init; } = "";
        public string? Nome { get; init; }
        public decimal KgDiaPorAnimal { get; init; }
        public decimal? PrecoKg { get; init; }
        public DateOnly Desde { get; init; }
        public DateOnly? Ate { get; init; }
        public long? ProtocoloId { get; init; }
        public decimal? KgDiaLote { get; init; }
        public decimal? KgSaco { get; init; }

        public Suplemento ParaDominio() =>
            new(Id, ValoresBanco.DoBanco<TipoSuplemento>(Tipo), Nome, KgDiaPorAnimal, PrecoKg, Desde, Ate, ProtocoloId, KgDiaLote, KgSaco);
    }

    // ------------------------------------------------------------------ edição e remoção (nada sai do banco)

    /// <summary>Lotes encerrados da fazenda, do mais recente para o mais antigo.</summary>
    public async Task<IReadOnlyList<Lote>> EncerradosAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Lote>(
            $"SELECT {ColunasLote} FROM lote l WHERE l.fazenda_id = @fazendaId AND NOT l.ativo ORDER BY l.encerrado_em DESC, lower(l.nome)",
            new { fazendaId })];
    }

    public async Task<IReadOnlyList<AlteracaoLote>> AlteracoesAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<AlteracaoLote>(
            "SELECT data, campo, antes, depois FROM lote_alteracao WHERE lote_id = @loteId ORDER BY data, id", new { loteId })];
    }

    /// <summary>Grava a edição do lote e o registro de cada campo que mudou, numa transação.</summary>
    public async Task EditarAsync(Guid loteId, string nome, CategoriaLote categoria, int quantidade,
        IReadOnlyList<(string Campo, string Antes, string Depois)> alteracoes, DateOnly data, Guid usuarioId, FinalidadeLote? finalidade = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE lote SET nome = @nome, categoria = @categoria, quantidade = @quantidade,
                            -- Sem finalidade escolhida, fica a que era; categoria que não dá leite volta a ser de corte
                            finalidade = CASE WHEN NOT @podeLeite THEN 'corte' ELSE coalesce(@finalidade::text, finalidade) END
            WHERE id = @loteId AND ativo
            """, new { loteId, nome = nome.Trim(), categoria = categoria.Banco(), quantidade, podeLeite = categoria.PodeDarLeite(),
                finalidade = finalidade?.Ajustar(categoria).Banco() }, transacao);
        foreach (var (campo, antes, depois) in alteracoes)
            await conexao.ExecuteAsync("""
                INSERT INTO lote_alteracao (lote_id, campo, antes, depois, data, usuario_id) VALUES (@loteId, @campo, @antes, @depois, @data, @usuarioId)
                """, new { loteId, campo, antes, depois, data, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>
    /// Encerra o lote: sai da lista e das contas do painel. Fecha o lugar onde ele estava e o que ele
    /// comia na mesma data. Nada é apagado.
    /// </summary>
    public async Task EncerrarAsync(Guid loteId, MotivoEncerramento motivo, DateOnly data, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("SELECT 1 FROM lote WHERE id = @loteId FOR UPDATE", new { loteId }, transacao);
        await conexao.ExecuteAsync("UPDATE lote_local SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
        await conexao.ExecuteAsync("UPDATE suplemento SET ate = greatest(@data, desde) WHERE lote_id = @loteId AND ate IS NULL", new { loteId, data }, transacao);
        await conexao.ExecuteAsync("""
            UPDATE lote SET ativo = false, encerrado_em = @data, motivo_encerramento = @motivo WHERE id = @loteId AND ativo
            """, new { loteId, data, motivo = motivo.Banco() }, transacao);
        await transacao.CommitAsync(cancelamento);
    }

    /// <summary>Anula a pesagem lançada por engano: ela e a anulação saem das contas e ficam guardadas.</summary>
    /// <returns>Falso se a pesagem não é do lote ou já tinha sido corrigida ou anulada.</returns>
    public async Task<bool> AnularPesagemAsync(Guid loteId, long pesagemId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO pesagem (lote_id, data, peso_medio_kg, qtd_animais, usuario_id, corrige_id, anula)
            SELECT lote_id, data, peso_medio_kg, qtd_animais, @usuarioId, id, true FROM pesagem
            WHERE id = @pesagemId AND lote_id = @loteId AND NOT anula
            ON CONFLICT (corrige_id) WHERE corrige_id IS NOT NULL DO NOTHING
            """, new { loteId, pesagemId, usuarioId }) == 1;
    }

    /// <summary>
    /// Corrige o que foi digitado errado num suplemento em uso: o registro errado fica com duração zero
    /// (sai das contas, fica guardado) e o certo entra no lugar, desde <paramref name="desde"/> (a data certa de início).
    /// </summary>
    public async Task<bool> CorrigirSuplementoAsync(Guid loteId, long suplementoId, NovoSuplemento certo, DateOnly desde,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (await conexao.ExecuteAsync(
                "UPDATE suplemento SET ate = desde WHERE id = @suplementoId AND lote_id = @loteId AND ate IS NULL",
                new { loteId, suplementoId }, transacao) != 1)
            return false;
        await conexao.ExecuteAsync("""
            INSERT INTO suplemento (lote_id, tipo, nome, kg_dia_por_animal, preco_kg, desde, protocolo_id, kg_dia_lote, kg_saco)
            VALUES (@loteId, @tipo, @nome, @kg, @preco, @desde, @protocolo, @kgDiaLote, @kgSaco)
            """, new { loteId, tipo = certo.Tipo.Banco(), nome = certo.Nome, kg = certo.KgDiaPorAnimal, preco = certo.PrecoKg, desde,
                protocolo = certo.ProtocoloId, kgDiaLote = certo.KgDiaDoLote, kgSaco = certo.KgSaco }, transacao);
        await transacao.CommitAsync(cancelamento);
        return true;
    }

    /// <summary>Apaga o suplemento lançado por engano: duração zero, sai das contas e fica guardado.</summary>
    public async Task<bool> ApagarSuplementoAsync(Guid loteId, long suplementoId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "UPDATE suplemento SET ate = desde WHERE id = @suplementoId AND lote_id = @loteId AND ate IS NULL",
            new { loteId, suplementoId }) == 1;
    }

    /// <summary>Quanto saiu do banco ao apagar um lote de vez.</summary>
    public sealed record LoteApagado(int Locais, int Pesagens, int Suplementos, int Alteracoes);

    /// <summary>
    /// Apaga o lote e tudo o que foi lançado nele (lugares, pesagens, ração, edições), sem volta. Só o suporte,
    /// para cadastro de teste: o produtor encerra o lote ("cadastrado por engano") e o histórico fica. Nulo: o
    /// lote não existe. As travas do histórico só deixam passar esta função (<c>apagar_lote_de_vez</c>).
    /// </summary>
    public async Task<LoteApagado?> ApagarDeVezAsync(Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var apagado = await conexao.QuerySingleOrDefaultAsync<LoteApagado>(
            "SELECT locais, pesagens, suplementos, alteracoes FROM apagar_lote_de_vez(@loteId)", new { loteId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return apagado;
    }

    // ------------------------------------------------------------------ área técnica (suporte)

    /// <summary>Tabelas do gado para a área técnica e o CSV, base da calibração futura.</summary>
    public static readonly IReadOnlyDictionary<string, string> Tabelas = new Dictionary<string, string>
    {
        ["lotes"] = """
            SELECT f.nome AS fazenda, l.nome AS lote, l.categoria, l.quantidade, l.peso_medio_kg AS peso_cadastro_kg, l.data_peso,
                   a.nome AS area_atual, cu.nome AS curral_atual, ll.desde AS na_area_desde, l.ativo, l.encerrado_em, l.motivo_encerramento, l.criado_em
            FROM lote l JOIN fazenda f ON f.id = l.fazenda_id
            LEFT JOIN lote_local ll ON ll.lote_id = l.id AND ll.ate IS NULL
            LEFT JOIN area a ON a.id = ll.area_id
            LEFT JOIN curral cu ON cu.id = ll.curral_id
            ORDER BY f.nome, lower(l.nome)
            """,
        ["locais"] = """
            SELECT f.nome AS fazenda, l.nome AS lote, a.nome AS area, cu.nome AS curral, ll.desde, ll.ate
            FROM lote_local ll JOIN lote l ON l.id = ll.lote_id JOIN fazenda f ON f.id = l.fazenda_id
            LEFT JOIN area a ON a.id = ll.area_id
            LEFT JOIN curral cu ON cu.id = ll.curral_id
            ORDER BY f.nome, lower(l.nome), ll.desde, ll.id
            """,
        ["pesagens"] = """
            SELECT f.nome AS fazenda, l.nome AS lote, l.categoria, p.data, p.peso_medio_kg, p.qtd_animais, u.nome AS registrado_por,
                   p.id AS pesagem, p.corrige_id AS corrige_pesagem, p.anula AS anulacao,
                   EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = p.id) AS corrigida
            FROM pesagem p JOIN lote l ON l.id = p.lote_id JOIN fazenda f ON f.id = l.fazenda_id JOIN usuario u ON u.id = p.usuario_id
            ORDER BY f.nome, lower(l.nome), p.data, p.id
            """,
        ["suplementos"] = """
            SELECT f.nome AS fazenda, l.nome AS lote, s.tipo, s.nome, s.kg_dia_por_animal, s.preco_kg, s.desde, s.ate
            FROM suplemento s JOIN lote l ON l.id = s.lote_id JOIN fazenda f ON f.id = l.fazenda_id
            ORDER BY f.nome, lower(l.nome), s.desde, s.id
            """,
    };

    /// <summary>Colunas e linhas de uma das <see cref="Tabelas"/>.</summary>
    public async Task<(IReadOnlyList<string> Colunas, IReadOnlyList<object?[]> Linhas)> TabelaAsync(string tabela, CancellationToken cancelamento = default)
    {
        var sql = Tabelas[tabela];
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var leitor = await conexao.ExecuteReaderAsync(sql);
        var colunas = Enumerable.Range(0, leitor.FieldCount).Select(leitor.GetName).ToList();
        var linhas = new List<object?[]>();
        while (await leitor.ReadAsync(cancelamento))
        {
            var valores = new object?[leitor.FieldCount];
            for (var i = 0; i < valores.Length; i++) valores[i] = await leitor.IsDBNullAsync(i, cancelamento) ? null : leitor.GetValue(i);
            linhas.Add(valores);
        }
        return (colunas, linhas);
    }
}
