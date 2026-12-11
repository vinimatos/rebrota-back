using Dapper;
using Npgsql;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>
/// Os alimentos do confinamento: o catálogo do sistema (a área técnica corrige no lugar) e os alimentos de cada fazenda,
/// copiados do catálogo ou cadastrados lá, com o preço. O alimento da fazenda é um lançamento: corrige-se no lugar
/// (o banco grava o antes e o depois no rastro, <see cref="RepositorioAlteracoes"/>) e sai com a exclusão lógica. O
/// preço não se corrige: grava-se outro, e o errado sai com a exclusão lógica.
/// </summary>
public sealed class RepositorioIngredientes(FabricaConexao fabrica)
{
    // Catálogo ---------------------------------------------------------------------------------------------------------

    /// <summary>O catálogo do sistema, na ordem da tabela do documento.</summary>
    public async Task<IReadOnlyList<IngredienteCatalogo>> CatalogoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaCatalogo>("""
            SELECT c.codigo, c.nome, c.classe, c.nao_usual, c.ms_pct, c.pb_pct, c.ndt_pct, c.fdn_pct, c.ee_pct, c.fonte, c.a_validar, c.ordem,
                   c.atualizado_em, u.nome AS atualizado_por
            FROM ingrediente_catalogo c LEFT JOIN usuario u ON u.id = c.atualizado_por
            ORDER BY c.ordem, c.codigo
            """)).Select(l => l.ParaDominio())];
    }

    /// <summary>Corrige um alimento do catálogo (não mexe nos que as fazendas já copiaram). Falso: o código não existe.</summary>
    public async Task<bool> CorrigirCatalogoAsync(string codigo, DadosIngrediente dados, string fonte, bool aValidar, Guid usuarioId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE ingrediente_catalogo
            SET nome = @Nome, classe = @Classe, nao_usual = @NaoUsual, ms_pct = @MsPct, pb_pct = @PbPct, ndt_pct = @NdtPct, fdn_pct = @FdnPct,
                ee_pct = @EePct, fonte = @fonte, a_validar = @aValidar, atualizado_em = now(), atualizado_por = @usuarioId
            WHERE codigo = @codigo
            """, Parametros(dados, new { codigo, fonte = fonte.Trim(), aValidar, usuarioId })) == 1;
    }

    // Alimentos da fazenda ---------------------------------------------------------------------------------------------

    /// <summary>Palma, volumoso, concentrado, ureia e mineral: a ordem do cocho (o volume primeiro).</summary>
    private const string OrdemDaClasse = "array_position(ARRAY['palma', 'volumoso', 'concentrado', 'ureia', 'mineral'], x.classe)";

    /// <summary>Os alimentos que valem da fazenda, na ordem do cocho (palma, volumoso, concentrado, ureia, mineral) e pelo nome.</summary>
    public async Task<IReadOnlyList<Ingrediente>> ListarAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaIngrediente>(Sql($"x.fazenda_id = @fazendaId AND x.cancelado_em IS NULL ORDER BY {OrdemDaClasse}, lower(x.nome)"),
            new { fazendaId })).Select(l => l.ParaDominio())];
    }

    /// <summary>Um alimento da fazenda, mesmo excluído (para consulta); nulo: não existe ou é de outra fazenda.</summary>
    public async Task<Ingrediente?> ObterAsync(Guid fazendaId, long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QuerySingleOrDefaultAsync<LinhaIngrediente>(Sql("x.fazenda_id = @fazendaId AND x.id = @id"), new { fazendaId, id }))
            ?.ParaDominio();
    }

    /// <summary>
    /// Os alimentos que valem com o preço em uso: o mais recente entre o último informado e a última compra do produto
    /// ligado no estoque (<see cref="ServicoDieta.PrecoEmUso"/>).
    /// </summary>
    public async Task<IReadOnlyList<IngredienteComPreco>> ComPrecoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        var alimentos = await ListarAsync(fazendaId, cancelamento);
        if (alimentos.Count == 0) return [];
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var informados = (await conexao.QueryAsync<LinhaPreco>("""
            SELECT DISTINCT ON (p.ingrediente_id) p.id, p.ingrediente_id, p.preco_kg, p.data, u.nome AS usuario, p.criado_em
            FROM ingrediente_preco p JOIN usuario u ON u.id = p.usuario_id
            WHERE p.fazenda_id = @fazendaId AND p.cancelado_em IS NULL
            ORDER BY p.ingrediente_id, p.data DESC, p.id DESC
            """, new { fazendaId })).ToDictionary(p => p.IngredienteId, p => p.ParaDominio());
        var compras = (await conexao.QueryAsync<(long Id, string Tipo, string? Nome, decimal Kg, decimal Valor, DateOnly Data)>("""
            SELECT DISTINCT ON (tipo, lower(btrim(coalesce(nome, '')))) id, tipo, nome, kg, valor, data
            FROM racao_compra
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL
            ORDER BY tipo, lower(btrim(coalesce(nome, ''))), data DESC, id DESC
            """, new { fazendaId }))
            .Select(c => new CompraRacao(c.Id, new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(c.Tipo), c.Nome), c.Kg, c.Valor, c.Data));
        var ultimas = ServicoDieta.UltimasCompras(compras);
        return [.. alimentos.Select(a => new IngredienteComPreco(a, ServicoDieta.PrecoEmUso(informados.GetValueOrDefault(a.Id),
            a.Produto is { } produto ? ultimas.GetValueOrDefault(produto.Chave) : null)))];
    }

    /// <summary>Copia um alimento do catálogo para a fazenda, com a composição da tabela.</summary>
    public async Task<(ResultadoIngrediente Resultado, long? Id)> AdicionarDoCatalogoAsync(Guid fazendaId, string codigo, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            var id = await conexao.ExecuteScalarAsync<long?>("""
                INSERT INTO ingrediente (fazenda_id, codigo, nome, classe, nao_usual, ms_pct, pb_pct, ndt_pct, fdn_pct, ee_pct, usuario_id, envio)
                SELECT @fazendaId, codigo, nome, classe, nao_usual, ms_pct, pb_pct, ndt_pct, fdn_pct, ee_pct, @usuarioId, @envio
                FROM ingrediente_catalogo WHERE codigo = @codigo
                ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
                RETURNING id
                """, new { fazendaId, codigo, usuarioId, envio });
            if (id is not null) return (ResultadoIngrediente.Gravado, id);
            if (envio is null) return (ResultadoIngrediente.NaoEncontrado, null);
            var repetido = await conexao.ExecuteScalarAsync<long?>("SELECT id FROM ingrediente WHERE fazenda_id = @fazendaId AND envio = @envio",
                new { fazendaId, envio });
            return repetido is null ? (ResultadoIngrediente.NaoEncontrado, null) : (ResultadoIngrediente.Repetido, repetido);
        }
        catch (PostgresException erro) when (Unico(erro) is { } resultado)
        {
            return (resultado, null);
        }
    }

    /// <summary>Cadastra um alimento da fazenda (o mesmo <paramref name="envio"/> de novo não cadastra outra vez).</summary>
    public async Task<(ResultadoIngrediente Resultado, long? Id)> CadastrarAsync(Guid fazendaId, DadosIngrediente dados, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        try
        {
            var id = await conexao.ExecuteScalarAsync<long?>("""
                INSERT INTO ingrediente (fazenda_id, nome, classe, nao_usual, ms_pct, pb_pct, ndt_pct, fdn_pct, ee_pct, laudo, produto_tipo, produto_nome,
                                         usuario_id, envio)
                VALUES (@fazendaId, @Nome, @Classe, @NaoUsual, @MsPct, @PbPct, @NdtPct, @FdnPct, @EePct, @Laudo, @ProdutoTipo, @ProdutoNome,
                        @usuarioId, @envio)
                ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
                RETURNING id
                """, Parametros(dados, new { fazendaId, usuarioId, envio }));
            if (id is not null) return (ResultadoIngrediente.Gravado, id);
            return (ResultadoIngrediente.Repetido, await conexao.ExecuteScalarAsync<long?>(
                "SELECT id FROM ingrediente WHERE fazenda_id = @fazendaId AND envio = @envio", new { fazendaId, envio }));
        }
        catch (PostgresException erro) when (Unico(erro) is { } resultado)
        {
            return (resultado, null);
        }
    }

    /// <summary>
    /// Corrige o alimento no lugar (o antes e o depois vão para o rastro). Com <paramref name="versao"/>, recusa se outra
    /// pessoa corrigiu depois que o formulário abriu.
    /// </summary>
    public async Task<ResultadoIngrediente> CorrigirAsync(Guid fazendaId, long id, DadosIngrediente dados, Guid usuarioId, DateTimeOffset? versao = null,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        try
        {
            var feito = await conexao.ExecuteAsync($"""
                UPDATE ingrediente
                SET nome = @Nome, classe = @Classe, nao_usual = @NaoUsual, ms_pct = @MsPct, pb_pct = @PbPct, ndt_pct = @NdtPct, fdn_pct = @FdnPct,
                    ee_pct = @EePct, laudo = @Laudo, produto_tipo = @ProdutoTipo, produto_nome = @ProdutoNome
                WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL AND {Rastros.MesmaVersao}
                """, Parametros(dados, new { id, fazendaId, versao }), transacao) == 1;
            var resultado = feito ? ResultadoCorrecao.Corrigido : await Rastros.PorQueNaoCorrigiuAsync(conexao, transacao, "ingrediente", fazendaId, id);
            await transacao.CommitAsync(cancelamento);
            return resultado switch
            {
                ResultadoCorrecao.Corrigido => ResultadoIngrediente.Gravado,
                ResultadoCorrecao.AlteradoPorOutro => ResultadoIngrediente.AlteradoPorOutro,
                _ => ResultadoIngrediente.NaoEncontrado,
            };
        }
        catch (PostgresException erro) when (Unico(erro) is { } resultado)
        {
            return resultado;
        }
    }

    /// <summary>
    /// Exclui o alimento: sai das telas e das contas, fica guardado e no rastro. <see cref="ResultadoIngrediente.EmUso"/>:
    /// está na dieta de um ciclo que vale (o banco recusa).
    /// </summary>
    public async Task<ResultadoIngrediente> ExcluirAsync(Guid fazendaId, long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await RepositorioAlteracoes.DefinirResponsavelAsync(conexao, transacao, usuarioId);
        try
        {
            var feito = await conexao.ExecuteAsync(
                "UPDATE ingrediente SET cancelado_em = now() WHERE id = @id AND fazenda_id = @fazendaId AND cancelado_em IS NULL",
                new { id, fazendaId }, transacao) == 1;
            await transacao.CommitAsync(cancelamento);
            return feito ? ResultadoIngrediente.Gravado : ResultadoIngrediente.NaoEncontrado;
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation && erro.MessageText.Contains("em uso", StringComparison.Ordinal))
        {
            return ResultadoIngrediente.EmUso;
        }
    }

    // Preço ------------------------------------------------------------------------------------------------------------

    /// <summary>Os preços informados que valem de um alimento, do mais novo para o mais antigo.</summary>
    public async Task<IReadOnlyList<PrecoIngrediente>> PrecosAsync(Guid fazendaId, long ingredienteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. (await conexao.QueryAsync<LinhaPreco>("""
            SELECT p.id, p.ingrediente_id, p.preco_kg, p.data, u.nome AS usuario, p.criado_em
            FROM ingrediente_preco p JOIN usuario u ON u.id = p.usuario_id
            WHERE p.fazenda_id = @fazendaId AND p.ingrediente_id = @ingredienteId AND p.cancelado_em IS NULL
            ORDER BY p.data DESC, p.id DESC
            """, new { fazendaId, ingredienteId })).Select(p => p.ParaDominio())];
    }

    /// <summary>
    /// Grava o preço do quilo (como chega) para o dia. Falso: o mesmo <paramref name="envio"/> já tinha gravado ou o
    /// alimento não vale (excluído ou de outra fazenda).
    /// </summary>
    public async Task<bool> GravarPrecoAsync(Guid fazendaId, long ingredienteId, decimal precoKg, DateOnly data, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO ingrediente_preco (ingrediente_id, fazenda_id, preco_kg, data, usuario_id, envio)
            SELECT id, fazenda_id, @precoKg, @data, @usuarioId, @envio
            FROM ingrediente WHERE id = @ingredienteId AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            ON CONFLICT (fazenda_id, envio) WHERE envio IS NOT NULL DO NOTHING
            """, new { fazendaId, ingredienteId, precoKg, data, usuarioId, envio }) == 1;
    }

    /// <summary>Exclui um preço informado (sai da conta, fica guardado). Falso: não existe, é de outro alimento ou já saiu.</summary>
    public async Task<bool> ExcluirPrecoAsync(Guid fazendaId, long ingredienteId, long precoId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE ingrediente_preco SET cancelado_em = now(), cancelado_por = @usuarioId
            WHERE id = @precoId AND ingrediente_id = @ingredienteId AND fazenda_id = @fazendaId AND cancelado_em IS NULL
            """, new { fazendaId, ingredienteId, precoId, usuarioId }) == 1;
    }

    // ------------------------------------------------------------------------------------------------------------------

    private static ResultadoIngrediente? Unico(PostgresException erro) =>
        erro.SqlState != PostgresErrorCodes.UniqueViolation ? null : erro.ConstraintName switch
        {
            "ux_ingrediente_nome" => ResultadoIngrediente.NomeEmUso,
            "ux_ingrediente_produto" => ResultadoIngrediente.ProdutoEmUso,
            _ => null,
        };

    private static DynamicParameters Parametros(DadosIngrediente dados, object extras)
    {
        var parametros = new DynamicParameters(extras);
        parametros.AddDynamicParams(new
        {
            Nome = dados.Nome.Trim(),
            Classe = dados.Classe.Banco(),
            dados.NaoUsual,
            dados.Composicao.MsPct,
            dados.Composicao.PbPct,
            dados.Composicao.NdtPct,
            dados.Composicao.FdnPct,
            dados.Composicao.EePct,
            Laudo = string.IsNullOrWhiteSpace(dados.Laudo) ? null : dados.Laudo.Trim(),
            ProdutoTipo = dados.Produto?.Tipo.Banco(),
            ProdutoNome = string.IsNullOrWhiteSpace(dados.Produto?.Nome) ? null : dados.Produto.Nome.Trim(),
        });
        return parametros;
    }

    private static string Sql(string filtro) => $"""
        SELECT x.id, x.codigo, x.nome, x.classe, x.nao_usual, x.ms_pct, x.pb_pct, x.ndt_pct, x.fdn_pct, x.ee_pct, x.laudo, x.produto_tipo,
               x.produto_nome, {Rastros.Colunas}
        FROM ingrediente x {Rastros.Juncoes}
        WHERE {filtro}
        """;

    private sealed class LinhaCatalogo
    {
        public string Codigo { get; init; } = "";
        public string Nome { get; init; } = "";
        public string Classe { get; init; } = "";
        public bool NaoUsual { get; init; }
        public decimal MsPct { get; init; }
        public decimal PbPct { get; init; }
        public decimal NdtPct { get; init; }
        public decimal FdnPct { get; init; }
        public decimal EePct { get; init; }
        public string Fonte { get; init; } = "";
        public bool AValidar { get; init; }
        public int Ordem { get; init; }
        public DateTimeOffset? AtualizadoEm { get; init; }
        public string? AtualizadoPor { get; init; }

        public IngredienteCatalogo ParaDominio() => new(Codigo, Nome, ValoresBanco.DoBanco<ClasseIngrediente>(Classe), NaoUsual,
            new ComposicaoIngrediente(MsPct, PbPct, NdtPct, FdnPct, EePct), Fonte, AValidar, Ordem, AtualizadoEm, AtualizadoPor);
    }

    private sealed class LinhaIngrediente : LinhaComRastro
    {
        public long Id { get; init; }
        public string? Codigo { get; init; }
        public string Nome { get; init; } = "";
        public string Classe { get; init; } = "";
        public bool NaoUsual { get; init; }
        public decimal MsPct { get; init; }
        public decimal PbPct { get; init; }
        public decimal NdtPct { get; init; }
        public decimal FdnPct { get; init; }
        public decimal EePct { get; init; }
        public string? Laudo { get; init; }
        public string? ProdutoTipo { get; init; }
        public string? ProdutoNome { get; init; }

        public Ingrediente ParaDominio() => new(Id, Codigo, Nome, ValoresBanco.DoBanco<ClasseIngrediente>(Classe), NaoUsual,
            new ComposicaoIngrediente(MsPct, PbPct, NdtPct, FdnPct, EePct), Laudo,
            ProdutoTipo is null ? null : new ProdutoRacao(ValoresBanco.DoBanco<TipoSuplemento>(ProdutoTipo), ProdutoNome), Rastro);
    }

    private sealed class LinhaPreco
    {
        public long Id { get; init; }
        public long IngredienteId { get; init; }
        public decimal PrecoKg { get; init; }
        public DateOnly Data { get; init; }
        public string Usuario { get; init; } = "";
        public DateTimeOffset CriadoEm { get; init; }

        public PrecoIngrediente ParaDominio() => new(Id, IngredienteId, PrecoKg, Data, Usuario, CriadoEm);
    }
}
