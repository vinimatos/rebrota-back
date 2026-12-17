using System.Text.Json;
using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>Leituras e faixa normal gravadas pelo job Python. A aplicação web só lê.</summary>
public sealed class RepositorioLeituras(FabricaConexao fabrica)
{
    /// <summary>
    /// Leituras válidas das áreas desde uma data, uma por dia: o Sentinel-2 antes do Landsat (pixel menor) e,
    /// entre as do mesmo satélite, a de mais área limpa (reprocessamentos e tiles sobrepostos do mesmo dia).
    /// É a mesma escolha do script (<c>consolidar</c>) e da conferência do mensal (<see cref="Servicos.ResultadoDoScript.Conferir"/>).
    /// </summary>
    public async Task<Dictionary<Guid, List<LeituraPonto>>> ValidasAsync(IReadOnlyCollection<Guid> areas, DateOnly desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaLeitura>("""
            SELECT DISTINCT ON (l.area_id, i.data) l.area_id, i.data, l.ndvi, l.ndti
            FROM leitura l JOIN imagem i ON i.id = l.imagem_id
            WHERE l.area_id = ANY(@areas) AND l.valida AND i.data >= @desde
            ORDER BY l.area_id, i.data, i.satelite LIKE 'landsat%', l.pct_limpa DESC, i.cena_id
            """, new { areas = areas.ToArray(), desde });
        var resultado = areas.ToDictionary(a => a, _ => new List<LeituraPonto>());
        foreach (var linha in linhas)
            resultado[linha.AreaId].Add(new LeituraPonto(linha.Data, linha.Ndvi, linha.Ndti));
        return resultado;
    }

    /// <summary>
    /// Os dias em que o satélite passou sobre a fazenda depois de <paramref name="depoisDe"/> e até <paramref name="ate"/>,
    /// com nuvem ou sem (o job grava em passagem_satelite). Dois tiles no mesmo dia contam um dia só.
    /// </summary>
    public async Task<IReadOnlyList<DateOnly>> PassagensAsync(Guid fazendaId, DateOnly depoisDe, DateOnly ate, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DateOnly>("""
            SELECT DISTINCT data FROM passagem_satelite
            WHERE fazenda_id = @fazendaId AND data > @depoisDe AND data <= @ate
            ORDER BY data
            """, new { fazendaId, depoisDe, ate })];
    }

    /// <summary>
    /// Os dias em que o Sentinel-2 passou sobre a fazenda depois de <paramref name="depoisDe"/> e até <paramref name="ate"/>
    /// (com nuvem ou sem): é deles que sai a próxima passagem.
    /// </summary>
    public async Task<IReadOnlyList<DateOnly>> PassagensDoSentinel2Async(Guid fazendaId, DateOnly depoisDe, DateOnly ate, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<DateOnly>("""
            SELECT DISTINCT data FROM passagem_satelite
            WHERE fazenda_id = @fazendaId AND satelite LIKE 'sentinel-2%' AND data > @depoisDe AND data <= @ate
            ORDER BY data
            """, new { fazendaId, depoisDe, ate })];
    }

    /// <summary>A fazenda já tem foto boa do Landsat numa área ativa (o aviso "Mais fotos do seu pasto").</summary>
    public async Task<bool> TemFotoDoLandsatAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<bool>("""
            SELECT EXISTS (
              SELECT 1 FROM leitura l
              JOIN imagem i ON i.id = l.imagem_id
              JOIN area a ON a.id = l.area_id
              WHERE a.fazenda_id = @fazendaId AND a.ativa AND l.valida AND i.satelite LIKE 'landsat%')
            """, new { fazendaId });
    }

    public async Task<Dictionary<Guid, List<FaixaMes>>> FaixasAsync(IReadOnlyCollection<Guid> areas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<LinhaFaixa>("""
            SELECT area_id, indice, mes, p25, mediana, p75, menor, maior, valores_anuais::text AS valores_anuais, anos_usados, ultimo_ano
            FROM faixa_normal WHERE area_id = ANY(@areas)
            """, new { areas = areas.ToArray() });
        var resultado = areas.ToDictionary(a => a, _ => new List<FaixaMes>());
        foreach (var l in linhas)
            resultado[l.AreaId].Add(l.ParaFaixa());
        return resultado;
    }

    /// <summary>Faixa normal de uma área com o que a área técnica mostra (anos usados e último ano).</summary>
    public async Task<IReadOnlyList<LinhaFaixa>> FaixasTecnicasAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LinhaFaixa>("""
            SELECT area_id, indice, mes, p25, mediana, p75, menor, maior, valores_anuais::text AS valores_anuais, anos_usados, ultimo_ano
            FROM faixa_normal WHERE area_id = @areaId ORDER BY indice, mes
            """, new { areaId })];
    }

    /// <summary>Todas as leituras de uma área, válidas ou não, da mais recente para a mais antiga.</summary>
    public async Task<Pagina<Leitura>> ListarDaAreaAsync(Guid areaId, int pagina, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var total = await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM leitura WHERE area_id = @areaId", new { areaId });
        var itens = await conexao.QueryAsync<Leitura>("""
            SELECT l.id, l.area_id, i.data, i.satelite, i.cena_id, l.ndvi, l.ndti, l.pct_limpa, l.valida
            FROM leitura l JOIN imagem i ON i.id = l.imagem_id
            WHERE l.area_id = @areaId
            ORDER BY i.data DESC, l.pct_limpa DESC
            LIMIT @tamanho OFFSET @deslocamento
            """, new { areaId, tamanho = Paginas.Tamanho, deslocamento = Paginas.Deslocamento(pagina) });
        return new Pagina<Leitura>([.. itens], total, Paginas.Normalizar(pagina), Paginas.Tamanho);
    }

    /// <summary>Pontos do gráfico técnico: cada leitura (válida ou não) com data e índices.</summary>
    public async Task<IReadOnlyList<Leitura>> PontosTecnicosAsync(Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<Leitura>("""
            SELECT l.id, l.area_id, i.data, i.satelite, i.cena_id, l.ndvi, l.ndti, l.pct_limpa, l.valida
            FROM leitura l JOIN imagem i ON i.id = l.imagem_id
            WHERE l.area_id = @areaId ORDER BY i.data
            """, new { areaId })];
    }

    private sealed class LinhaLeitura
    {
        public Guid AreaId { get; init; }
        public DateOnly Data { get; init; }
        public double Ndvi { get; init; }
        public double Ndti { get; init; }
    }
}

