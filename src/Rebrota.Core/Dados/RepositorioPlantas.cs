using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// A planta do projeto guardada com a obra de curral (<c>melhoria_planta</c>): o arquivo, a situação da leitura e o JSON
/// lido. Uma planta valendo por obra; mandar outra troca (a anterior fica, com <c>trocada_em</c>). Não se apaga.
/// </summary>
public sealed class RepositorioPlantas(FabricaConexao fabrica)
{
    /// <summary>Até quanto o arquivo da planta pode ter (o PDF do projetista costuma ser maior que a foto).</summary>
    public const long TamanhoMaximo = 20 * 1024 * 1024;

    /// <summary>Foto (JPG, PNG, WebP) ou PDF.</summary>
    public static readonly IReadOnlySet<string> Tipos =
        new HashSet<string>(["image/jpeg", "image/png", "image/webp", "application/pdf"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Quantas vezes a leitura é tentada quando o serviço não responde.</summary>
    public const int MaximoTentativas = 3;

    private const string Colunas = """
        id, melhoria_id AS MelhoriaId, tipo, nome_arquivo AS NomeArquivo, octet_length(conteudo)::bigint AS Tamanho, situacao, falha,
        leitura::text AS Leitura, criado_em AS CriadaEm, lida_em AS LidaEm, conferida_em AS ConferidaEm
        """;

    /// <summary>
    /// Guarda a planta (troca a que valia) e devolve o número dela, para pôr na fila de leitura; o mesmo envio de novo
    /// devolve a já guardada com <c>Nova</c> falso. Nulo: a obra não é desta fazenda ou está arquivada.
    /// </summary>
    public async Task<(long Id, bool Nova)?> GuardarAsync(Guid fazendaId, long melhoriaId, string tipo, byte[] conteudo, string? nomeArquivo,
        Guid usuarioId, Guid? envio, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await using var transacao = await conexao.BeginTransactionAsync(cancelamento);
        if (envio is not null && await conexao.ExecuteScalarAsync<long?>(
                "SELECT id FROM melhoria_planta WHERE melhoria_id = @melhoriaId AND envio = @envio AND fazenda_id = @fazendaId",
                new { melhoriaId, envio, fazendaId }, transacao) is { } jaGuardada)
            return (jaGuardada, false);
        // A obra é travada para duas plantas ao mesmo tempo não brigarem pela que vale
        if (await conexao.ExecuteScalarAsync<long?>("""
                SELECT id FROM melhoria WHERE id = @melhoriaId AND fazenda_id = @fazendaId AND arquivada_em IS NULL FOR UPDATE
                """, new { melhoriaId, fazendaId }, transacao) is null)
            return null;
        await conexao.ExecuteAsync("UPDATE melhoria_planta SET trocada_em = now() WHERE melhoria_id = @melhoriaId AND trocada_em IS NULL",
            new { melhoriaId }, transacao);
        var id = await conexao.ExecuteScalarAsync<long>("""
            INSERT INTO melhoria_planta (melhoria_id, fazenda_id, tipo, conteudo, nome_arquivo, usuario_id, envio)
            VALUES (@melhoriaId, @fazendaId, @tipo, @conteudo, @nome, @usuarioId, @envio) RETURNING id
            """, new
        {
            melhoriaId, fazendaId, tipo = tipo.ToLowerInvariant(), conteudo, usuarioId, envio,
            nome = NomeLimpo(nomeArquivo),
        }, transacao);
        await transacao.CommitAsync(cancelamento);
        return (id, true);
    }

    /// <summary>A planta que vale na obra (sem o arquivo); nula: a obra não tem planta.</summary>
    public async Task<PlantaDaObra?> ValendoAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaPlanta>($"""
            SELECT {Colunas} FROM melhoria_planta
            WHERE melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND trocada_em IS NULL
            """, new { melhoriaId, fazendaId });
        return linha?.ParaDominio();
    }

    /// <summary>O arquivo da planta que vale (para ver de novo).</summary>
    public async Task<(string Tipo, byte[] Conteudo, string? Nome)?> ArquivoAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linha = await conexao.QuerySingleOrDefaultAsync<(string Tipo, byte[] Conteudo, string? Nome)>("""
            SELECT tipo, conteudo, nome_arquivo FROM melhoria_planta
            WHERE melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND trocada_em IS NULL
            """, new { melhoriaId, fazendaId });
        return linha.Tipo is null ? null : linha;
    }

