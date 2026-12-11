using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Os currais do confinamento, com a fonte de água e os lotes (ativos) que estão dentro agora. O curral se corrige no
/// lugar (recusado se outra pessoa corrigiu depois que o formulário abriu) e sai com a exclusão lógica; com gado dentro
/// o banco não deixa sair.
/// </summary>
public sealed class RepositorioCurrais(FabricaConexao fabrica)
{
    // A represa que deixou de contar para o produtor (de fora, tirada da lista) lê como nenhuma
    private static readonly string Consulta = $"""
        SELECT c.id, c.fazenda_id, c.nome, c.comprimento_m, c.largura_m, c.area_m2, c.cocho_m, c.cocho_dois_lados,
               c.sombra_comprimento_m, c.sombra_largura_m, c.sombra_m2, r.id AS represa_id, c.estrutura_agua_id,
               coalesce(r.nome, e.nome) AS fonte_nome, e.tipo AS fonte_tipo, e.capacidade_litros AS fonte_litros,
               ST_Y(c.ponto) AS latitude, ST_X(c.ponto) AS longitude, coalesce(c.atualizado_em, c.criado_em) AS versao
        FROM curral c
        LEFT JOIN area r ON r.id = {RepresaDoProdutor.SoSeConta("c.represa_id")}
        LEFT JOIN estrutura e ON e.id = c.estrutura_agua_id AND e.cancelado_em IS NULL
        """;

