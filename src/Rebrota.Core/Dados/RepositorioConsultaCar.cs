using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Consultas por CAR. Cada consulta é gravada uma vez e não muda (o banco recusa UPDATE e DELETE). A área do imóvel e a
/// área de cada ocorrência dentro dele saem do PostGIS; o GeoJSON do mapa também.
/// </summary>
public sealed class RepositorioConsultaCar(FabricaConexao fabrica)
{
    // O desenho do CAR é declarado e às vezes vem com nó ou volta torta: ST_MakeValid antes de qualquer conta
    internal const string GeometriaImovel = "ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_SetSRID(ST_GeomFromGeoJSON(@geometria), 4674)), 3))";
    // Polígono do INPE (4326) ou do IBAMA (4674): transformado para SIRGAS 2000 e corrigido
    private const string GeometriaFonte = "ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_Transform(ST_SetSRID(ST_GeomFromGeoJSON(@geometria), @srid), 4674)), 3))";
    // Alerta do MapBiomas (WKT em 4326)
    private const string GeometriaFonteWkt = "ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_Transform(ST_GeomFromText(@geometria, @srid), 4674)), 3))";
    // Desmatamento depois do marco: PRODES pela data da imagem (sem ela, pelo ano) e alerta pela data da detecção (ServicoConsultaCar.DepoisDoMarco)
    internal const string DepoisDoMarco = """
        ((o.fonte = 'prodes' AND CASE WHEN o.data_imagem IS NOT NULL THEN o.data_imagem > DATE '2019-07-31' ELSE o.ano > 2019 END)
         OR (o.fonte = 'alerta_mapbiomas' AND o.data_evento > DATE '2019-07-31'))
        """;

    /// <summary>Um ponto dentro do imóvel (para achar o bioma) e o retângulo em volta dele (para buscar no INPE).</summary>
    public async Task<(Ponto Ponto, Retangulo Retangulo)> PontoERetanguloAsync(string geometria, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var r = await conexao.QuerySingleAsync<(double Lon, double Lat, double MinLon, double MinLat, double MaxLon, double MaxLat)>($"""
            SELECT ST_X(p), ST_Y(p), ST_XMin(g), ST_YMin(g), ST_XMax(g), ST_YMax(g)
            FROM (SELECT g, ST_PointOnSurface(g) AS p FROM (SELECT {GeometriaImovel} AS g) a) b
            """, new { geometria });
        return (new Ponto(r.Lon, r.Lat), new Retangulo(r.MinLon, r.MinLat, r.MaxLon, r.MaxLat));
    }

    /// <summary>
    /// Grava a consulta, o que caiu dentro do imóvel e os pontos perto dele, numa transação. Polígono que não toca o imóvel
    /// (ou só encosta na divisa) não entra; ponto a mais de 1 km também não; o mesmo polígono ou ponto repetido entra uma vez.
    /// </summary>
    /// <remarks>
    /// <paramref name="complemento"/>: as fontes novas (situação de cada uma, referências, relevo e as classes dos mapas).
    /// Os processos minerários saem da base da ANM carregada no banco; as classes dos mapas são juntadas, recortadas pelo
    /// imóvel e medidas aqui. Com o que o CAR declara, também se gravam a reserva legal sem vegetação nativa declarada e a
    /// área sem vegetação nativa nem uso declarados.
    /// </remarks>
    public Task<Guid> GravarAsync(Guid usuarioId, ImovelSicar imovel, Bioma? bioma, SituacoesConsulta situacoes,
        IEnumerable<PoligonoFonte> poligonos, IEnumerable<PontoFonte> pontos, CancellationToken cancelamento = default) =>
        GravarAsync(usuarioId, imovel, bioma, situacoes, poligonos, pontos, ComplementoConsulta.Nenhum, cancelamento);

