using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>Onde vai o nome da área num mapa (graus, SIRGAS 2000) e quanto espaço ele tem, em metros.</summary>
public sealed record RotuloArea(Guid Id, double Lon, double Lat, double RaioMetros);

/// <summary>Desenho de uma área no mapa: o GeoJSON sai pronto do PostGIS e vai direto para o Leaflet.</summary>
public sealed record DesenhoArea(Guid Id, string Nome, string GeoJson);

public sealed class AreaImportada
{
    public string Nome { get; init; } = "";
    public TipoArea Tipo { get; init; }
    public decimal Tarefas { get; init; }
    public bool Nova { get; init; }
}

/// <summary>Uma fazenda que o usuário usa: como dono (<paramref name="Papel"/> nulo) ou na equipe.</summary>
public sealed record VinculoComFazenda(Guid UsuarioId, Guid FazendaId, string Fazenda, PapelEquipe? Papel);

public sealed record ResultadoImportacao(decimal TarefasFazenda, IReadOnlyList<AreaImportada> Areas, string? Aviso);

public sealed class RepositorioFazendas(FabricaConexao fabrica)
{
    private const string Colunas = """
        f.id, f.nome, f.municipio, f.uf, f.area_ha, f.tarefas, f.area_tarefas_informada AS tarefas_informadas, f.usuario_id, u.nome AS dono_nome, f.geom IS NOT NULL AS tem_desenho,
        f.car_codigo, (f.cadastro = 'produtor_car' AND f.conferida_em IS NULL) AS a_conferir,
        (SELECT string_agg(fa.usuario_id::text || ':' || fa.papel, ';') FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.removido_em IS NULL) AS equipe
        """;

