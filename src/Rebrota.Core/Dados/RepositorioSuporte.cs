using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

public sealed class LoginDesconhecido
{
    public string Login { get; init; } = "";
    public int Tentativas { get; init; }
    public DateTimeOffset Ultima { get; init; }
}

public sealed class RegistroAcesso
{
    public DateTimeOffset Quando { get; init; }
    public string Login { get; init; } = "";
    public ResultadoAcesso Resultado { get; init; }
    public string? Ip { get; init; }
    public string? Navegador { get; init; }
}

public sealed class EventoSuporte
{
    public long Id { get; init; }
    public DateTimeOffset Quando { get; init; }
    public string Autor { get; init; } = "";
    public string? UsuarioNome { get; init; }
    public Guid? UsuarioId { get; init; }
    public string Descricao { get; init; } = "";
}

/// <summary>Números gerais do sistema, para o suporte ver de relance se está tudo de pé.</summary>
public sealed class Panorama
{
    public int Usuarios { get; init; }
    public int Produtores { get; init; }
    public int Fazendas { get; init; }
    public int AreasAtivas { get; init; }
    public int Imagens { get; init; }
    public int Leituras { get; init; }
    public int LeiturasValidas { get; init; }
    public DateOnly? UltimaImagem { get; init; }
    public DateTimeOffset? UltimoProcessamento { get; init; }
    public string? UltimoStatus { get; init; }
    public string? UltimaMigracao { get; init; }
    public string TamanhoBanco { get; init; } = "";
    public string VersaoPostgis { get; init; } = "";
}

/// <summary>Consultas e trilha do painel de suporte (o responsável pela ferramenta).</summary>
public sealed class RepositorioSuporte(FabricaConexao fabrica)
{
    /// <summary>Senhas erradas por usuário desde um instante.</summary>
    public async Task<Dictionary<Guid, int>> RecusasPorUsuarioAsync(DateTimeOffset desde, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<(Guid, long)>("""
            SELECT usuario_id, count(*) FROM acesso
            WHERE quando >= @desde AND usuario_id IS NOT NULL AND resultado IN ('senha_incorreta', 'bloqueou', 'tentou_bloqueado')
            GROUP BY usuario_id
            """, new { desde });
        return linhas.ToDictionary(l => l.Item1, l => (int)l.Item2);
    }

    /// <summary>Logins digitados que não existem: o produtor errando o número, ou alguém tentando adivinhar.</summary>
    public async Task<IReadOnlyList<LoginDesconhecido>> LoginsDesconhecidosAsync(DateTimeOffset desde, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<LoginDesconhecido>("""
            SELECT login, count(*)::int AS tentativas, max(quando) AS ultima FROM acesso
            WHERE quando >= @desde AND resultado = 'login_desconhecido'
            GROUP BY login ORDER BY max(quando) DESC LIMIT @limite
            """, new { desde, limite })];
    }

    public async Task<IReadOnlyList<RegistroAcesso>> AcessosDoUsuarioAsync(Guid usuarioId, int limite, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<RegistroAcesso>("""
            SELECT quando, login, replace(resultado, '_', '') AS resultado, ip, navegador FROM acesso
            WHERE usuario_id = @usuarioId ORDER BY quando DESC LIMIT @limite
            """, new { usuarioId, limite })];
    }

    public async Task RegistrarAsync(string autor, Guid? usuarioId, string descricao, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("INSERT INTO evento_suporte (autor, usuario_id, descricao) VALUES (@autor, @usuarioId, @descricao)",
            new { autor, usuarioId, descricao });
    }

    public async Task<Pagina<EventoSuporte>> EventosAsync(int pagina, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var total = await conexao.ExecuteScalarAsync<int>("SELECT count(*) FROM evento_suporte");
        var itens = await conexao.QueryAsync<EventoSuporte>("""
            SELECT e.id, e.quando, e.autor, e.usuario_id, u.nome AS usuario_nome, e.descricao
            FROM evento_suporte e LEFT JOIN usuario u ON u.id = e.usuario_id
            ORDER BY e.quando DESC, e.id DESC LIMIT @tamanho OFFSET @deslocamento
            """, new { tamanho = Paginas.Tamanho, deslocamento = Paginas.Deslocamento(pagina) });
        return new Pagina<EventoSuporte>([.. itens], total, Paginas.Normalizar(pagina), Paginas.Tamanho);
    }

    public async Task<Panorama> PanoramaAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return await conexao.QuerySingleAsync<Panorama>("""
            SELECT
              (SELECT count(*) FROM usuario WHERE ativo AND NOT suporte)::int AS usuarios,
              (SELECT count(*) FROM usuario WHERE ativo AND perfil = 'produtor')::int AS produtores,
              (SELECT count(*) FROM fazenda)::int AS fazendas,
              (SELECT count(*) FROM area WHERE ativa)::int AS areas_ativas,
              (SELECT count(*) FROM imagem)::int AS imagens,
              (SELECT count(*) FROM leitura)::int AS leituras,
              (SELECT count(*) FROM leitura WHERE valida)::int AS leituras_validas,
              (SELECT max(data) FROM imagem) AS ultima_imagem,
              (SELECT coalesce(fim, inicio, pedido_em) FROM processamento ORDER BY pedido_em DESC LIMIT 1) AS ultimo_processamento,
              (SELECT status FROM processamento ORDER BY pedido_em DESC LIMIT 1) AS ultimo_status,
              (SELECT scriptname FROM schemaversions ORDER BY schemaversionsid DESC LIMIT 1) AS ultima_migracao,
              pg_size_pretty(pg_database_size(current_database())) AS tamanho_banco,
              postgis_lib_version() AS versao_postgis
            """);
    }
}