    /// <inheritdoc cref="GravarAsync(Guid, ImovelSicar, Bioma?, SituacoesConsulta, IEnumerable{PoligonoFonte}, IEnumerable{PontoFonte}, CancellationToken)"/>
    public async Task<Guid> GravarAsync(Guid usuarioId, ImovelSicar imovel, Bioma? bioma, SituacoesConsulta situacoes,
        IEnumerable<PoligonoFonte> poligonos, IEnumerable<PontoFonte> pontos, ComplementoConsulta complemento,
        CancellationToken cancelamento = default)
    {
        var relevo = complemento.Relevo == SituacaoFonte.Ok ? complemento.DadosRelevo : null;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<Guid>($"""
            INSERT INTO consulta_car (usuario_id, codigo, status_imovel, condicao, area_declarada_ha, municipio, cod_municipio_ibge,
                                      modulos_fiscais, tipo_imovel, criado_no_car, atualizado_no_car, sicar_campos, geom, bioma,
                                      situacao_prodes, situacao_areas_protegidas, situacao_embargos, situacao_autos, situacao_queimadas,
                                      queimadas_desde, situacao_alertas, situacao_mineracao, situacao_car_temas, situacao_certificacao,
                                      situacao_cobertura, situacao_pastagem, situacao_relevo, mineracao_base_em, car_retificacoes,
                                      car_ultima_retificacao, cobertura_referencia, cobertura_ano, pastagem_referencia, pastagem_ano,
                                      relevo_referencia, altitude_minima_m, altitude_maxima_m, altitude_media_m, declividade_media_pct,
                                      certificacao_snci)
            VALUES (@usuarioId, @codigo, @status, @condicao, @area, @municipio, @ibge, @modulos, @tipo, @criado, @atualizado,
                    @campos::jsonb, {GeometriaImovel}, @bioma, @prodes, @areasProtegidas, @embargos, @autos, @queimadas, @queimadasDesde,
                    @alertas, @mineracao, @carTemas, @certificacao, @cobertura, @pastagem, @situacaoRelevo, @mineracaoBaseEm, @retificacoes,
                    @ultimaRetificacao, @coberturaReferencia, @coberturaAno, @pastagemReferencia, @pastagemAno, @relevoReferencia,
                    @altitudeMinima, @altitudeMaxima, @altitudeMedia, @declividadeMedia, @certificacaoSnci)
            RETURNING id
            """, new
        {
            usuarioId, codigo = imovel.Codigo, status = imovel.Status, condicao = imovel.Condicao, area = imovel.AreaHa,
            municipio = imovel.Municipio, ibge = imovel.CodMunicipioIbge, modulos = imovel.ModulosFiscais, tipo = imovel.Tipo,
            criado = imovel.CriadoEm, atualizado = imovel.AtualizadoEm, campos = imovel.CamposJson, geometria = imovel.GeometriaGeoJson,
            bioma = bioma?.Banco(), prodes = situacoes.Prodes.Banco(), areasProtegidas = situacoes.AreasProtegidas.Banco(),
            embargos = situacoes.Embargos.Banco(), autos = situacoes.Autos.Banco(), queimadas = situacoes.Queimadas.Banco(),
            queimadasDesde = situacoes.QueimadasDesde,
            alertas = complemento.Alertas?.Banco(), mineracao = complemento.Mineracao?.Banco(), carTemas = complemento.CarTemas?.Banco(),
            certificacao = complemento.Certificacao?.Banco(),
            certificacaoSnci = complemento.Certificacao is null ? null : complemento.CertificacaoSnci, cobertura = complemento.Cobertura?.Banco(), pastagem = complemento.Pastagem?.Banco(),
            situacaoRelevo = relevo is null && complemento.Relevo == SituacaoFonte.Ok ? SituacaoFonte.ForaDoAr.Banco() : complemento.Relevo?.Banco(),
            mineracaoBaseEm = complemento.MineracaoBaseEm, retificacoes = complemento.CarRetificacoes, ultimaRetificacao = complemento.CarUltimaRetificacao,
            coberturaReferencia = complemento.CoberturaReferencia, coberturaAno = complemento.CoberturaAno,
            pastagemReferencia = complemento.PastagemReferencia, pastagemAno = complemento.PastagemAno,
            relevoReferencia = relevo?.Referencia, altitudeMinima = relevo?.AltitudeMinimaM, altitudeMaxima = relevo?.AltitudeMaximaM,
            altitudeMedia = relevo?.AltitudeMediaM, declividadeMedia = relevo?.DeclividadeMediaPct,
        }, transacao);

        foreach (var p in poligonos)
        {
            await conexao.ExecuteAsync($"""
                INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, bioma, id_externo, nome, ano, data_imagem, satelite, sensor, geom,
                                                     numero, data_evento, descricao, local_aproximado, data_publicacao, fase, substancia,
                                                     titular, uso)
                SELECT @id, @fonte, @bioma, @idExterno, @nome, @ano, @data, @satelite, @sensor, x.g, @numero, @dataEvento, @descricao, @aproximado,
                       @dataPublicacao, @fase, @substancia, @titular, @uso
                FROM (SELECT {(p.GeometriaWkt ? GeometriaFonteWkt : GeometriaFonte)} AS g) x, consulta_car c
                WHERE c.id = @id AND NOT ST_IsEmpty(x.g) AND ST_Intersects(x.g, c.geom) AND ST_Area(ST_Intersection(x.g, c.geom)) > 0
                ON CONFLICT (consulta_id, fonte, id_externo) DO NOTHING
                """, new
            {
                id, fonte = p.Fonte.Banco(), bioma = p.Bioma?.Banco(), idExterno = p.IdExterno,
                nome = p.Nome is { Length: > 300 } n ? n[..300] : p.Nome, ano = p.Ano, data = p.DataImagem,
                satelite = p.Satelite, sensor = p.Sensor, geometria = p.GeometriaGeoJson, srid = p.Srid,
                numero = p.Numero, dataEvento = p.DataEvento, descricao = p.Descricao, aproximado = p.LocalAproximado,
                dataPublicacao = p.DataPublicacao, fase = p.Fase, substancia = p.Substancia, titular = p.Titular, uso = p.Uso,
            }, transacao);
        }
        if (complemento.Mineracao == SituacaoFonte.Ok)
        {
            // A base da ANM já está no banco (pipeline/carregar_sigmine.py): o cruzamento é aqui, com a cópia na consulta
            await conexao.ExecuteAsync("""
                INSERT INTO consulta_car_ocorrencia (consulta_id, fonte, id_externo, numero, descricao, fase, substancia, titular, uso, geom)
                SELECT @id, 'mineracao', 'anm-' || b.processo, b.processo, b.ultimo_evento, b.fase, b.substancia, b.titular, b.uso, b.geom
                FROM base_mineracao_processo b, consulta_car c
                WHERE c.id = @id AND b.geom && c.geom AND ST_Intersects(b.geom, c.geom) AND ST_Area(ST_Intersection(b.geom, c.geom)) > 0
                ON CONFLICT (consulta_id, fonte, id_externo) DO NOTHING
                """, new { id }, transacao);
        }
        foreach (var camada in complemento.Camadas)
        {
            await conexao.ExecuteAsync("""
                INSERT INTO consulta_car_camada (consulta_id, camada, classe, geom)
                SELECT @id, @camada, @classe, ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_Union(
                           ST_MakeValid(ST_SetSRID(ST_GeomFromGeoJSON(g), 4674)))), 3))
                FROM unnest(@geometrias::text[]) AS g
                HAVING count(*) > 0
                ON CONFLICT (consulta_id, camada, classe) DO NOTHING
                """, new { id, camada = camada.Camada.Banco(), classe = camada.Classe, geometrias = camada.Geometrias.ToArray() }, transacao);
        }
        if (complemento.CarTemas == SituacaoFonte.Ok)
        {
            // Reserva legal declarada sem vegetação nativa declarada (a recompor, pelo que o CAR declara) e o que sobra do
            // imóvel sem vegetação nativa, uso consolidado, pousio nem servidão declarados (regeneração ou aberto depois de 2008)
            await conexao.ExecuteAsync("""
                WITH temas AS (SELECT classe, geom FROM consulta_car_camada WHERE consulta_id = @id AND camada = 'car_tema'),
                     rl AS (SELECT ST_Union(geom) AS g FROM temas WHERE classe IN ('rl_proposta', 'rl_averbada', 'rl_aprovada')),
                     vegetacao AS (SELECT ST_Union(geom) AS g FROM temas WHERE classe = 'vegetacao_nativa'),
                     declarado AS (SELECT ST_Union(geom) AS g FROM temas
                                   WHERE classe IN ('vegetacao_nativa', 'area_consolidada', 'area_pousio', 'servidao'))
                INSERT INTO consulta_car_camada (consulta_id, camada, classe, geom)
                SELECT @id, 'car_tema', x.classe, ST_Multi(ST_CollectionExtract(x.g, 3))
                FROM (SELECT 'rl_sem_vegetacao' AS classe,
                             CASE WHEN vegetacao.g IS NULL THEN rl.g ELSE ST_Difference(rl.g, vegetacao.g) END AS g
                      FROM rl, vegetacao WHERE rl.g IS NOT NULL
                      UNION ALL
                      SELECT 'sem_declaracao', CASE WHEN declarado.g IS NULL THEN c.geom ELSE ST_Difference(c.geom, declarado.g) END
                      FROM consulta_car c, declarado WHERE c.id = @id) x
                WHERE x.g IS NOT NULL AND NOT ST_IsEmpty(x.g)
                ON CONFLICT (consulta_id, camada, classe) DO NOTHING
                """, new { id }, transacao);
        }
        foreach (var p in pontos)
        {
            await conexao.ExecuteAsync("""
                INSERT INTO consulta_car_ponto (consulta_id, fonte, id_externo, data, numero, descricao, tipo, situacao, valor, satelite, geom)
                SELECT @id, @fonte, @idExterno, @data, @numero, @descricao, @tipo, @situacao, @valor, @satelite, x.g
                FROM (SELECT ST_SetSRID(ST_MakePoint(@lon, @lat), 4674) AS g) x, consulta_car c
                WHERE c.id = @id AND ST_DWithin(x.g::geography, c.geom::geography, @metros)
                ON CONFLICT (consulta_id, fonte, id_externo) DO NOTHING
                """, new
            {
                id, fonte = p.Fonte.Banco(), idExterno = p.IdExterno, data = p.Data, numero = p.Numero, descricao = p.Descricao,
                tipo = p.Tipo, situacao = p.Situacao, valor = p.Valor, satelite = p.Satelite, lon = p.Lon, lat = p.Lat,
                metros = (double)Servicos.ServicoConsultaCar.MetrosAoRedor,
            }, transacao);
        }
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    private const string Colunas = $"""
        c.id, c.usuario_id, u.nome AS usuario_nome, c.consultado_em, c.codigo, c.uf, c.status_imovel, c.condicao, c.area_declarada_ha,
        c.municipio, c.cod_municipio_ibge, c.modulos_fiscais, c.tipo_imovel, c.criado_no_car, c.atualizado_no_car, c.area_ha,
        c.bioma, c.situacao_prodes, c.situacao_areas_protegidas, c.situacao_embargos, c.situacao_autos, c.situacao_queimadas,
        c.queimadas_desde, c.situacao_alertas, c.situacao_mineracao, c.situacao_car_temas, c.situacao_certificacao, c.situacao_cobertura,
        c.situacao_pastagem, c.situacao_relevo, c.mineracao_base_em, c.car_retificacoes, c.car_ultima_retificacao, c.cobertura_referencia,
        c.cobertura_ano, c.pastagem_referencia, c.pastagem_ano, c.relevo_referencia, c.altitude_minima_m, c.altitude_maxima_m,
        c.altitude_media_m, c.declividade_media_pct, c.certificacao_snci,
        (SELECT coalesce(round((ST_Area(ST_CollectionExtract(ST_Union(ST_Intersection(o.geom, c.geom)), 3)::geography) / 10000.0)::numeric, 4), 0)
         FROM consulta_car_ocorrencia o WHERE o.consulta_id = c.id AND o.fonte = 'mineracao') AS area_mineracao_ha,
        (SELECT coalesce(round((ST_Area(ST_CollectionExtract(ST_Union(ST_Intersection(o.geom, c.geom)), 3)::geography) / 10000.0)::numeric, 4), 0)
         FROM consulta_car_ocorrencia o WHERE o.consulta_id = c.id AND {DepoisDoMarco}) AS area_depois_do_marco_ha
        """;

    public async Task<ConsultaCar?> ObterAsync(Guid id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaConsulta>($"""
            SELECT {Colunas}, ST_AsGeoJSON(c.geom, 7) AS geo_json
            FROM consulta_car c JOIN usuario u ON u.id = c.usuario_id
            WHERE c.id = @id
            """, new { id });
        return linha?.Converter();
    }

    /// <summary>
    /// As classes dos mapas da consulta (já dentro do imóvel), com o desenho para o mapa quando <paramref name="comDesenho"/>.
    /// </summary>
    public async Task<IReadOnlyList<CamadaCar>> CamadasAsync(Guid consultaId, bool comDesenho = true, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaCamada>($"""
            SELECT camada, classe, area_ha, {(comDesenho ? "ST_AsGeoJSON(geom, 6)" : "''")} AS geo_json
            FROM consulta_car_camada WHERE consulta_id = @consultaId
            ORDER BY camada, area_ha DESC, id
            """, new { consultaId });
        return [.. linhas.Select(l => new CamadaCar(ValoresBanco.DoBanco<CamadaMapa>(l.Camada), l.Classe, l.AreaHa, l.GeoJson))];
    }

    /// <summary>
    /// A base de processos minerários da ANM: se já foi carregada alguma vez (de qualquer UF; sem carga nenhuma, a fonte
    /// não está ligada) e o dia (horário de Brasília) da última carga da UF, nulo se a UF nunca foi carregada.
    /// </summary>
    public async Task<(bool Ligada, DateOnly? CarregadaEm)> BaseMineracaoAsync(string uf, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleAsync<(bool Ligada, DateTimeOffset? Quando)>("""
            SELECT EXISTS (SELECT 1 FROM base_carga WHERE base = 'sigmine'),
                   (SELECT max(carregado_em) FROM base_carga WHERE base = 'sigmine' AND uf = @uf)
            """, new { uf });
        return (linha.Ligada, linha.Quando is { } q ? Servicos.HorarioOficial.Dia(q) : null);
    }

    /// <summary>O que caiu dentro do imóvel, com só a parte de dentro no GeoJSON (para o mapa).</summary>
    public async Task<IReadOnlyList<OcorrenciaCar>> OcorrenciasAsync(Guid consultaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaOcorrencia>("""
            SELECT o.fonte, o.bioma, o.id_externo, o.nome, o.ano, o.data_imagem, o.satelite, o.sensor, o.area_poligono_ha, o.area_dentro_ha,
                   o.numero, o.data_evento, o.descricao, o.local_aproximado, o.data_publicacao, o.fase, o.substancia, o.titular, o.uso,
                   ST_AsGeoJSON(ST_CollectionExtract(ST_Intersection(o.geom, c.geom), 3), 7) AS geo_json
            FROM consulta_car_ocorrencia o JOIN consulta_car c ON c.id = o.consulta_id
            WHERE o.consulta_id = @consultaId
            ORDER BY o.fonte, o.ano, o.data_imagem, o.id
            """, new { consultaId });
        return [.. linhas.Select(l => l.Converter())];
    }

    /// <summary>Autos de infração e focos de queimada da consulta, do mais novo para o mais velho.</summary>
    public async Task<IReadOnlyList<PontoCar>> PontosAsync(Guid consultaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaPonto>("""
            SELECT consulta_id, fonte, id_externo, ST_X(geom) AS lon, ST_Y(geom) AS lat, data, numero, descricao, tipo, situacao, valor,
                   satelite, distancia_m
            FROM consulta_car_ponto WHERE consulta_id = @consultaId
            ORDER BY fonte, data DESC NULLS LAST, distancia_m, id
            """, new { consultaId });
        return [.. linhas.Select(l => l.Converter())];
    }

    /// <summary>A consulta mais nova da pessoa para o mesmo código, feita depois de <paramref name="desde"/>.</summary>
    public async Task<(Guid Id, DateTimeOffset Quando)?> RecenteAsync(Guid usuarioId, string codigo, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QueryFirstOrDefaultAsync<LinhaRecente>("""
            SELECT id, consultado_em AS quando FROM consulta_car
            WHERE usuario_id = @usuarioId AND codigo = @codigo AND consultado_em >= @desde
            ORDER BY consultado_em DESC LIMIT 1
            """, new { usuarioId, codigo, desde });
        return linha is null ? null : (linha.Id, linha.Quando);
    }

    /// <summary>Quantas consultas a pessoa gravou desde o instante (o limite por hora).</summary>
    public async Task<int> ContarDesdeAsync(Guid usuarioId, DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM consulta_car WHERE usuario_id = @usuarioId AND consultado_em >= @desde",
            new { usuarioId, desde });
    }

