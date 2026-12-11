using Dapper;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Dados;

/// <summary>Represas: o desenho achado pelo script, as medições do espelho d'água e a profundidade informada.</summary>
public sealed class RepositorioAgua(FabricaConexao fabrica)
{
    /// <summary>
    /// Raio da marca da represa informada no mapa: no ponto que o produtor marcou ou, sem ele, no meio do pasto dela (o
    /// tamanho de verdade é o informado).
    /// </summary>
    public const double RaioDaMarcaM = 15;

    /// <summary>
    /// Cadastra a represa que o satélite não vê (coberta de plantas, pequena): nome, pasto, tamanho de cheia e profundidade
    /// (os dois opcionais) e, se veio, como está a água hoje. Não vai para o satélite. O <paramref name="id"/> é o código do
    /// formulário: o reenvio sem sinal não cadastra duas vezes (falso: já estava cadastrada, ou o ponto não cai no pasto).
    /// Com o <paramref name="ponto"/>, a marca fica nele; sem, no meio do pasto.
    /// </summary>
    public async Task<bool> CadastrarAsync(Guid fazendaId, Guid id, string nome, Guid pastoId, decimal? cheiaM2, decimal? profundidadeM,
        int? nivelPct, DateOnly data, Guid usuarioId, PontoNoMapa? ponto = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var nova = await conexao.ExecuteAsync("""
            INSERT INTO area (id, fazenda_id, nome, nome_original, tipo, geom, ativa, leitura_liberada, informada, pasto_id,
                              cheia_informada_m2, profundidade_m, profundidade_informada_em)
            SELECT @id, @fazendaId, @nome, 'informada_' || replace(@id::text, '-', ''), 'represa',
                   ST_Multi(ST_SetSRID(ST_Buffer(coalesce(m.ponto, ST_PointOnSurface(p.geom))::geography, @raio, 8)::geometry, 4674)),
                   true, false, true, p.id, @cheiaM2, @profundidadeM, CASE WHEN @profundidadeM IS NULL THEN NULL ELSE now() END
            FROM area p,
                 LATERAL (SELECT CASE WHEN @lon::float8 IS NULL THEN NULL ELSE ST_SetSRID(ST_MakePoint(@lon, @lat), 4674) END AS ponto) m
            WHERE p.id = @pastoId AND p.fazenda_id = @fazendaId AND p.ativa AND p.tipo <> 'represa'
              AND (m.ponto IS NULL OR ST_Intersects(p.geom, m.ponto))
            ON CONFLICT (id) DO NOTHING
            """, new
        {
            fazendaId, id, nome = nome.Trim(), pastoId, cheiaM2, profundidadeM, raio = RaioDaMarcaM,
            lat = ponto?.Latitude, lon = ponto?.Longitude,
        }, transacao) == 1;
        if (nova && nivelPct is { } pct)
            await conexao.ExecuteAsync("""
                INSERT INTO nivel_represa (fazenda_id, area_id, nivel_pct, data, usuario_id, envio)
                VALUES (@fazendaId, @id, @pct, @data, @usuarioId, @id)
                """, new { fazendaId, id, pct, data, usuarioId }, transacao);
        await transacao.CommitAsync(cancelamento);
        return nova;
    }