    /// <summary>As plantas esperando leitura (as que ficaram no meio quando o servidor reiniciou).</summary>
    public async Task<IReadOnlyList<long>> EsperandoAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<long>("SELECT id FROM melhoria_planta WHERE situacao = 'lendo' AND trocada_em IS NULL ORDER BY id")];
    }

    /// <summary>
    /// Pega a planta para ler e conta mais uma tentativa. Nula: já foi lida, trocada ou passou das tentativas (aí fica
    /// como "não respondeu").
    /// </summary>
    public async Task<PlantaParaLer?> PegarParaLerAsync(long id, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            UPDATE melhoria_planta SET situacao = 'falhou', falha = 'indisponivel'
            WHERE id = @id AND situacao = 'lendo' AND trocada_em IS NULL AND tentativas >= @maximo
            """, new { id, maximo = MaximoTentativas });
        var linha = await conexao.QuerySingleOrDefaultAsync<LinhaParaLer>("""
            UPDATE melhoria_planta SET tentativas = tentativas + 1
            WHERE id = @id AND situacao = 'lendo' AND trocada_em IS NULL
            RETURNING id, fazenda_id AS FazendaId, melhoria_id AS MelhoriaId, tipo, conteudo, tentativas
            """, new { id });
        return linha is null ? null : new PlantaParaLer(linha.Id, linha.FazendaId, linha.MelhoriaId, linha.Tipo, linha.Conteudo, linha.Tentativas);
    }

    /// <summary>Guarda a leitura (só se a planta ainda está esperando).</summary>
    public async Task<bool> LidaAsync(long id, string leitura, string? modelo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE melhoria_planta SET situacao = 'lida', leitura = @leitura::jsonb, modelo = @modelo, lida_em = now()
            WHERE id = @id AND situacao = 'lendo'
            """, new { id, leitura, modelo }) == 1;
    }

    /// <summary>A leitura não saiu (só se a planta ainda está esperando).</summary>
    public async Task<bool> FalhouAsync(long id, FalhaPlanta falha, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("UPDATE melhoria_planta SET situacao = 'falhou', falha = @falha WHERE id = @id AND situacao = 'lendo'",
            new { id, falha = falha.Banco() }) == 1;
    }

    /// <summary>O produtor conferiu a leitura ("Está certo"). Falso: a planta não está lida (ou já foi conferida).</summary>
    public async Task<bool> ConferirAsync(Guid fazendaId, long melhoriaId, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteAsync("""
            UPDATE melhoria_planta SET situacao = 'conferida', conferida_em = now(), conferida_por = @usuarioId
            WHERE melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND trocada_em IS NULL AND situacao = 'lida'
            """, new { melhoriaId, fazendaId, usuarioId }) == 1;
    }

    /// <summary>
    /// Volta a planta para a fila (a leitura que falhou, ou a lida que o produtor quer ler de novo). Devolve o número
    /// dela para a fila; nulo: não há planta, ou ela ainda está sendo lida.
    /// </summary>
    public async Task<long?> LerDeNovoAsync(Guid fazendaId, long melhoriaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.ExecuteScalarAsync<long?>("""
            UPDATE melhoria_planta SET situacao = 'lendo', falha = NULL, leitura = NULL, lida_em = NULL, conferida_em = NULL,
                   conferida_por = NULL, tentativas = 0
            WHERE melhoria_id = @melhoriaId AND fazenda_id = @fazendaId AND trocada_em IS NULL AND situacao IN ('lida', 'falhou')
            RETURNING id
            """, new { melhoriaId, fazendaId });
    }

    private static string? NomeLimpo(string? nome)
    {
        var limpo = Path.GetFileName(nome?.Trim() ?? "");
        return limpo.Length == 0 ? null : limpo.Length > 200 ? limpo[..200] : limpo;
    }

    private sealed class LinhaPlanta
    {
        public long Id { get; init; }
        public long MelhoriaId { get; init; }
        public string Tipo { get; init; } = "";
        public string? NomeArquivo { get; init; }
        public long Tamanho { get; init; }
        public string Situacao { get; init; } = "";
        public string? Falha { get; init; }
        public string? Leitura { get; init; }
        public DateTimeOffset CriadaEm { get; init; }
        public DateTimeOffset? LidaEm { get; init; }
        public DateTimeOffset? ConferidaEm { get; init; }

        public PlantaDaObra ParaDominio() => new(Id, MelhoriaId, Tipo, NomeArquivo, Tamanho, ValoresBanco.DoBanco<SituacaoPlanta>(Situacao),
            Falha is null ? null : ValoresBanco.DoBanco<FalhaPlanta>(Falha), Leitura, CriadaEm, LidaEm, ConferidaEm);
    }

    private sealed class LinhaParaLer
    {
        public long Id { get; init; }
        public Guid FazendaId { get; init; }
        public long MelhoriaId { get; init; }
        public string Tipo { get; init; } = "";
        public byte[] Conteudo { get; init; } = [];
        public int Tentativas { get; init; }
    }
}