    // Desmatamento do PRODES, alerta do MapBiomas ou embargo dentro do imóvel: o que a lista mostra em selo
    private const string ComOcorrencia = """
        EXISTS (SELECT 1 FROM consulta_car_ocorrencia o WHERE o.consulta_id = c.id AND o.fonte IN ('prodes', 'alerta_mapbiomas', 'embargo_ibama', 'embargo_icmbio'))
        """;

    // A busca e o filtro de "Minhas consultas"; o município sem acento e minúsculo, o código como está gravado
    private const string FiltroDaLista = $"""
        c.usuario_id = @usuarioId
        AND (@municipio::text IS NULL
             OR translate(lower(coalesce(c.municipio, '')), 'áàâãäéèêëíìîïóòôõöúùûüç', 'aaaaaeeeeiiiiooooouuuuc') LIKE '%' || @municipio || '%'
             OR c.codigo LIKE '%' || @codigo || '%')
        AND (@filtro <> 'ocorrencia' OR {ComOcorrencia})
        AND (@filtro <> 'limpas' OR (c.situacao_prodes = 'ok' AND NOT {ComOcorrencia}))
        AND (@filtro <> 'local' OR EXISTS (SELECT 1 FROM consulta_local l WHERE l.consulta_id = c.id AND l.usuario_id = c.usuario_id))
        AND (@filtro <> 'anotacao' OR EXISTS (SELECT 1 FROM consulta_car_nota n WHERE n.consulta_id = c.id))
        """;

