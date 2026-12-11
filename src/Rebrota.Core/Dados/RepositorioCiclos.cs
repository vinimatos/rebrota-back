using System.Data.Common;
using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Os ciclos do confinamento (as engordas planejadas) com a dieta de cada fase. Enquanto planejado, o ciclo se corrige no
/// lugar (recusado se outra pessoa corrigiu depois que o formulário abriu) e a dieta é trocada inteira, na mesma
/// transação (o banco confere no fim que cada fase fecha 100%). Sai com a exclusão lógica.
/// </summary>
public sealed class RepositorioCiclos(FabricaConexao fabrica)
{
    private const string Consulta = """
        SELECT c.id, c.fazenda_id, c.nome, c.lote_id, c.curral_id, c.modalidade, c.categoria_venda, c.cabecas, c.peso_entrada_kg,
               c.data_entrada, c.gmd_kg, c.peso_alvo_kg, c.data_saida, c.consumo_pct_pv, c.reposicao_reais, c.diaria_reais, c.praca,
               c.status, c.entrada_feito, c.encerrado_em, l.nome AS lote_nome, cu.nome AS curral_nome, coalesce(c.atualizado_em, c.criado_em) AS versao
        FROM ciclo_confinamento c
        LEFT JOIN lote l ON l.id = c.lote_id
        LEFT JOIN curral cu ON cu.id = c.curral_id AND cu.cancelado_em IS NULL
        """;