    /// <summary>Fazendas que o usuário pode ver: o produtor as dele e as em que é da equipe; o administrador, todas (<paramref name="usuarioId"/> nulo).</summary>
    public async Task<IReadOnlyList<Fazenda>> ListarAsync(Guid? usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Fazenda>($"""
            SELECT {Colunas} FROM fazenda f JOIN usuario u ON u.id = f.usuario_id
            WHERE @usuarioId::uuid IS NULL OR f.usuario_id = @usuarioId
               OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.usuario_id = @usuarioId AND fa.removido_em IS NULL)
            ORDER BY lower(f.nome)
            """, new { usuarioId })];
    }

    /// <summary>
    /// De cada usuário, as fazendas que ele usa (dono ou equipe), para a lista de acessos da área técnica mostrar quem
    /// ainda não está ligado a nenhuma.
    /// </summary>
    public async Task<IReadOnlyList<VinculoComFazenda>> VinculosAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid UsuarioId, Guid FazendaId, string Fazenda, string? Papel)>("""
            SELECT f.usuario_id, f.id, f.nome, NULL::text FROM fazenda f
            UNION ALL
            SELECT fa.usuario_id, f.id, f.nome, fa.papel FROM fazenda_acesso fa JOIN fazenda f ON f.id = fa.fazenda_id WHERE fa.removido_em IS NULL
            ORDER BY 3
            """);
        return [.. linhas.Select(l => new VinculoComFazenda(l.UsuarioId, l.FazendaId, l.Fazenda,
            l.Papel is null ? null : ValoresBanco.DoBanco<PapelEquipe>(l.Papel)))];
    }

    /// <summary>O usuário é o dono da fazenda (a equipe e o "baixar os dados" são dele).</summary>
    public async Task<bool> EhDonoAsync(Guid usuarioId, Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM fazenda WHERE id = @fazendaId AND usuario_id = @usuarioId)", new { usuarioId, fazendaId });
    }

    public async Task<Fazenda?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Fazenda>(
            $"SELECT {Colunas} FROM fazenda f JOIN usuario u ON u.id = f.usuario_id WHERE f.id = @id", new { id });
    }

    /// <param name="tarefasInformadas">Área da planta do técnico; nula para usar a calculada pelo desenho.</param>
    public async Task<Guid> CriarAsync(string nome, string municipio, string uf, Guid donoId, decimal? tarefasInformadas,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, area_tarefas_informada)
            VALUES (@nome, @municipio, @uf, @donoId, @tarefasInformadas) RETURNING id
            """, new { nome = nome.Trim(), municipio = municipio.Trim(), uf = uf.Trim().ToUpperInvariant(), donoId, tarefasInformadas });
    }

    /// <summary>
    /// A fazenda pelo CAR: o desenho do imóvel no SICAR (GeoJSON em EPSG:4674) vira o contorno e uma "Área aberta",
    /// como um KML só com o contorno; o número do CAR fica na fazenda. <paramref name="peloProdutor"/>: criada pelo
    /// próprio produtor, fica a conferir. Recusa o CAR que já está no Rebrota e o desenho que entra numa fazenda
    /// cadastrada (a mesma trava do KML), com a mensagem para a tela.
    /// </summary>
    public async Task<ResultadoFazendaCar> CriarPeloCarAsync(string nome, string municipio, string uf, Guid donoId, string codigo, string geoJson,
        bool peloProdutor, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            var id = await conexao.ExecuteScalarAsync<Guid>("""
                INSERT INTO fazenda (nome, municipio, uf, usuario_id, car_codigo, cadastro, geom)
                VALUES (@nome, @municipio, @uf, @donoId, @codigo, @cadastro,
                        ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_SetSRID(ST_GeomFromGeoJSON(@geoJson), 4674)), 3)))
                RETURNING id
                """, new
            {
                nome = nome.Trim(), municipio = municipio.Trim(), uf = uf.Trim().ToUpperInvariant(), donoId, codigo, geoJson,
                cadastro = peloProdutor ? "produtor_car" : "admin",
            }, transacao);
            await conexao.ExecuteAsync("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                SELECT id, 'Área aberta', 'Área aberta', 'pasto', geom FROM fazenda WHERE id = @id
                """, new { id }, transacao);
            await transacao.CommitAsync(cancelamento);
            return new(id, DesfechoFazendaCar.Criada, null);
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation && e.ConstraintName == "ux_fazenda_car")
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return new(null, DesfechoFazendaCar.CarJaCadastrado, null);
        }
        catch (Npgsql.PostgresException e) when (e.SqlState == Npgsql.PostgresErrorCodes.CheckViolation
            && e.MessageText.Contains("já está cadastrada", StringComparison.Ordinal))
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return new(null, DesfechoFazendaCar.EntraEmOutra, e.MessageText);
        }
    }

    /// <summary>A fazenda em que o CAR já está, ou nula.</summary>
    public async Task<Fazenda?> ComOCarAsync(string codigo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Fazenda>(
            $"SELECT {Colunas} FROM fazenda f JOIN usuario u ON u.id = f.usuario_id WHERE f.car_codigo = @codigo", new { codigo });
    }

    /// <summary>As fazendas que os produtores criaram pelo CAR e esperam a conferência, da mais antiga para a mais nova.</summary>
    public async Task<IReadOnlyList<Fazenda>> AConferirAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Fazenda>($"""
            SELECT {Colunas} FROM fazenda f JOIN usuario u ON u.id = f.usuario_id
            WHERE f.cadastro = 'produtor_car' AND f.conferida_em IS NULL
            ORDER BY f.criado_em
            """)];
    }

    /// <summary>Quantas fazendas o produtor criou pelo CAR e ainda esperam a conferência (o limite do cadastro próprio).</summary>
    public async Task<int> AConferirDoProdutorAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM fazenda WHERE usuario_id = @usuarioId AND cadastro = 'produtor_car' AND conferida_em IS NULL", new { usuarioId });
    }

    /// <summary>O administrador conferiu a fazenda criada pelo CAR: o satélite pode começar. Falso se não estava a conferir.</summary>
    public async Task<bool> ConferirAsync(Guid id, Guid adminId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE fazenda SET conferida_em = now(), conferida_por = @adminId
            WHERE id = @id AND cadastro = 'produtor_car' AND conferida_em IS NULL
            """, new { id, adminId }) == 1;
    }

    /// <param name="tarefasInformadas">Área da planta do técnico; nula para usar a calculada pelo desenho.</param>
    public async Task AlterarAsync(Guid id, string nome, string municipio, string uf, Guid donoId, decimal? tarefasInformadas,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE fazenda SET nome = @nome, municipio = @municipio, uf = @uf, usuario_id = @donoId,
                   area_tarefas_informada = @tarefasInformadas
            WHERE id = @id
            """, new { id, nome = nome.Trim(), municipio = municipio.Trim(), uf = uf.Trim().ToUpperInvariant(), donoId, tarefasInformadas });
    }

    /// <summary>
    /// Outras fazendas cadastradas que o desenho desta fazenda invade (além da folga de 0,5% da divisa traçada à
    /// mão), com quantas tarefas entram em cada uma. A trava do banco recusa o KML novo que invade; isto mostra as
    /// que já estavam assim antes da trava.
    /// </summary>
    public async Task<IReadOnlyList<(string Nome, decimal Tarefas)>> VizinhasInvadidasAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<(string, decimal)>("""
            SELECT o.nome, area_em_tarefas(ST_Intersection(o.geom, f.geom))
            FROM fazenda f JOIN fazenda o ON o.id <> f.id AND o.geom IS NOT NULL AND ST_Intersects(o.geom, f.geom)
            WHERE f.id = @id
              AND ST_Area(ST_Intersection(o.geom, f.geom)::geography) > greatest(1.0, ST_Area(f.geom::geography) * 0.005)
            ORDER BY 2 DESC
            """, new { id })];
    }

    /// <summary>Contorno da fazenda em GeoJSON (nulo antes do primeiro KML).</summary>
    public async Task<string?> ContornoAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<string?>("SELECT ST_AsGeoJSON(geom, 6) FROM fazenda WHERE id = @id", new { id });
    }

    /// <summary>
    /// Grava o desenho do KML: o contorno vira a fazenda; a primeira linha que divide a fazenda em duas
    /// partes separa caatinga (a menor) e área aberta (a maior), como no script; os outros polígonos são
    /// piquetes. Áreas já existentes com o mesmo nome original (o da importação, que não muda quando a
    /// área é renomeada) têm o desenho trocado (e as leituras apagadas pelo gatilho do banco, se o desenho
    /// mudou); o nome que o produtor vê fica como está. Áreas fora do KML ficam como estão.
    /// </summary>
    public async Task<ResultadoImportacao> ImportarDesenhoAsync(Guid fazendaId, DesenhoKml desenho, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);

        await conexao.ExecuteAsync("""
            UPDATE fazenda SET geom = ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_GeomFromText(@wkt, 4674)), 3)) WHERE id = @fazendaId
            """, new { fazendaId, wkt = KmlImportService.WktPoligono(desenho.Fazenda) }, transacao);

        List<(string Nome, TipoArea Tipo, string Wkt)> areas = [];
        string? aviso = null;
        foreach (var linha in desenho.Linhas)
        {
            var partes = (await conexao.QueryAsync<string>("""
                WITH f AS (SELECT geom AS g FROM fazenda WHERE id = @fazendaId),
                     l AS (SELECT ST_Snap(ST_GeomFromText(@linha, 4674), ST_Boundary(f.g), 1e-6) AS g FROM f)
                SELECT ST_AsText(d.geom)
                FROM f, l, ST_Dump(ST_Split(f.g, l.g)) d
                WHERE ST_Area(d.geom) > 0
                ORDER BY ST_Area(d.geom::geography)
                """, new { fazendaId, linha = KmlImportService.WktLinha(linha) }, transacao)).ToList();
            if (partes.Count == 2)
            {
                areas.Add(("Caatinga", TipoArea.Caatinga, partes[0]));
                areas.Add(("Área aberta", TipoArea.Pasto, partes[1]));
                aviso = null;
                break;
            }
            aviso = $"A linha \"{linha.Nome}\" não dividiu a fazenda em duas partes e foi ignorada.";
        }
        if (areas.Count == 0)
        {
            var inteira = await conexao.ExecuteScalarAsync<string>("SELECT ST_AsText(geom) FROM fazenda WHERE id = @fazendaId", new { fazendaId }, transacao);
            areas.Add(("Área aberta", TipoArea.Pasto, inteira!));
        }

        var nomes = new HashSet<string>(areas.Select(a => a.Nome), StringComparer.OrdinalIgnoreCase);
        foreach (var piquete in desenho.Piquetes)
        {
            var nome = piquete.Nome;
            for (var n = 2; !nomes.Add(nome); n++) nome = $"{piquete.Nome} ({n})";
            // "Açude do Meio", "Represa velha"...: represa; o resto é piquete
            areas.Add((nome, KmlImportService.EhRepresa(piquete.Nome) ? TipoArea.Represa : TipoArea.Piquete, KmlImportService.WktPoligono(piquete)));
        }

        List<AreaImportada> importadas = [];
        foreach (var (nome, tipo, wkt) in areas)
        {
            importadas.Add(await conexao.QuerySingleAsync<AreaImportada>("""
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
                VALUES (@fazendaId, @nome, @nome, @tipo, ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_GeomFromText(@wkt, 4674)), 3)))
                ON CONFLICT (fazenda_id, (lower(nome_original))) DO UPDATE SET geom = excluded.geom
                RETURNING nome, tipo, tarefas, (xmax = 0) AS nova
                """, new { fazendaId, nome, tipo = tipo.Banco(), wkt }, transacao));
        }

        var tarefas = await conexao.ExecuteScalarAsync<decimal>("SELECT tarefas FROM fazenda WHERE id = @fazendaId", new { fazendaId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return new ResultadoImportacao(tarefas, importadas, aviso);
    }
}