    /// <summary>
    /// "Minhas consultas", da mais nova para a mais velha, com o desmatamento de cada uma (sem desenho), quantas anotações
    /// tem e o total que a busca acha (a lista para em <paramref name="limite"/>).
    /// </summary>
    public async Task<(IReadOnlyList<ResumoConsultaCar> Consultas, ILookup<Guid, OcorrenciaCar> Ocorrencias, int Total)> ListarAsync(Guid usuarioId,
        int limite, BuscaConsultas? busca = null, CancellationToken cancelamento = default)
    {
        busca ??= BuscaConsultas.Nenhuma;
        var parametros = new { usuarioId, limite, municipio = busca.Municipio, codigo = busca.Codigo, filtro = BuscaConsultas.Chaves[busca.Filtro] };
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var consultas = (await conexao.QueryAsync<ResumoConsultaCar>($"""
            SELECT c.id, c.codigo, c.municipio, c.uf, c.consultado_em, c.area_ha, u.nome AS usuario_nome, c.situacao_prodes,
                   (SELECT count(*) FROM consulta_car_nota n WHERE n.consulta_id = c.id)::int AS notas
            FROM consulta_car c JOIN usuario u ON u.id = c.usuario_id
            WHERE {FiltroDaLista}
            ORDER BY c.consultado_em DESC LIMIT @limite
            """, parametros)).ToList();
        var total = consultas.Count < limite ? consultas.Count
            : await conexao.ExecuteScalarAsync<int>($"SELECT count(*) FROM consulta_car c WHERE {FiltroDaLista}", parametros);
        var ids = consultas.Select(c => c.Id).ToArray();
        var ocorrencias = await conexao.QueryAsync<LinhaOcorrencia>("""
            SELECT consulta_id, fonte, bioma, id_externo, nome, ano, data_imagem, satelite, sensor, area_poligono_ha, area_dentro_ha, '' AS geo_json,
                   numero, data_evento, descricao, local_aproximado, data_publicacao, fase, substancia, titular, uso
            FROM consulta_car_ocorrencia WHERE consulta_id = ANY(@ids)
            """, new { ids });
        return (consultas, ocorrencias.ToLookup(o => o.ConsultaId, o => o.Converter()), total);
    }