    /// <summary>Os ciclos que valem da fazenda, dos que entram primeiro (planejados e em andamento antes dos encerrados).</summary>
    public async Task<IReadOnlyList<CicloConfinamento>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<LinhaCiclo>($"""
            {Consulta} WHERE c.fazenda_id = @fazendaId AND c.cancelado_em IS NULL
            ORDER BY c.status = 'encerrado', c.data_entrada, lower(c.nome)
            """, new { fazendaId })).ToList();
        var fases = await FasesAsync(conexao, [.. linhas.Select(l => l.Id)]);
        return [.. linhas.Select(l => l.ParaDominio(fases[l.Id]))];
    }

    /// <summary>Um ciclo que vale desta fazenda (nulo: não existe, é de outra fazenda ou foi excluído).</summary>
    public async Task<CicloConfinamento?> ObterAsync(Guid fazendaId, Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaCiclo>(
            $"{Consulta} WHERE c.fazenda_id = @fazendaId AND c.id = @id AND c.cancelado_em IS NULL", new { fazendaId, id });
        return linha?.ParaDominio((await FasesAsync(conexao, [id]))[id]);
    }

    /// <summary>
    /// Cadastra o ciclo planejado com a dieta das fases e devolve o id. O mesmo <paramref name="envio"/> de novo devolve
    /// <see cref="ResultadoCiclo.Repetido"/> com o id do já cadastrado.
    /// </summary>
    public async Task<(ResultadoCiclo Resultado, Guid? Id)> CadastrarAsync(Guid fazendaId, DadosCiclo dados, IReadOnlyList<FaseDoCiclo> fases,
        Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        if (envio is not null && await conexao.ExecuteScalarAsync<Guid?>(
                "SELECT id FROM ciclo_confinamento WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio }) is { } repetido)
            return (ResultadoCiclo.Repetido, repetido);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var id = await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO ciclo_confinamento (fazenda_id, nome, lote_id, curral_id, modalidade, categoria_venda, cabecas, peso_entrada_kg, data_entrada,
                                                gmd_kg, peso_alvo_kg, data_saida, consumo_pct_pv, reposicao_reais, diaria_reais, praca, usuario_id, envio)
                VALUES (@fazendaId, @Nome, @LoteId, @CurralId, @Modalidade, @Categoria, @Cabecas, @PesoEntradaKg, @DataEntrada,
                        @GmdKg, @PesoAlvoKg, @DataSaida, @ConsumoPctPv, @ReposicaoReais, @DiariaReais, @Praca, @usuarioId, @envio)
                RETURNING id
                """, Parametros(dados, new { fazendaId, usuarioId, envio }), transacao);
            await GravarFasesAsync(conexao, transacao, id, fases);
            await transacao.CommitAsync(cancelamento);
            return (ResultadoCiclo.Gravado, id);
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            if (erro.ConstraintName == "ux_ciclo_envio")
                return (ResultadoCiclo.Repetido, await conexao.ExecuteScalarAsync<Guid?>(
                    "SELECT id FROM ciclo_confinamento WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio }));
            return (ResultadoCiclo.NomeEmUso, null);
        }
    }

    /// <summary>
    /// Corrige o ciclo planejado e troca a dieta das fases. Com <paramref name="versao"/>, recusa se outra pessoa corrigiu
    /// depois que o formulário abriu; o ciclo que já começou não se corrige por aqui.
    /// </summary>
    public async Task<ResultadoCiclo> CorrigirAsync(Guid fazendaId, Guid id, DadosCiclo dados, IReadOnlyList<FaseDoCiclo> fases, Guid usuarioId,
        DateTimeOffset? versao = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var feito = await conexao.ExecuteAsync($"""
                UPDATE ciclo_confinamento
                SET nome = @Nome, lote_id = @LoteId, curral_id = @CurralId, modalidade = @Modalidade, categoria_venda = @Categoria, cabecas = @Cabecas,
                    peso_entrada_kg = @PesoEntradaKg, data_entrada = @DataEntrada, gmd_kg = @GmdKg, peso_alvo_kg = @PesoAlvoKg, data_saida = @DataSaida,
                    consumo_pct_pv = @ConsumoPctPv, reposicao_reais = @ReposicaoReais, diaria_reais = @DiariaReais, praca = @Praca,
                    atualizado_em = clock_timestamp(), atualizado_por = @usuarioId
                WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND status = 'planejado' AND {Rastros.MesmaVersao}
                """, Parametros(dados, new { id, fazendaId, usuarioId, versao }), transacao) == 1;
            if (!feito)
            {
                var status = await conexao.ExecuteScalarAsync<string?>(
                    "SELECT status FROM ciclo_confinamento WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL", new { id, fazendaId }, transacao);
                return status switch
                {
                    null => ResultadoCiclo.NaoEncontrado,
                    "planejado" => ResultadoCiclo.AlteradoPorOutro,
                    _ => ResultadoCiclo.NaoPlanejado,
                };
            }
            await conexao.ExecuteAsync("DELETE FROM dieta WHERE ciclo_id = @id", new { id }, transacao);
            await GravarFasesAsync(conexao, transacao, id, fases);
            await transacao.CommitAsync(cancelamento);
            return ResultadoCiclo.Gravado;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && erro.ConstraintName == "ux_ciclo_nome")
        {
            return ResultadoCiclo.NomeEmUso;
        }
    }

    /// <summary>Exclui o ciclo (sai das telas, fica guardado). Falso: não é desta fazenda ou já saiu.</summary>
    public async Task<bool> ExcluirAsync(Guid fazendaId, Guid id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE ciclo_confinamento SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { id, fazendaId, usuarioId }) == 1;
    }

    /// <summary>
    /// Começa a engorda planejada, numa transação: o lote vai inteiro para o curral no dia da entrada (fecha o lugar de
    /// antes, se não for o mesmo curral), o ciclo passa a andamento com o lote, o curral, o dia, as cabeças do lote, o
    /// peso e o que já foi feito na entrada. <c>Desde</c>: com <see cref="ResultadoComeco.LugarDepois"/>, o dia em que o
    /// lote foi para o lugar de agora (a entrada não pode ser antes).
    /// </summary>
    public async Task<(ResultadoComeco Resultado, DateOnly? Desde)> ComecarAsync(Guid fazendaId, Guid id, ComecoDoCiclo comeco, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var ciclo = await conexao.QuerySingleOrDefaultAsync<EstadoCiclo>("""
            SELECT status, data_saida FROM ciclo_confinamento WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL FOR UPDATE
            """, new { id, fazendaId }, transacao);
        if (ciclo is null) return (ResultadoComeco.NaoEncontrado, null);
        if (ciclo.Status != "planejado") return (ResultadoComeco.NaoPlanejado, null);
        if (ciclo.DataSaida is { } saida && saida <= comeco.Data) return (ResultadoComeco.DataInvalida, null);
        var quantidade = await conexao.ExecuteScalarAsync<int?>(
            "SELECT quantidade FROM lote WHERE id = @LoteId AND fazenda_id = @fazendaId AND ativo FOR UPDATE", new { comeco.LoteId, fazendaId }, transacao);
        if (quantidade is null) return (ResultadoComeco.LoteSemLugar, null);
        var lugar = await conexao.QuerySingleOrDefaultAsync<LugarAberto>(
            "SELECT id, desde, curral_id FROM lote_local WHERE lote_id = @LoteId AND ate IS NULL", new { comeco.LoteId }, transacao);
        if (lugar is not null && lugar.Desde > comeco.Data) return (ResultadoComeco.LugarDepois, lugar.Desde);
        try
        {
            if (lugar?.CurralId != comeco.CurralId)
            {
                if (lugar is not null)
                    await conexao.ExecuteAsync("UPDATE lote_local SET ate = @Data WHERE id = @Id", new { comeco.Data, lugar.Id }, transacao);
                await conexao.ExecuteAsync("INSERT INTO lote_local (lote_id, curral_id, desde) VALUES (@LoteId, @CurralId, @Data)",
                    new { comeco.LoteId, comeco.CurralId, comeco.Data }, transacao);
            }
            await conexao.ExecuteAsync("""
                UPDATE ciclo_confinamento
                SET status = 'andamento', lote_id = @LoteId, curral_id = @CurralId, data_entrada = @Data, cabecas = @quantidade,
                    peso_entrada_kg = @PesoEntradaKg, entrada_feito = @entrada, iniciado_em = now(), iniciado_por = @usuarioId,
                    atualizado_em = clock_timestamp(), atualizado_por = @usuarioId
                WHERE id = @id
                """, new
            {
                id, comeco.LoteId, comeco.CurralId, comeco.Data, quantidade, comeco.PesoEntradaKg, usuarioId,
                entrada = comeco.Entrada.Distinct().Select(i => i.Banco()).ToArray(),
            }, transacao);
            await transacao.CommitAsync(cancelamento);
            return (ResultadoComeco.Gravado, null);
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation && erro.ConstraintName == "ux_ciclo_lote_andamento")
        {
            return (ResultadoComeco.LoteEmOutra, null);
        }
    }

    /// <summary>Atualiza o que já foi feito na entrada do lote (engorda em andamento). Falso: não achou em andamento.</summary>
    public async Task<bool> EntradaAsync(Guid fazendaId, Guid id, IReadOnlyList<ItemEntrada> feito, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE ciclo_confinamento SET entrada_feito = @entrada, atualizado_em = clock_timestamp(), atualizado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND status = 'andamento'
            """, new { id, fazendaId, usuarioId, entrada = feito.Distinct().Select(i => i.Banco()).ToArray() }) == 1;
    }

    /// <summary>Os tratos da engorda, do mais velho para o mais novo, com os alimentos e quem lançou.</summary>
    public async Task<IReadOnlyList<Trato>> TratosAsync(Guid cicloId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var tratos = (await conexao.QueryAsync<LinhaTrato>("""
            SELECT t.id, t.ciclo_id, t.data, t.fase, t.cabecas, t.cocho_nota, t.fezes_nota, t.sobra_kg, t.doentes, t.bebedouro_limpo, t.fator,
                   t.como_sugerido, coalesce(ua.nome, u.nome) AS usuario_nome, coalesce(t.atualizado_em, t.criado_em) AS versao
            FROM trato t JOIN usuario u ON u.id = t.usuario_id LEFT JOIN usuario ua ON ua.id = t.atualizado_por
            WHERE t.ciclo_id = @cicloId ORDER BY t.data
            """, new { cicloId })).ToList();
        var itens = (await conexao.QueryAsync<(long TratoId, long IngredienteId, decimal KgMnLote)>("""
            SELECT ti.trato_id, ti.ingrediente_id, ti.kg_mn_lote FROM trato_item ti JOIN trato t ON t.id = ti.trato_id WHERE t.ciclo_id = @cicloId
            """, new { cicloId })).ToLookup(i => i.TratoId, i => new ItemDoTrato(i.IngredienteId, i.KgMnLote));
        return [.. tratos.Select(t => t.ParaDominio([.. itens[t.Id]]))];
    }

    /// <summary>
    /// Grava o trato do dia ou, com <paramref name="versao"/>, corrige o que já existe nesse dia (recusado se outra pessoa
    /// corrigiu depois que o formulário abriu). O mesmo <paramref name="envio"/> de novo é <see cref="ResultadoTrato.Repetido"/>;
    /// trato novo num dia que já tem é <see cref="ResultadoTrato.JaTemNoDia"/>.
    /// </summary>
    public async Task<ResultadoTrato> GravarTratoAsync(Guid cicloId, NovoTrato trato, Guid usuarioId, Guid? envio, DateTimeOffset? versao,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        if (envio is not null && await conexao.ExecuteScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM trato WHERE ciclo_id = @cicloId AND envio = @envio)", new { cicloId, envio }))
            return ResultadoTrato.Repetido;
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var valores = new
        {
            cicloId, trato.Data, Fase = trato.Fase.Banco(), trato.Cabecas, trato.Leitura.CochoNota, trato.Leitura.FezesNota, trato.Leitura.SobraKg,
            trato.Leitura.Doentes, trato.Leitura.BebedouroLimpo, trato.Fator, trato.ComoSugerido, usuarioId, envio,
        };
        try
        {
            var existente = await conexao.QuerySingleOrDefaultAsync<TratoDoDia>(
                "SELECT id, coalesce(atualizado_em, criado_em) AS versao FROM trato WHERE ciclo_id = @cicloId AND data = @Data FOR UPDATE",
                new { cicloId, trato.Data }, transacao);
            long id;
            ResultadoTrato resultado;
            if (existente is null)
            {
                id = await conexao.ExecuteScalarAsync<long>("""
                    INSERT INTO trato (ciclo_id, data, fase, cabecas, cocho_nota, fezes_nota, sobra_kg, doentes, bebedouro_limpo, fator, como_sugerido,
                                       usuario_id, envio)
                    VALUES (@cicloId, @Data, @Fase, @Cabecas, @CochoNota, @FezesNota, @SobraKg, @Doentes, @BebedouroLimpo, @Fator, @ComoSugerido,
                            @usuarioId, @envio)
                    RETURNING id
                    """, valores, transacao);
                resultado = ResultadoTrato.Gravado;
            }
            else if (versao is null) return ResultadoTrato.JaTemNoDia;
            else if (existente.Versao != versao) return ResultadoTrato.AlteradoPorOutro;
            else
            {
                id = existente.Id;
                var correcao = new DynamicParameters(valores);
                correcao.Add("id", id);
                await conexao.ExecuteAsync("""
                    UPDATE trato SET fase = @Fase, cabecas = @Cabecas, cocho_nota = @CochoNota, fezes_nota = @FezesNota, sobra_kg = @SobraKg,
                                     doentes = @Doentes, bebedouro_limpo = @BebedouroLimpo, fator = @Fator, como_sugerido = @ComoSugerido,
                                     atualizado_em = clock_timestamp(), atualizado_por = @usuarioId
                    WHERE id = @id
                    """, correcao, transacao);
                await conexao.ExecuteAsync("DELETE FROM trato_item WHERE trato_id = @id", new { id }, transacao);
                resultado = ResultadoTrato.Corrigido;
            }
            await conexao.ExecuteAsync("""
                INSERT INTO trato_item (trato_id, ingrediente_id, kg_mn_lote)
                SELECT @id, i.ingrediente, i.kg FROM unnest(@ingredientes, @quilos) AS i (ingrediente, kg)
                """, new
            {
                id, ingredientes = trato.Itens.Select(i => i.IngredienteId).ToArray(), quilos = trato.Itens.Select(i => i.KgMnLote).ToArray(),
            }, transacao);
            await transacao.CommitAsync(cancelamento);
            return resultado;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return erro.ConstraintName == "ux_trato_envio" ? ResultadoTrato.Repetido : ResultadoTrato.JaTemNoDia;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation && erro.MessageText.Contains("andamento"))
        {
            return ResultadoTrato.NaoAndamento;
        }
    }

    private static async Task GravarFasesAsync(DbConnection conexao, DbTransaction transacao, Guid cicloId, IReadOnlyList<FaseDoCiclo> fases)
    {
        foreach (var fase in fases)
        {
            var dietaId = await conexao.ExecuteScalarAsync<long>(
                "INSERT INTO dieta (ciclo_id, fase, dias) VALUES (@cicloId, @fase, @dias) RETURNING id",
                new { cicloId, fase = fase.Fase.Banco(), dias = (short?)fase.Dias }, transacao);
            await conexao.ExecuteAsync("""
                INSERT INTO dieta_item (dieta_id, ingrediente_id, pct_ms)
                SELECT @dietaId, i.ingrediente, i.pct FROM unnest(@ingredientes, @partes) AS i (ingrediente, pct)
                """, new { dietaId, ingredientes = fase.Itens.Select(i => i.IngredienteId).ToArray(), partes = fase.Itens.Select(i => i.PctMs).ToArray() },
                transacao);
        }
    }

    private static async Task<ILookup<Guid, FaseDoCiclo>> FasesAsync(DbConnection conexao, Guid[] ciclos)
    {
        if (ciclos.Length == 0) return Array.Empty<(Guid, FaseDoCiclo)>().ToLookup(x => x.Item1, x => x.Item2);
        var linhas = await conexao.QueryAsync<LinhaFase>("""
            SELECT d.ciclo_id, d.fase, d.dias, di.ingrediente_id, di.pct_ms
            FROM dieta d JOIN dieta_item di ON di.dieta_id = d.id
            WHERE d.ciclo_id = ANY(@ciclos)
            ORDER BY d.ciclo_id, array_position(ARRAY['recepcao', 'adaptacao1', 'adaptacao2', 'adaptacao3', 'terminacao'], d.fase), di.pct_ms DESC
            """, new { ciclos });
        return linhas.GroupBy(l => (l.CicloId, l.Fase))
            .Select(g => (g.Key.CicloId, Fase: new FaseDoCiclo(ValoresBanco.DoBanco<FaseDieta>(g.Key.Fase), g.First().Dias,
                [.. g.Select(i => new ItemDaFase(i.IngredienteId, i.PctMs))])))
            .ToLookup(x => x.CicloId, x => x.Fase);
    }

    private static DynamicParameters Parametros(DadosCiclo dados, object extras)
    {
        var parametros = new DynamicParameters(extras);
        parametros.AddDynamicParams(new
        {
            Nome = dados.Nome.Trim(), dados.LoteId, dados.CurralId, Modalidade = dados.Modalidade.Banco(), Categoria = dados.CategoriaVenda.Banco(),
            dados.Cabecas, dados.PesoEntradaKg, dados.DataEntrada, dados.GmdKg, dados.PesoAlvoKg, dados.DataSaida, dados.ConsumoPctPv,
            dados.ReposicaoReais, dados.DiariaReais, Praca = string.IsNullOrWhiteSpace(dados.Praca) ? null : dados.Praca.Trim(),
        });
        return parametros;
    }

    private sealed class LinhaCiclo
    {
        public Guid Id { get; init; }
        public Guid FazendaId { get; init; }
        public string Nome { get; init; } = "";
        public Guid? LoteId { get; init; }
        public Guid? CurralId { get; init; }
        public string Modalidade { get; init; } = "";
        public string CategoriaVenda { get; init; } = "";
        public int Cabecas { get; init; }
        public decimal PesoEntradaKg { get; init; }
        public DateOnly DataEntrada { get; init; }
        public decimal GmdKg { get; init; }
        public decimal? PesoAlvoKg { get; init; }
        public DateOnly? DataSaida { get; init; }
        public decimal? ConsumoPctPv { get; init; }
        public decimal? ReposicaoReais { get; init; }
        public decimal? DiariaReais { get; init; }
        public string? Praca { get; init; }
        public string Status { get; init; } = "";
        public string? LoteNome { get; init; }
        public string? CurralNome { get; init; }
        public string[] EntradaFeito { get; init; } = [];
        public DateOnly? EncerradoEm { get; init; }
        public DateTimeOffset Versao { get; init; }

        public CicloConfinamento ParaDominio(IEnumerable<FaseDoCiclo> fases) => new(Id, FazendaId,
            new DadosCiclo(Nome, LoteId, CurralNome is null ? null : CurralId, ValoresBanco.DoBanco<ModalidadeCiclo>(Modalidade),
                ValoresBanco.DoBanco<CategoriaCotacao>(CategoriaVenda), Cabecas, PesoEntradaKg, DataEntrada, GmdKg, PesoAlvoKg, DataSaida,
                ConsumoPctPv, ReposicaoReais, DiariaReais, Praca),
            ValoresBanco.DoBanco<StatusCiclo>(Status), LoteNome, CurralNome, [.. fases], Versao)
        {
            EntradaFeito = [.. EntradaFeito.Select(ValoresBanco.DoBanco<ItemEntrada>).Order()],
            EncerradoEm = EncerradoEm,
        };
    }

    private sealed class EstadoCiclo
    {
        public string Status { get; init; } = "";
        public DateOnly? DataSaida { get; init; }
    }

    private sealed class LugarAberto
    {
        public long Id { get; init; }
        public DateOnly Desde { get; init; }
        public Guid? CurralId { get; init; }
    }

    private sealed class TratoDoDia
    {
        public long Id { get; init; }
        public DateTimeOffset Versao { get; init; }
    }

    private sealed class LinhaTrato
    {
        public long Id { get; init; }
        public Guid CicloId { get; init; }
        public DateOnly Data { get; init; }
        public string Fase { get; init; } = "";
        public int Cabecas { get; init; }
        public short CochoNota { get; init; }
        public short FezesNota { get; init; }
        public decimal? SobraKg { get; init; }
        public int Doentes { get; init; }
        public bool BebedouroLimpo { get; init; }
        public decimal Fator { get; init; }
        public bool ComoSugerido { get; init; }
        public string? UsuarioNome { get; init; }
        public DateTimeOffset Versao { get; init; }

        public Trato ParaDominio(IReadOnlyList<ItemDoTrato> itens) => new(Id, CicloId,
            new NovoTrato(Data, ValoresBanco.DoBanco<FaseDieta>(Fase), Cabecas, new LeituraDoTrato(CochoNota, FezesNota, SobraKg, Doentes, BebedouroLimpo),
                Fator, ComoSugerido, itens), UsuarioNome, Versao);
    }

    private sealed class LinhaFase
    {
        public Guid CicloId { get; init; }
        public string Fase { get; init; } = "";
        public short? Dias { get; init; }
        public long IngredienteId { get; init; }
        public decimal PctMs { get; init; }
    }
}