public sealed class RepositorioAreas(FabricaConexao fabrica)
{
    private const string Colunas =
        "id, fazenda_id, nome, nome_original, tipo, tarefas, area_tarefas_informada AS tarefas_informadas, ativa, leitura_liberada, reserva_legal, desenho_alterado_em, profundidade_m, numero, " +
        "informada, pasto_id, cheia_informada_m2, coberta_plantas, nivel_pct::int AS nivel_pct, nivel_em";

    public async Task<IReadOnlyList<Area>> ListarDaFazendaAsync(Guid fazendaId, bool soAtivas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Area>($"""
            SELECT {Colunas} FROM area
            WHERE fazenda_id = @fazendaId AND (ativa OR NOT @soAtivas)
            ORDER BY ativa DESC, coalesce(area_tarefas_informada, tarefas) DESC, lower(nome)
            """, new { fazendaId, soAtivas })];
    }

    /// <summary>
    /// Áreas ativas que o produtor vê: os pastos e as represas do produtor (<see cref="RepresaDoProdutor"/>; some a represa
    /// achada pelo satélite fora da cerca). A área técnica usa <see cref="ListarDaFazendaAsync"/>, que traz todas.
    /// </summary>
    public async Task<IReadOnlyList<Area>> ListarDoProdutorAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Area>($"""
            SELECT {Colunas} FROM area a
            WHERE a.fazenda_id = @fazendaId AND a.ativa AND (a.tipo <> 'represa' OR {RepresaDoProdutor.Condicao("a")})
            ORDER BY coalesce(a.area_tarefas_informada, a.tarefas) DESC, lower(a.nome)
            """, new { fazendaId })];
    }

    public async Task<Area?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<Area>($"SELECT {Colunas} FROM area WHERE id = @id", new { id });
    }

    public async Task<IReadOnlyList<DesenhoArea>> DesenhosAsync(IEnumerable<Guid> ids, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DesenhoArea>(
            "SELECT id, nome, ST_AsGeoJSON(geom, 6) AS geojson FROM area WHERE id = ANY(@ids)", new { ids = ids.ToArray() })];
    }

    /// <param name="nome">Nome do jeito do produtor; o nome original (da importação) não muda.</param>
    /// <param name="tarefasInformadas">Área da planta do técnico; nula para usar a calculada pelo desenho.</param>
    public async Task AlterarAsync(Guid id, string nome, TipoArea tipo, bool ativa, decimal? tarefasInformadas, bool reservaLegal,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE area SET nome = @nome, tipo = @tipo, ativa = @ativa, area_tarefas_informada = @tarefasInformadas, reserva_legal = @reservaLegal,
                   profundidade_m = CASE WHEN @tipo = 'represa' THEN profundidade_m END
            WHERE id = @id
            """, new { id, nome = nome.Trim(), tipo = tipo.Banco(), ativa, tarefasInformadas, reservaLegal });
    }

    /// <summary>
    /// O KML das áreas para o <c>analisar_fazenda.py</c>: o contorno da fazenda e as áreas que o script deve ler
    /// (<see cref="ZonasDoScript.Escolher"/>), com a geometria saída do PostGIS. Nulo se a fazenda não tem desenho.
    /// </summary>
    public async Task<string?> KmlParaOScriptAsync(Guid fazendaId, IReadOnlyList<ZonaDoScript> zonas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var fazenda = await conexao.QuerySingleOrDefaultAsync<(string Nome, string? Kml)>(
            "SELECT nome, ST_AsKML(geom, 7) FROM fazenda WHERE id = @fazendaId", new { fazendaId });
        if (fazenda.Kml is null) return null;
        var geometrias = (await conexao.QueryAsync<(Guid Id, string Kml)>(
                "SELECT id, ST_AsKML(geom, 7) FROM area WHERE fazenda_id = @fazendaId AND id = ANY(@ids)",
                new { fazendaId, ids = zonas.Select(z => z.Area.Id).ToArray() }))
            .ToDictionary(g => g.Id, g => g.Kml);
        return ZonasDoScript.MontarKml(fazenda.Nome, fazenda.Kml, zonas
            .Where(z => geometrias.ContainsKey(z.Area.Id))
            .Select(z => new FiguraDoScript(z.Zona, z.Area.Nome, geometrias[z.Area.Id])));
    }

    /// <summary>
    /// Onde escrever o nome de cada área num mapa: o centro do maior círculo que cabe dentro dela (fica longe das
    /// cercas mesmo num pasto comprido ou em "L", e fora das represas dentro dele) e o raio desse círculo em metros
    /// (o tamanho que o nome pode ter).
    /// </summary>
    public async Task<IReadOnlyList<RotuloArea>> RotulosAsync(IEnumerable<Guid> ids, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<RotuloArea>("""
            SELECT a.id, ST_X(c.center) AS lon, ST_Y(c.center) AS lat, ST_Distance(c.center::geography, c.nearest::geography) AS raio_metros
            FROM area a,
                 -- O nome do pasto desvia das represas que ficam dentro dele
                 LATERAL (SELECT CASE WHEN a.tipo = 'represa' THEN a.geom ELSE coalesce(ST_Difference(a.geom, (
                     SELECT ST_Union(r.geom) FROM area r
                     WHERE r.fazenda_id = a.fazenda_id AND r.ativa AND r.tipo = 'represa' AND ST_Intersects(r.geom, a.geom))), a.geom) END AS g) livre,
                 LATERAL ST_MaximumInscribedCircle(livre.g) c
            WHERE a.id = ANY(@ids)
            """, new { ids = ids.ToArray() })];
    }

    /// <summary>
    /// Nomes tomados na fazenda, com a área de cada um: o nome das áreas ativas e das que voltam se uma divisão for
    /// desfeita, e o nome original de todas (o banco não deixa repetir).
    /// </summary>
    public async Task<IReadOnlyList<NomeEmUso>> NomesEmUsoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<NomeEmUso>("""
            SELECT id AS areaid, nome FROM area
            WHERE fazenda_id = @fazendaId
              AND (ativa OR id IN (SELECT area_original_id FROM divisao_area WHERE fazenda_id = @fazendaId AND desfeita_em IS NULL))
            UNION
            SELECT id, nome_original FROM area WHERE fazenda_id = @fazendaId
            """, new { fazendaId })];
    }

    /// <summary>
    /// Troca o nome de áreas ativas da fazenda numa transação (o nome original, do KML ou da divisão, fica) e registra
    /// cada troca na história. Devolve o problema, ou nulo.
    /// </summary>
    public async Task<string?> RenomearAsync(Guid fazendaId, IReadOnlyDictionary<Guid, string> nomes, Guid usuarioId, DateOnly data,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        try
        {
            foreach (var (id, nome) in nomes)
            {
                var antigo = await conexao.ExecuteScalarAsync<string?>(
                    "SELECT nome FROM area WHERE id = @id AND fazenda_id = @fazendaId AND ativa FOR UPDATE", new { id, fazendaId }, transacao);
                var mudou = antigo is null ? 0 : await conexao.ExecuteAsync(
                    "UPDATE area SET nome = @nome WHERE id = @id", new { id, nome = nome.Trim() }, transacao);
                if (antigo is not null && antigo != nome.Trim())
                    await conexao.ExecuteAsync("""
                        INSERT INTO area_nome (area_id, fazenda_id, nome_antigo, nome_novo, data, usuario_id)
                        VALUES (@id, @fazendaId, @antigo, @nome, @data, @usuarioId)
                        """, new { id, fazendaId, antigo, nome = nome.Trim(), data, usuarioId }, transacao);
                if (mudou == 0)
                {
                    await transacao.RollbackAsync(CancellationToken.None);
                    return "Uma das áreas mudou enquanto você editava (foi dividida ou juntada). Confira os nomes de novo.";
                }
            }
            await transacao.CommitAsync(cancelamento);
            return null;
        }
        catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.UniqueViolation)
        {
            await transacao.RollbackAsync(CancellationToken.None);
            return "Dois pastos ficariam com o mesmo nome. Troque um deles por outro nome.";
        }
    }

    /// <summary>Trocas de nome dos pastos da fazenda, da mais antiga para a mais nova (linha do tempo).</summary>
    public async Task<IReadOnlyList<TrocaDeNome>> TrocasDeNomeAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<TrocaDeNome>(
            "SELECT nome_antigo, nome_novo, data FROM area_nome WHERE fazenda_id = @fazendaId ORDER BY criado_em", new { fazendaId })];
    }

    /// <summary>Outra área da mesma fazenda já usa o nome?</summary>
    public async Task<bool> NomeEmUsoAsync(Guid fazendaId, string nome, Guid idAtual, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM area WHERE fazenda_id = @fazendaId AND lower(nome) = lower(@nome) AND id <> @idAtual)",
            new { fazendaId, nome = nome.Trim(), idAtual });
    }
}