/// <summary>Uma linha de faixa_normal como está no banco.</summary>
public sealed class LinhaFaixa
{
    public Guid AreaId { get; init; }
    public Indice Indice { get; init; }
    public int Mes { get; init; }
    public double P25 { get; init; }
    public double Mediana { get; init; }
    public double P75 { get; init; }
    public double Menor { get; init; }
    public double Maior { get; init; }
    public string ValoresAnuais { get; init; } = "{}";
    public int AnosUsados { get; init; }
    public int? UltimoAno { get; init; }

    public Dictionary<int, double> Anos() =>
        JsonSerializer.Deserialize<Dictionary<string, double>>(ValoresAnuais)!
            .ToDictionary(par => int.Parse(par.Key, System.Globalization.CultureInfo.InvariantCulture), par => par.Value);

    public FaixaMes ParaFaixa() => new(Indice, Mes, P25, Mediana, P75, Menor, Maior, Anos());
}

public sealed class RepositorioProcessamentos(FabricaConexao fabrica)
{
    public async Task<Pagina<Processamento>> ListarAsync(int pagina, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var total = await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM processamento");
        var itens = await conexao.QueryAsync<Processamento>("""
            SELECT p.id, p.origem, p.status, u.nome AS pedido_por_nome, p.arquivo, f.nome AS fazenda_nome,
                   p.pedido_em, p.inicio, p.fim, p.imagens_novas, p.erros, p.mensagem
            FROM processamento p
            LEFT JOIN usuario u ON u.id = p.pedido_por
            LEFT JOIN fazenda f ON f.id = p.fazenda_id
            ORDER BY p.pedido_em DESC
            LIMIT @tamanho OFFSET @deslocamento
            """, new { tamanho = Paginas.Tamanho, deslocamento = Paginas.Deslocamento(pagina) });
        return new Pagina<Processamento>([.. itens], total, Paginas.Normalizar(pagina), Paginas.Tamanho);
    }