    private sealed class LinhaConsulta
    {
        public Guid Id { get; init; }
        public Guid UsuarioId { get; init; }
        public string UsuarioNome { get; init; } = "";
        public DateTimeOffset ConsultadoEm { get; init; }
        public string Codigo { get; init; } = "";
        public string Uf { get; init; } = "";
        public string? StatusImovel { get; init; }
        public string? Condicao { get; init; }
        public decimal? AreaDeclaradaHa { get; init; }
        public string? Municipio { get; init; }
        public int? CodMunicipioIbge { get; init; }
        public decimal? ModulosFiscais { get; init; }
        public string? TipoImovel { get; init; }
        public DateTimeOffset? CriadoNoCar { get; init; }
        public DateTimeOffset? AtualizadoNoCar { get; init; }
        public decimal AreaHa { get; init; }
        public string? Bioma { get; init; }
        public string SituacaoProdes { get; init; } = "";
        public string SituacaoAreasProtegidas { get; init; } = "";
        public string? SituacaoEmbargos { get; init; }
        public string? SituacaoAutos { get; init; }
        public string? SituacaoQueimadas { get; init; }
        public int? QueimadasDesde { get; init; }
        public string? SituacaoAlertas { get; init; }
        public string? SituacaoMineracao { get; init; }
        public string? SituacaoCarTemas { get; init; }
        public string? SituacaoCertificacao { get; init; }
        public bool? CertificacaoSnci { get; init; }
        public string? SituacaoCobertura { get; init; }
        public string? SituacaoPastagem { get; init; }
        public string? SituacaoRelevo { get; init; }
        public DateOnly? MineracaoBaseEm { get; init; }
        public int? CarRetificacoes { get; init; }
        public DateOnly? CarUltimaRetificacao { get; init; }
        public string? CoberturaReferencia { get; init; }
        public int? CoberturaAno { get; init; }
        public string? PastagemReferencia { get; init; }
        public int? PastagemAno { get; init; }
        public string? RelevoReferencia { get; init; }
        public decimal? AltitudeMinimaM { get; init; }
        public decimal? AltitudeMaximaM { get; init; }
        public decimal? AltitudeMediaM { get; init; }
        public decimal? DeclividadeMediaPct { get; init; }
        public decimal AreaMineracaoHa { get; init; }
        public decimal AreaDepoisDoMarcoHa { get; init; }
        public string GeoJson { get; init; } = "";