    /// <summary>"Como está a água hoje?" da represa. Falso quando o mesmo envio já tinha sido gravado (reenvio sem sinal).</summary>
    public async Task<bool> InformarNivelAsync(Guid fazendaId, Guid areaId, int nivelPct, DateOnly data, Guid usuarioId, Guid? envio,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO nivel_represa (fazenda_id, area_id, nivel_pct, data, usuario_id, envio)
            VALUES (@fazendaId, @areaId, @nivelPct, @data, @usuarioId, @envio)
            ON CONFLICT DO NOTHING
            """, new { fazendaId, areaId, nivelPct, data, usuarioId, envio }) == 1;
    }

    /// <summary>Represa coberta de plantas (ou não mais): com ela marcada, a conta usa o nível informado, e não a foto.</summary>
    public async Task<bool> MarcarCobertaAsync(Guid areaId, bool coberta, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "UPDATE area SET coberta_plantas = @coberta WHERE id = @areaId AND tipo = 'represa' AND NOT informada",
            new { areaId, coberta }) == 1;
    }

    /// <summary>Tamanho da água quando cheia, da represa informada (nulo apaga).</summary>
    public async Task<bool> DefinirTamanhoAsync(Guid areaId, decimal? cheiaM2, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync(
            "UPDATE area SET cheia_informada_m2 = @cheiaM2 WHERE id = @areaId AND informada", new { areaId, cheiaM2 }) == 1;
    }

    /// <summary>
    /// Em que pasto fica cada represa ativa: o escolhido no cadastro (se ainda está ativo) ou o que tem a maior parte dela
    /// (a represa achada pelo satélite, ou a informada depois que o pasto dela foi dividido). Sem pasto, fica de fora.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, string>> PastosDasRepresasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid Id, string? Pasto)>("""
            SELECT r.id, coalesce(
                     (SELECT p.nome FROM area p WHERE p.id = r.pasto_id AND p.ativa),
                     (SELECT p.nome FROM area p
                      WHERE p.fazenda_id = r.fazenda_id AND p.ativa AND p.tipo <> 'represa' AND ST_Intersects(p.geom, r.geom)
                      ORDER BY ST_Area(ST_Intersection(p.geom, r.geom)) DESC LIMIT 1))
            FROM area r
            WHERE r.fazenda_id = @fazendaId AND r.ativa AND r.tipo = 'represa'
            """, new { fazendaId });
        return linhas.Where(l => l.Pasto is not null).ToDictionary(l => l.Id, l => l.Pasto!);
    }

    /// <summary>
    /// As represas cadastradas pelo produtor que ainda estão no ponto automático, no meio do pasto delas (cadastradas sem
    /// marcar o lugar): a marca fica, a menos de 2 m, no ponto que o cadastro usa quando não vem ponto
    /// (<c>ST_PointOnSurface</c> do pasto). Sem coluna própria: depois de "Marcar no mapa", a marca sai dali.
    /// </summary>
    public async Task<IReadOnlySet<Guid>> RepresasNoMeioDoPastoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return (await conexao.QueryAsync<Guid>("""
            SELECT r.id FROM area r JOIN area p ON p.id = r.pasto_id
            WHERE r.fazenda_id = @fazendaId AND r.ativa AND r.tipo = 'represa' AND r.informada
              AND ST_DWithin(ST_Centroid(r.geom)::geography, ST_PointOnSurface(p.geom)::geography, 2)
            """, new { fazendaId })).ToHashSet();
    }

    /// <summary>
    /// Cria ou atualiza as represas do <c>represas.csv</c> como áreas do tipo represa, pelo nome original
    /// ("represa_1"). Desenho igual não mexe em nada; desenho novo apaga as medições antigas (gatilho).
    /// </summary>
    /// <summary>
    /// Represas do <c>represas.csv</c>, pelo nome original. A nova que fica toda fora do desenho da fazenda (achada
    /// com <c>--margem</c>) entra desativada: o administrador ativa só se o gado bebe lá. As já cadastradas mantêm
    /// o ativo/desativado. <c>Fora</c>: os nomes das novas que ficaram fora.
    /// </summary>
    public async Task<(int Novas, int Atualizadas, IReadOnlyList<string> Fora)> ImportarRepresasAsync(Guid fazendaId,
        IReadOnlyList<RepresaDoScript> represas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var (novas, atualizadas) = (0, 0);
        var fora = new List<string>();
        foreach (var r in represas)
        {
            var (nova, ativa) = await conexao.QuerySingleAsync<(bool, bool)>("""
                WITH g AS (SELECT ST_Multi(ST_CollectionExtract(ST_MakeValid(ST_GeomFromText(@wkt, 4674)), 3)) AS geom)
                INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom, ativa)
                SELECT @fazendaId, @nome, @original, 'represa', g.geom,
                       coalesce((SELECT ST_Intersects(f.geom, g.geom) FROM fazenda f WHERE f.id = @fazendaId), true)
                FROM g
                ON CONFLICT (fazenda_id, (lower(nome_original))) DO UPDATE SET geom = excluded.geom
                RETURNING (xmax = 0), ativa
                """, new { fazendaId, nome = ArquivosDeAgua.NomeNaTela(r.Nome), original = r.Nome, wkt = r.Wkt }, transacao);
            if (nova) novas++; else atualizadas++;
            if (nova && !ativa) fora.Add(ArquivosDeAgua.NomeNaTela(r.Nome));
        }
        await transacao.CommitAsync(cancelamento);
        return (novas, atualizadas, fora);
    }

    /// <summary>Grava imagens e medições (sem duplicar) e registra o envio em processamento.</summary>
    public async Task<(int Novas, int Atualizadas)> GravarAsync(Guid fazendaId, string arquivo, PlanoAgua plano, Guid autorId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO imagem (data, satelite, cena_id, nuvem_cena)
            SELECT * FROM unnest(@datas::date[], @satelites::text[], @cenas::text[], @nuvens::float8[])
            ON CONFLICT (cena_id) DO UPDATE SET nuvem_cena = coalesce(excluded.nuvem_cena, imagem.nuvem_cena)
            """, new
        {
            datas = plano.Imagens.Select(i => i.Data).ToArray(),
            satelites = plano.Imagens.Select(i => i.Satelite).ToArray(),
            cenas = plano.Imagens.Select(i => i.Cena).ToArray(),
            nuvens = plano.Imagens.Select(i => i.NuvemCena).ToArray(),
        }, transacao);
        var gravadas = (await conexao.QueryAsync<bool>("""
            INSERT INTO leitura_agua (area_id, imagem_id, pixels_represa, pixels_agua, area_agua_m2, pct_limpa, valida)
            SELECT l.area_id, i.id, l.px, l.agua, l.m2, l.pct, l.valida
            FROM unnest(@areas::uuid[], @cenas::text[], @pixels::int[], @aguas::int[], @m2s::numeric[], @pcts::float8[], @validas::boolean[])
                 AS l(area_id, cena, px, agua, m2, pct, valida)
            JOIN imagem i ON i.cena_id = l.cena
            ON CONFLICT (area_id, imagem_id) DO UPDATE SET pixels_represa = excluded.pixels_represa, pixels_agua = excluded.pixels_agua,
              area_agua_m2 = excluded.area_agua_m2, pct_limpa = excluded.pct_limpa, valida = excluded.valida
            RETURNING (xmax = 0)
            """, new
        {
            areas = plano.Leituras.Select(l => l.AreaId).ToArray(),
            cenas = plano.Leituras.Select(l => l.Cena).ToArray(),
            pixels = plano.Leituras.Select(l => l.PixelsRepresa).ToArray(),
            aguas = plano.Leituras.Select(l => l.PixelsAgua).ToArray(),
            m2s = plano.Leituras.Select(l => (decimal)Math.Round(l.AreaAguaM2)).ToArray(),
            pcts = plano.Leituras.Select(l => l.PctLimpa).ToArray(),
            validas = plano.Leituras.Select(l => l.Valida).ToArray(),
        }, transacao)).ToList();
        var (novas, atualizadas) = (gravadas.Count(n => n), gravadas.Count(n => !n));
        await conexao.ExecuteAsync("""
            INSERT INTO processamento (origem, status, pedido_por, inicio, fim, arquivo, fazenda_id, imagens_novas, erros, mensagem)
            VALUES ('importacao', 'concluido', @autorId, now(), now(), @arquivo, @fazendaId, 0, 0, @mensagem)
            """, new { autorId, arquivo, fazendaId, mensagem = $"Água das represas: {novas} medições novas e {atualizadas} atualizadas." }, transacao);
        await transacao.CommitAsync(cancelamento);
        return (novas, atualizadas);
    }

    /// <summary>Medições do espelho d'água de cada represa (todas, com o % sem nuvem; a regra escolhe as válidas).</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<LeituraAgua>>> LeiturasAsync(IReadOnlyCollection<Guid> represas,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid AreaId, DateOnly Data, decimal Area, double Pct)>("""
            SELECT l.area_id, i.data, l.area_agua_m2, l.pct_limpa
            FROM leitura_agua l JOIN imagem i ON i.id = l.imagem_id
            WHERE l.area_id = ANY(@ids)
            ORDER BY i.data
            """, new { ids = represas.ToArray() });
        var porArea = linhas.ToLookup(l => l.AreaId);
        return represas.ToDictionary(id => id, id => (IReadOnlyList<LeituraAgua>)[.. porArea[id].Select(l => new LeituraAgua(l.Data, (double)l.Area, l.Pct))]);
    }

    /// <summary>"Quando ela enche, quantos metros tem no meio?" (só represa).</summary>
    public async Task<bool> DefinirProfundidadeAsync(Guid areaId, decimal profundidadeM, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE area SET profundidade_m = @profundidadeM, profundidade_informada_em = now() WHERE id = @areaId AND tipo = 'represa'
            """, new { areaId, profundidadeM }) == 1;
    }

    /// <summary>Lotes ativos da fazenda com onde bebem e o peso mais recente (para a conta do consumo).</summary>
    public async Task<IReadOnlyList<(LoteBebendo Lote, Guid? RepresaId)>> LotesAsync(Guid fazendaId, CancellationToken cancelamento = default) =>
        [.. (await LotesComFonteAsync(fazendaId, cancelamento)).Select(l => (l.Lote, l.RepresaId))];

    /// <summary>Lotes ativos com onde bebem: a represa ou a estrutura (cisterna, caixa d'água, poço, água encanada).</summary>
    public async Task<IReadOnlyList<(LoteBebendo Lote, Guid? RepresaId, long? EstruturaId)>> LotesComFonteAsync(Guid fazendaId,
        CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // O lote de leite bebe a mais pelo leite: a média dos últimos 7 dias com leite lançado
        var linhas = await conexao.QueryAsync<(Guid Id, string Nome, int Quantidade, decimal? PesoKg, DateOnly? DataPeso, Guid? RepresaId, long? EstruturaId,
            decimal? Leite)>($"""
            SELECT l.id, l.nome, l.quantidade,
                   CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.peso_medio_kg ELSE l.peso_medio_kg END,
                   CASE WHEN p.data IS NOT NULL AND (l.data_peso IS NULL OR p.data >= l.data_peso) THEN p.data ELSE l.data_peso END,
                   {RepresaDoProdutor.SoSeConta("l.represa_id")},
                   (SELECT ea.id FROM estrutura ea WHERE ea.id = l.estrutura_agua_id AND ea.cancelado_em IS NULL),
                   CASE WHEN l.finalidade = 'leite' THEN (
                     SELECT avg(x.litros) FROM (
                       SELECT litros FROM leite_producao lp WHERE lp.lote_id = l.id AND lp.cancelado_em IS NULL ORDER BY lp.data DESC LIMIT 7) x)
                   END
            FROM lote l
            LEFT JOIN LATERAL (
              SELECT data, peso_medio_kg FROM pesagem pp
              WHERE pp.lote_id = l.id AND NOT pp.anula AND NOT EXISTS (SELECT 1 FROM pesagem c WHERE c.corrige_id = pp.id)
              ORDER BY data DESC, id DESC LIMIT 1
            ) p ON true
            WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY lower(l.nome)
            """, new { fazendaId });
        return [.. linhas.Select(l => (new LoteBebendo(l.Id, l.Nome, l.Quantidade, l.PesoKg, l.DataPeso, LeiteLitrosDia: l.Leite ?? 0), l.RepresaId, l.EstruturaId))];
    }

    /// <summary>A fonte reserva de cada lote ativo que tem uma (para onde ele vai quando a principal acaba).</summary>
    public async Task<IReadOnlyDictionary<Guid, (Guid? Represa, long? Estrutura)>> ReservasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid Id, Guid? Represa, long? Estrutura)>($"""
            SELECT id, represa, reserva_estrutura_id FROM (
              SELECT l.id, {RepresaDoProdutor.SoSeConta("l.reserva_represa_id")} AS represa, l.reserva_estrutura_id
              FROM lote l WHERE l.fazenda_id = @fazendaId AND l.ativo) x
            WHERE represa IS NOT NULL OR reserva_estrutura_id IS NOT NULL
            """, new { fazendaId });
        return linhas.ToDictionary(l => l.Id, l => (l.Represa, l.Estrutura));
    }

    private sealed record LinhaOutraAgua(Guid LoteId, Guid? Represa, long? Estrutura, string Nome);

    /// <summary>
    /// As outras águas onde os lotes ativos também bebem hoje (além da principal), na ordem em que entraram. A represa que
    /// deixou de contar para o produtor e a fonte cancelada ficam de fora.
    /// </summary>
    private async Task<IReadOnlyList<LinhaOutraAgua>> OutrasAsync(Guid fazendaId, Guid? loteId, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LinhaOutraAgua>($"""
            SELECT o.lote_id AS LoteId, a.id AS Represa, e.id AS Estrutura, coalesce(a.nome, e.nome) AS Nome
            FROM lote_agua_outra o
            JOIN lote l ON l.id = o.lote_id
            LEFT JOIN area a ON a.id = {RepresaDoProdutor.SoSeConta("o.represa_id")}
            LEFT JOIN estrutura e ON e.id = o.estrutura_id AND e.cancelado_em IS NULL
            WHERE l.fazenda_id = @fazendaId AND l.ativo AND (@loteId::uuid IS NULL OR l.id = @loteId) AND (a.id IS NOT NULL OR e.id IS NOT NULL)
            ORDER BY o.id
            """, new { fazendaId, loteId })];
    }

    /// <summary>As outras águas onde cada lote ativo também bebe hoje (lote sem nenhuma: fora do dicionário).</summary>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<FonteDoLote>>> OutrasAguasAsync(Guid fazendaId, CancellationToken cancelamento = default) =>
        (await OutrasAsync(fazendaId, null, cancelamento)).GroupBy(o => o.LoteId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<FonteDoLote>)[.. g.Select(o => new FonteDoLote(o.Represa, o.Estrutura))]);

    /// <summary>O pasto (ou caatinga, piquete) ativo onde o ponto cai; nulo fora deles.</summary>
    public async Task<(Guid Id, string Nome)?> PastoDoPontoAsync(Guid fazendaId, PontoNoMapa ponto, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid Id, string Nome)>("""
            SELECT id, nome FROM area
            WHERE fazenda_id = @fazendaId AND ativa AND tipo <> 'represa' AND ST_Intersects(geom, ST_SetSRID(ST_MakePoint(@lon, @lat), 4674))
            ORDER BY ST_Area(geom), id LIMIT 1
            """, new { fazendaId, lat = ponto.Latitude, lon = ponto.Longitude });
        return linhas.Select(l => ((Guid, string)?)l).FirstOrDefault();
    }

    /// <summary>A represa cadastrada pelo produtor, com o nome e o ponto onde está a marca dela; nula para as outras.</summary>
    public async Task<(string Nome, PontoNoMapa Ponto)?> RepresaInformadaAsync(Guid fazendaId, Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(string Nome, double Lat, double Lon)>("""
            SELECT nome, ST_Y(ST_Centroid(geom)), ST_X(ST_Centroid(geom)) FROM area
            WHERE id = @areaId AND fazenda_id = @fazendaId AND ativa AND tipo = 'represa' AND informada
            """, new { fazendaId, areaId });
        return linhas.Select(l => ((string, PontoNoMapa)?)(l.Nome, new PontoNoMapa(l.Lat, l.Lon))).FirstOrDefault();
    }

    /// <summary>
    /// "Marcar no mapa" da represa cadastrada pelo produtor: a marca vai para o ponto e o pasto dela passa a ser o pasto
    /// onde o ponto cai. Devolve o nome desse pasto; nulo (nada muda) quando o ponto fica fora dos pastos ou a represa não
    /// é uma cadastrada pelo produtor (a do satélite tem o desenho de verdade).
    /// </summary>
    public async Task<string?> MarcarPontoAsync(Guid fazendaId, Guid areaId, PontoNoMapa ponto, CancellationToken cancelamento = default)
    {
        if (await PastoDoPontoAsync(fazendaId, ponto, cancelamento) is not { } achado) return null;
        var (pastoId, pasto) = achado;
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var mudou = await conexao.ExecuteAsync("""
            UPDATE area SET pasto_id = @pastoId,
                   geom = ST_Multi(ST_SetSRID(ST_Buffer(ST_SetSRID(ST_MakePoint(@lon, @lat), 4674)::geography, @raio, 8)::geometry, 4674))
            WHERE id = @areaId AND fazenda_id = @fazendaId AND ativa AND tipo = 'represa' AND informada
            """, new { fazendaId, areaId, pastoId, lat = ponto.Latitude, lon = ponto.Longitude, raio = RaioDaMarcaM }) == 1;
        return mudou ? pasto : null;
    }

    private sealed record LinhaAguaDoLote(Guid? RepresaId, long? EstruturaId, string? PrincipalNome,
        Guid? ReservaRepresaId, long? ReservaEstruturaId, string? ReservaNome);

    /// <summary>Onde o lote bebe hoje (a principal e as outras) e a reserva, com os nomes. Nulo quando o lote não é desta fazenda.</summary>
    public async Task<AguaDoLote?> AguaDoLoteAsync(Guid fazendaId, Guid loteId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        // A represa que deixou de contar (de fora, tirada da lista) lê como nenhuma: o lote pede para dizer onde bebe
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaAguaDoLote>($"""
            SELECT l.represa AS RepresaId, l.estrutura_agua_id AS EstruturaId, coalesce(pa.nome, pe.nome) AS PrincipalNome,
                   l.reserva AS ReservaRepresaId, l.reserva_estrutura_id AS ReservaEstruturaId, coalesce(ra.nome, re.nome) AS ReservaNome
            FROM (SELECT lo.id, lo.fazenda_id, lo.estrutura_agua_id, lo.reserva_estrutura_id,
                         {RepresaDoProdutor.SoSeConta("lo.represa_id")} AS represa, {RepresaDoProdutor.SoSeConta("lo.reserva_represa_id")} AS reserva
                  FROM lote lo) l
            LEFT JOIN area pa ON pa.id = l.represa
            LEFT JOIN estrutura pe ON pe.id = l.estrutura_agua_id
            LEFT JOIN area ra ON ra.id = l.reserva
            LEFT JOIN estrutura re ON re.id = l.reserva_estrutura_id
            WHERE l.id = @loteId AND l.fazenda_id = @fazendaId
            """, new { fazendaId, loteId });
        if (linha is null) return null;
        var principal = new FonteDoLote(linha.RepresaId, linha.EstruturaId);
        var outras = (await OutrasAsync(fazendaId, loteId, cancelamento))
            .Select(o => new FonteComNome(new FonteDoLote(o.Represa, o.Estrutura), o.Nome)).Where(o => o.Fonte != principal).ToList();
        return new AguaDoLote(principal, linha.PrincipalNome, new FonteDoLote(linha.ReservaRepresaId, linha.ReservaEstruturaId), linha.ReservaNome,
            outras.Count > 0 ? outras : null);
    }

    /// <summary>
    /// O produtor tira da lista a represa que não é represa (ou que ele não quer acompanhar): ela só sai da lista
    /// (<c>ativa = false</c>), com quando e quem tirou; desenho, leituras, nível e os lotes ligados a ela ficam no banco
    /// (o lote passa a pedir onde bebe, <see cref="RepresaDoProdutor.SoSeConta"/>). Falso quando não é uma represa do
    /// produtor nesta fazenda que está na lista.
    /// </summary>
    public async Task<bool> TirarDaListaAsync(Guid fazendaId, Guid areaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync($"""
            UPDATE area a SET ativa = false, tirada_em = now(), tirada_por = @usuarioId
            WHERE a.id = @areaId AND a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa AND {RepresaDoProdutor.Condicao("a")}
            """, new { fazendaId, areaId, usuarioId }) == 1;
    }

    /// <summary>
    /// A represa tirada pelo produtor volta para a lista, com tudo o que tinha (o banco limpa o quando e o quem). A que a
    /// área técnica desligou (sem <c>tirada_em</c>) não volta por aqui.
    /// </summary>
    public async Task<bool> VoltarParaListaAsync(Guid fazendaId, Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync($"""
            UPDATE area a SET ativa = true
            WHERE a.id = @areaId AND a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND NOT a.ativa AND a.tirada_em IS NOT NULL
              AND {RepresaDoProdutor.Condicao("a")}
            """, new { fazendaId, areaId }) == 1;
    }

    /// <summary>As represas que o produtor tirou da lista, a mais recente primeiro, com quem tirou.</summary>
    public async Task<IReadOnlyList<RepresaTirada>> TiradasAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<RepresaTirada>($"""
            SELECT a.id AS Id, a.nome AS Nome, a.tirada_em AS TiradaEm, u.nome AS Quem
            FROM area a JOIN usuario u ON u.id = a.tirada_por
            WHERE a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND NOT a.ativa AND a.tirada_em IS NOT NULL
              AND {RepresaDoProdutor.Condicao("a")}
            ORDER BY a.tirada_em DESC
            """, new { fazendaId })];
    }

    /// <summary>
    /// Define onde o lote bebe hoje e a reserva (as duas nulas: nenhuma). O banco confere se a fonte da manutenção é
    /// desta fazenda e limpa a reserva igual à principal; a represa de hoje é conferida aqui. Falso quando o lote não é
    /// desta fazenda, está encerrado ou a represa não é uma represa ativa desta fazenda.
    /// </summary>
    /// <param name="outras">As outras águas onde o lote também bebe hoje (substituem as que havia); nulo: nenhuma.</param>
    public async Task<bool> DefinirAguaDoLoteAsync(Guid fazendaId, Guid loteId, FonteDoLote principal, FonteDoLote reserva,
        IReadOnlyList<FonteDoLote>? outras = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        // Só represa que conta para o produtor (a de fora ou a tirada da lista não vira água do lote)
        var mudou = await conexao.ExecuteAsync($"""
            UPDATE lote SET represa_id = @represa, estrutura_agua_id = @estrutura,
                            reserva_represa_id = @reservaRepresa, reserva_estrutura_id = @reservaEstrutura
            WHERE id = @loteId AND fazenda_id = @fazendaId AND ativo
              AND (@represa::uuid IS NULL OR EXISTS (
                SELECT 1 FROM area a WHERE a.id = @represa AND a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa AND {RepresaDoProdutor.Condicao("a")}))
              AND (@reservaRepresa::uuid IS NULL OR EXISTS (
                SELECT 1 FROM area a WHERE a.id = @reservaRepresa AND a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa AND {RepresaDoProdutor.Condicao("a")}))
            """, new
        {
            fazendaId, loteId,
            represa = principal.Represa, estrutura = principal.Estrutura,
            reservaRepresa = reserva.Represa, reservaEstrutura = reserva.Estrutura,
        }, transacao) == 1;
        if (!mudou) return false;
        await conexao.ExecuteAsync("DELETE FROM lote_agua_outra WHERE lote_id = @loteId", new { loteId }, transacao);
        foreach (var outra in (outras ?? []).Where(o => !o.Vazia && o != principal).Distinct())
        {
            var gravou = await conexao.ExecuteAsync($"""
                INSERT INTO lote_agua_outra (lote_id, represa_id, estrutura_id)
                SELECT @loteId, @represa, @estrutura
                WHERE @represa::uuid IS NULL OR EXISTS (
                  SELECT 1 FROM area a WHERE a.id = @represa AND a.fazenda_id = @fazendaId AND a.tipo = 'represa' AND a.ativa AND {RepresaDoProdutor.Condicao("a")})
                """, new { fazendaId, loteId, represa = outra.Represa, estrutura = outra.Estrutura }, transacao);
            if (gravou == 0 && outra.Represa is not null) return false;
        }
        await transacao.CommitAsync(cancelamento);
        return true;
    }

    /// <summary>
    /// Marca quais lotes bebem na represa: os marcados passam a beber nela também (sem sair da água onde já bebiam; o lote
    /// sem água fica com esta); os que bebiam nela e foram desmarcados saem dela (se ela era a principal, a primeira das
    /// outras águas do lote toma o lugar, no banco).
    /// </summary>
    public async Task DefinirLotesAsync(Guid fazendaId, Guid represaId, IReadOnlyCollection<Guid> lotes, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var parametros = new { fazendaId, represaId, lotes = lotes.ToArray() };
        await conexao.ExecuteAsync("""
            UPDATE lote SET represa_id = NULL WHERE fazenda_id = @fazendaId AND represa_id = @represaId AND NOT (id = ANY(@lotes))
            """, parametros, transacao);
        await conexao.ExecuteAsync("""
            DELETE FROM lote_agua_outra o USING lote l
            WHERE l.id = o.lote_id AND l.fazenda_id = @fazendaId AND o.represa_id = @represaId AND NOT (o.lote_id = ANY(@lotes))
            """, parametros, transacao);
        // O banco faz o resto: a mesma água de hoje não entra de novo; o lote sem água fica com esta como a de hoje
        await conexao.ExecuteAsync("""
            INSERT INTO lote_agua_outra (lote_id, represa_id)
            SELECT id, @represaId FROM lote WHERE fazenda_id = @fazendaId AND ativo AND id = ANY(@lotes)
            ON CONFLICT DO NOTHING
            """, parametros, transacao);
        await transacao.CommitAsync(cancelamento);
    }
}