    /// <summary>
    /// "Processar agora": só grava o pedido; o job verifica a fila a cada poucos minutos. Devolve falso se
    /// já há um pedido na fila (o banco aceita um só).
    /// </summary>
    public async Task<bool> PedirAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            INSERT INTO processamento (origem, status, pedido_por) VALUES ('manual', 'pendente', @usuarioId)
            ON CONFLICT DO NOTHING
            """, new { usuarioId }) == 1;
    }
}

/// <summary>Foto de um retorno de campo, guardada no banco.</summary>
public sealed record FotoRetorno(string Tipo, byte[] Conteudo);

/// <summary>
/// "Não bate com o que vejo" no cartão do pasto: um toque grava a resposta; comentário e foto vêm depois,
/// se o produtor quiser. Um retorno por pessoa, área e dia: mudar a resposta no mesmo dia altera o do dia.
/// </summary>
public sealed class RepositorioRetornos(FabricaConexao fabrica)
{
    public static readonly IReadOnlySet<string> TiposDeFoto = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "image/jpeg", "image/png", "image/webp", "image/heic", "image/heif" };

    public const int TamanhoMaximoFoto = 8 * 1024 * 1024;

    private const string Consulta = """
        SELECT r.id, r.area_id, a.nome AS area_nome, f.nome AS fazenda_nome, u.nome AS usuario_nome, r.data,
               replace(r.resposta, '_', '') AS resposta, r.comentario, r.foto,
               EXISTS (SELECT 1 FROM retorno_foto rf WHERE rf.retorno_id = r.id) AS tem_foto
        FROM retorno_campo r
        JOIN area a ON a.id = r.area_id
        JOIN fazenda f ON f.id = a.fazenda_id
        JOIN usuario u ON u.id = r.usuario_id
        """;

    public async Task<IReadOnlyList<RetornoCampo>> ListarDaAreaAsync(Guid areaId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<RetornoCampo>(
            $"{Consulta} WHERE r.area_id = @areaId ORDER BY r.data DESC, r.id DESC LIMIT @limite", new { areaId, limite })];
    }

    /// <summary>O último retorno da pessoa em cada área (para o cartão dizer "Obrigado! Você respondeu em...").</summary>
    public async Task<Dictionary<Guid, RetornoCampo>> UltimosDoUsuarioAsync(Guid usuarioId, IEnumerable<Guid> areas, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var lista = await conexao.QueryAsync<RetornoCampo>($"""
            SELECT DISTINCT ON (r.area_id) * FROM ({Consulta} WHERE r.usuario_id = @usuarioId AND r.area_id = ANY(@areas)) r
            ORDER BY r.area_id, r.data DESC, r.id DESC
            """, new { usuarioId, areas = areas.ToArray() });
        return lista.ToDictionary(r => r.AreaId);
    }

    /// <summary>Grava a resposta (um toque). No mesmo dia, troca a resposta já dada. Devolve o id do retorno.</summary>
    public async Task<long> ResponderAsync(Guid areaId, Guid usuarioId, DateOnly data, RespostaRetorno resposta, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var id = await conexao.ExecuteScalarAsync<long?>("""
            UPDATE retorno_campo SET resposta = @resposta
            WHERE id = (SELECT id FROM retorno_campo WHERE area_id = @areaId AND usuario_id = @usuarioId AND data = @data
                        ORDER BY id DESC LIMIT 1)
            RETURNING id
            """, new { areaId, usuarioId, data, resposta = resposta.Banco() }, transacao)
            ?? await conexao.ExecuteScalarAsync<long>("""
            INSERT INTO retorno_campo (area_id, usuario_id, data, resposta) VALUES (@areaId, @usuarioId, @data, @resposta) RETURNING id
            """, new { areaId, usuarioId, data, resposta = resposta.Banco() }, transacao);
        await transacao.CommitAsync(cancelamento);
        return id;
    }

    /// <summary>
    /// Comentário e foto, ambos opcionais, no retorno da própria pessoa naquela área. Comentário vazio
    /// não apaga o que já foi escrito. Devolve falso se o retorno não é dela.
    /// </summary>
    public async Task<bool> ComplementarAsync(long id, Guid areaId, Guid usuarioId, string? comentario, FotoRetorno? foto, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        var alterou = await conexao.ExecuteAsync("""
            UPDATE retorno_campo SET comentario = coalesce(@comentario, comentario)
            WHERE id = @id AND area_id = @areaId AND usuario_id = @usuarioId
            """, new { id, areaId, usuarioId, comentario = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim() }, transacao) == 1;
        if (alterou && foto is not null)
        {
            await conexao.ExecuteAsync("""
                INSERT INTO retorno_foto (retorno_id, tipo, conteudo) VALUES (@id, @tipo, @conteudo)
                ON CONFLICT (retorno_id) DO UPDATE SET tipo = excluded.tipo, conteudo = excluded.conteudo, criado_em = now()
                """, new { id, tipo = foto.Tipo.ToLowerInvariant(), conteudo = foto.Conteudo }, transacao);
        }
        await transacao.CommitAsync(cancelamento);
        return alterou;
    }

    public async Task<FotoRetorno?> FotoAsync(long id, Guid areaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleOrDefaultAsync<FotoRetorno>("""
            SELECT rf.tipo, rf.conteudo FROM retorno_foto rf JOIN retorno_campo r ON r.id = rf.retorno_id
            WHERE rf.retorno_id = @id AND r.area_id = @areaId
            """, new { id, areaId });
    }
}