        public ConsultaCar Converter() => new()
        {
            Id = Id, UsuarioId = UsuarioId, UsuarioNome = UsuarioNome, ConsultadoEm = ConsultadoEm, Codigo = Codigo, Uf = Uf,
            StatusImovel = StatusImovel, Condicao = Condicao, AreaDeclaradaHa = AreaDeclaradaHa, Municipio = Municipio,
            CodMunicipioIbge = CodMunicipioIbge, ModulosFiscais = ModulosFiscais, TipoImovel = TipoImovel, CriadoNoCar = CriadoNoCar,
            AtualizadoNoCar = AtualizadoNoCar, AreaHa = AreaHa,
            Bioma = Bioma is null ? null : ValoresBanco.DoBanco<Bioma>(Bioma),
            SituacaoProdes = ValoresBanco.DoBanco<SituacaoFonte>(SituacaoProdes),
            SituacaoAreasProtegidas = ValoresBanco.DoBanco<SituacaoFonte>(SituacaoAreasProtegidas),
            SituacaoEmbargos = Situacao(SituacaoEmbargos), SituacaoAutos = Situacao(SituacaoAutos), SituacaoQueimadas = Situacao(SituacaoQueimadas),
            QueimadasDesde = QueimadasDesde,
            SituacaoAlertas = Situacao(SituacaoAlertas), SituacaoMineracao = Situacao(SituacaoMineracao), SituacaoCarTemas = Situacao(SituacaoCarTemas),
            SituacaoCertificacao = Situacao(SituacaoCertificacao), CertificacaoSnci = CertificacaoSnci, SituacaoCobertura = Situacao(SituacaoCobertura),
            SituacaoPastagem = Situacao(SituacaoPastagem), SituacaoRelevo = Situacao(SituacaoRelevo),
            MineracaoBaseEm = MineracaoBaseEm, CarRetificacoes = CarRetificacoes, CarUltimaRetificacao = CarUltimaRetificacao,
            CoberturaReferencia = CoberturaReferencia, CoberturaAno = CoberturaAno, PastagemReferencia = PastagemReferencia,
            PastagemAno = PastagemAno, RelevoReferencia = RelevoReferencia, AltitudeMinimaM = AltitudeMinimaM, AltitudeMaximaM = AltitudeMaximaM,
            AltitudeMediaM = AltitudeMediaM, DeclividadeMediaPct = DeclividadeMediaPct, AreaMineracaoHa = AreaMineracaoHa,
            AreaDepoisDoMarcoHa = AreaDepoisDoMarcoHa,
            GeoJson = GeoJson,
        };
    }