    /// <summary>Os currais que valem da fazenda, pelo nome, com os lotes dentro.</summary>
    public async Task<IReadOnlyList<Curral>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = (await conexao.QueryAsync<LinhaCurral>($"{Consulta} WHERE c.fazenda_id = @fazendaId AND c.cancelado_em IS NULL ORDER BY lower(c.nome)",
            new { fazendaId })).ToList();
        var lotes = await LotesAsync(conexao, [.. linhas.Select(l => l.Id)]);
        return [.. linhas.Select(l => l.ParaDominio(lotes))];
    }

    /// <summary>Um curral que vale desta fazenda (nulo: não existe, é de outra fazenda ou foi excluído).</summary>
    public async Task<Curral?> ObterAsync(Guid fazendaId, Guid curralId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaCurral>(
            $"{Consulta} WHERE c.fazenda_id = @fazendaId AND c.id = @curralId AND c.cancelado_em IS NULL", new { fazendaId, curralId });
        return linha?.ParaDominio(await LotesAsync(conexao, [curralId]));
    }

    /// <summary>Onde o gado do curral pode beber: as represas (áreas do tipo represa) e as cisternas, caixas d'água, poços e água encanada.</summary>
    public async Task<IReadOnlyList<FonteDoCurral>> FontesDeAguaAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // Só as represas do produtor (a aguada vizinha achada fora da cerca não aparece)
        var linhas = await conexao.QueryAsync<LinhaFonte>($"""
            SELECT a.id AS represa_id, NULL::bigint AS estrutura_id, a.nome, NULL AS tipo, NULL::int AS capacidade_litros, 0 AS ordem
            FROM area a WHERE a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa AND {RepresaDoProdutor.Condicao("a")}
            UNION ALL
            SELECT NULL, e.id, e.nome, e.tipo, e.capacidade_litros, 1
            FROM estrutura e
            WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL AND e.tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada')
            ORDER BY ordem, nome
            """, new { fazendaId });
        return [.. linhas.Select(l => l.ParaDominio())];
    }

    /// <summary>Outro curral que vale da fazenda já usa esse nome (sem diferença de maiúscula e espaço nas pontas)?</summary>
    public async Task<bool> NomeEmUsoAsync(Guid fazendaId, string nome, Guid? exceto = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("""
            SELECT EXISTS (SELECT 1 FROM curral WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL
                             AND lower(btrim(nome)) = lower(btrim(@nome)) AND (@exceto::uuid IS NULL OR id <> @exceto))
            """, new { fazendaId, nome, exceto });
    }

    /// <summary>O ponto fica dentro da fazenda (com a folga de 200 m que o banco dá)? Fazenda sem contorno aceita qualquer ponto.</summary>
    public async Task<bool> PontoNaFazendaAsync(Guid fazendaId, PontoNoMapa ponto, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("""
            SELECT NOT EXISTS (SELECT 1 FROM fazenda WHERE id = @fazendaId AND geom IS NOT NULL
              AND NOT ST_DWithin(geom::geography, ST_SetSRID(ST_MakePoint(@longitude, @latitude), 4674)::geography, 200))
            """, new { fazendaId, latitude = ponto.Latitude, longitude = ponto.Longitude });
    }

    /// <summary>Cadastra o curral e devolve o id (o mesmo <paramref name="envio"/> de novo devolve o já cadastrado).</summary>
    public async Task<Guid> CadastrarAsync(Guid fazendaId, CurralNovo curral, Guid usuarioId, Guid? envio = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<Guid?>($"""
            INSERT INTO curral (fazenda_id, nome, comprimento_m, largura_m, cocho_m, cocho_dois_lados, sombra_comprimento_m, sombra_largura_m,
                                represa_id, estrutura_agua_id, ponto, usuario_id, envio)
            VALUES (@fazendaId, @Nome, @ComprimentoM, @LarguraM, @CochoM, @CochoDoisLados, @SombraComprimentoM, @SombraLarguraM,
                    @RepresaId, @EstruturaId, {Ponto}, @usuarioId, @envio)
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            RETURNING id
            """, Parametros(curral, new { fazendaId, usuarioId, envio }));
        return id ?? await conexao.ExecuteScalarAsync<Guid>("SELECT id FROM curral WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio });
    }

    /// <summary>Corrige o curral no lugar. Com <paramref name="versao"/>, recusa se outra pessoa corrigiu depois que o formulário abriu.</summary>
    public async Task<ResultadoCorrecao> CorrigirAsync(Guid fazendaId, Guid id, CurralNovo curral, Guid usuarioId, DateTimeOffset? versao = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var feito = await conexao.ExecuteAsync($"""
            UPDATE curral SET nome = @Nome, comprimento_m = @ComprimentoM, largura_m = @LarguraM, cocho_m = @CochoM, cocho_dois_lados = @CochoDoisLados,
                   sombra_comprimento_m = @SombraComprimentoM, sombra_largura_m = @SombraLarguraM, represa_id = @RepresaId,
                   estrutura_agua_id = @EstruturaId, ponto = {Ponto}, atualizado_em = clock_timestamp(), atualizado_por = @usuarioId
            WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
            """, Parametros(curral, new { id, fazendaId, usuarioId, versao })) == 1;
        if (feito) return ResultadoCorrecao.Corrigido;
        return await conexao.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM curral WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL)",
            new { id, fazendaId }) ? ResultadoCorrecao.AlteradoPorOutro : ResultadoCorrecao.NaoEncontrado;
    }

    /// <summary>
    /// Exclui o curral (sai das telas, fica guardado). <see cref="ExclusaoDoCurral.ComGado"/>: tem lote dentro (o banco
    /// também recusa); <see cref="ExclusaoDoCurral.NaoEncontrado"/>: não é desta fazenda ou já saiu.
    /// </summary>
    public async Task<ExclusaoDoCurral> ExcluirAsync(Guid fazendaId, Guid id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            return await conexao.ExecuteAsync("""
                UPDATE curral SET cancelado_em = now(), cancelado_por = @usuarioId
                WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL
                """, new { id, fazendaId, usuarioId }) == 1 ? ExclusaoDoCurral.Excluido : ExclusaoDoCurral.NaoEncontrado;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation && erro.MessageText.Contains("gado dentro", StringComparison.Ordinal))
        {
            return ExclusaoDoCurral.ComGado;
        }
    }

    private const string Ponto = "CASE WHEN @latitude::double precision IS NULL THEN NULL ELSE ST_SetSRID(ST_MakePoint(@longitude, @latitude), 4674) END";

    private static DynamicParameters Parametros(CurralNovo curral, object extras)
    {
        var parametros = new DynamicParameters(extras);
        parametros.AddDynamicParams(new
        {
            Nome = curral.Nome.Trim(), curral.ComprimentoM, curral.LarguraM, curral.CochoM, curral.CochoDoisLados, curral.SombraComprimentoM,
            curral.SombraLarguraM, curral.RepresaId, curral.EstruturaId, latitude = curral.Ponto?.Latitude, longitude = curral.Ponto?.Longitude,
        });
        return parametros;
    }

    private static async Task<ILookup<Guid, LoteNoCurral>> LotesAsync(System.Data.Common.DbConnection conexao, Guid[] currais)
    {
        if (currais.Length == 0) return Array.Empty<LoteNoCurral>().ToLookup(_ => Guid.Empty);
        var linhas = await conexao.QueryAsync<LinhaLote>("""
            SELECT ll.curral_id, l.id AS lote_id, l.nome, l.quantidade, ll.desde
            FROM lote_local ll JOIN lote l ON l.id = ll.lote_id
            WHERE ll.curral_id = ANY(@currais) AND ll.ate IS NULL AND l.ativo
            ORDER BY ll.desde, lower(l.nome)
            """, new { currais });
        return linhas.ToLookup(l => l.CurralId, l => new LoteNoCurral(l.LoteId, l.Nome, l.Quantidade, l.Desde));
    }

    private sealed class LinhaCurral
    {
        public Guid Id { get; init; }
        public Guid FazendaId { get; init; }
        public string Nome { get; init; } = "";
        public decimal ComprimentoM { get; init; }
        public decimal LarguraM { get; init; }
        public decimal AreaM2 { get; init; }
        public decimal? CochoM { get; init; }
        public bool CochoDoisLados { get; init; }
        public decimal? SombraComprimentoM { get; init; }
        public decimal? SombraLarguraM { get; init; }
        public decimal? SombraM2 { get; init; }
        public Guid? RepresaId { get; init; }
        public long? EstruturaAguaId { get; init; }
        public string? FonteNome { get; init; }
        public string? FonteTipo { get; init; }
        public int? FonteLitros { get; init; }
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public DateTimeOffset Versao { get; init; }

        public Curral ParaDominio(ILookup<Guid, LoteNoCurral> lotes)
        {
            // A estrutura excluída depois de escolhida deixa o curral sem fonte (a represa desativada continua sendo a água dele)
            FonteDoCurral? fonte = FonteNome is null ? null
                : new FonteDoCurral(RepresaId, EstruturaAguaId, FonteNome,
                    FonteTipo is null ? null : ValoresBanco.DoBanco<TipoEstrutura>(FonteTipo), FonteLitros);
            PontoNoMapa? ponto = Latitude is { } lat && Longitude is { } lon ? new PontoNoMapa(lat, lon) : null;
            return new Curral(Id, FazendaId, Nome, ComprimentoM, LarguraM, AreaM2, CochoM, CochoDoisLados, SombraComprimentoM, SombraLarguraM,
                SombraM2, fonte, ponto, Versao, [.. lotes[Id]]);
        }
    }

    private sealed class LinhaFonte
    {
        public Guid? RepresaId { get; init; }
        public long? EstruturaId { get; init; }
        public string Nome { get; init; } = "";
        public string? Tipo { get; init; }
        public int? CapacidadeLitros { get; init; }

        public FonteDoCurral ParaDominio() =>
            new(RepresaId, EstruturaId, Nome, Tipo is null ? null : ValoresBanco.DoBanco<TipoEstrutura>(Tipo), CapacidadeLitros);
    }

    private sealed class LinhaLote
    {
        public Guid CurralId { get; init; }
        public Guid LoteId { get; init; }
        public string Nome { get; init; } = "";
        public int Quantidade { get; init; }
        public DateOnly Desde { get; init; }
    }
}