    private static SituacaoFonte? Situacao(string? valor) => valor is null ? null : ValoresBanco.DoBanco<SituacaoFonte>(valor);

    private sealed class LinhaPonto
    {
        public Guid ConsultaId { get; init; }
        public string Fonte { get; init; } = "";
        public string IdExterno { get; init; } = "";
        public double Lon { get; init; }
        public double Lat { get; init; }
        public DateOnly? Data { get; init; }
        public string? Numero { get; init; }
        public string? Descricao { get; init; }
        public string? Tipo { get; init; }
        public string? Situacao { get; init; }
        public decimal? Valor { get; init; }
        public string? Satelite { get; init; }
        public decimal DistanciaM { get; init; }

        public PontoCar Converter() => new(ValoresBanco.DoBanco<FontePonto>(Fonte), IdExterno, Lon, Lat, Data, Numero, Descricao, Tipo,
            Situacao, Valor, Satelite, DistanciaM);
    }

    private sealed class LinhaRecente
    {
        public Guid Id { get; init; }
        public DateTimeOffset Quando { get; init; }
    }

    private sealed class LinhaOcorrencia
    {
        public Guid ConsultaId { get; init; }
        public string Fonte { get; init; } = "";
        public string? Bioma { get; init; }
        public string IdExterno { get; init; } = "";
        public string? Nome { get; init; }
        public int? Ano { get; init; }
        public DateOnly? DataImagem { get; init; }
        public string? Satelite { get; init; }
        public string? Sensor { get; init; }
        public decimal AreaPoligonoHa { get; init; }
        public decimal AreaDentroHa { get; init; }
        public string GeoJson { get; init; } = "";
        public string? Numero { get; init; }
        public DateOnly? DataEvento { get; init; }
        public string? Descricao { get; init; }
        public bool LocalAproximado { get; init; }
        public DateOnly? DataPublicacao { get; init; }
        public string? Fase { get; init; }
        public string? Substancia { get; init; }
        public string? Titular { get; init; }
        public string? Uso { get; init; }

        public OcorrenciaCar Converter() => new(ValoresBanco.DoBanco<FonteOcorrencia>(Fonte), Bioma is null ? null : ValoresBanco.DoBanco<Bioma>(Bioma),
            IdExterno, Nome, Ano, DataImagem, Satelite, Sensor, AreaPoligonoHa, AreaDentroHa, GeoJson, Numero, DataEvento, Descricao, LocalAproximado,
            DataPublicacao, Fase, Substancia, Titular, Uso);
    }

    private sealed class LinhaCamada
    {
        public string Camada { get; init; } = "";
        public string Classe { get; init; } = "";
        public decimal AreaHa { get; init; }
        public string GeoJson { get; init; } = "";
    }
}
