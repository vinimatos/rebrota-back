using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// Notificações da fazenda (sino do topo). Quem vê é o dono e a equipe ativa; o administrador e o suporte só veem as
/// das fazendas em que são donos. Mostra as dos últimos <see cref="DiasNaLista"/> dias. A notificação de uma pessoa só
/// (o aviso do mercado) aparece só para ela, e enquanto ela for o dono ou gerente da fazenda (o vaqueiro não vê dinheiro).
/// </summary>
public sealed class RepositorioNotificacoes(FabricaConexao fabrica)
{
    public const int DiasNaLista = 30;

    private const string DoUsuario = """
        JOIN fazenda f ON f.id = n.fazenda_id
        WHERE (f.usuario_id = @usuarioId
               OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.usuario_id = @usuarioId AND fa.removido_em IS NULL))
          AND (n.usuario_id IS NULL
               OR (n.usuario_id = @usuarioId
                   AND (f.usuario_id = @usuarioId
                        OR EXISTS (SELECT 1 FROM fazenda_acesso fa WHERE fa.fazenda_id = f.id AND fa.usuario_id = @usuarioId
                                     AND fa.removido_em IS NULL AND fa.papel = 'gerente'))))
          AND n.criada_em >= now() - make_interval(days => @dias)
        """;

    /// <summary>Grava as que ainda não existem (pela chave). Devolve quantas entraram.</summary>
    public async Task<int> GravarAsync(Guid fazendaId, IEnumerable<NovaNotificacao> notificacoes, CancellationToken cancelamento = default) =>
        (await GravarNovasAsync(fazendaId, notificacoes, cancelamento)).Count;

    /// <summary>Grava as que ainda não existem (pela chave) e devolve as que entraram agora (para mandar só essas por e-mail).</summary>
    public async Task<IReadOnlyList<NovaNotificacao>> GravarNovasAsync(Guid fazendaId, IEnumerable<NovaNotificacao> notificacoes,
        CancellationToken cancelamento = default)
    {
        var lista = notificacoes.ToList();
        if (lista.Count == 0) return [];
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var gravadas = new List<NovaNotificacao>();
        foreach (var n in lista)
            if (await conexao.ExecuteAsync("""
                INSERT INTO notificacao (fazenda_id, tipo, chave, data, titulo, texto, link, usuario_id)
                VALUES (@fazendaId, @tipo, @chave, @data, @titulo, @texto, @link, @usuarioId)
                ON CONFLICT (fazenda_id, chave) DO NOTHING
                """, new { fazendaId, tipo = n.Tipo.Banco(), chave = n.Chave, data = n.Data, titulo = n.Titulo, texto = n.Texto, link = n.Link,
                    usuarioId = n.UsuarioId }) == 1)
                gravadas.Add(n);
        return gravadas;
    }

    /// <summary>As notificações da pessoa, da data mais nova para a mais velha (no mesmo dia, na ordem em que foram geradas: a foto primeiro).</summary>
    public async Task<IReadOnlyList<Notificacao>> DoUsuarioAsync(Guid usuarioId, Guid? fazendaId = null, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var linhas = await conexao.QueryAsync<Linha>($"""
            SELECT n.id, n.fazenda_id, f.nome AS fazenda_nome, n.tipo, n.data, n.titulo, n.texto, n.link, n.criada_em,
                   EXISTS (SELECT 1 FROM notificacao_lida l WHERE l.notificacao_id = n.id AND l.usuario_id = @usuarioId) AS lida
            FROM notificacao n {DoUsuario}
              AND (@fazendaId::uuid IS NULL OR n.fazenda_id = @fazendaId)
            ORDER BY n.data DESC, n.id
            LIMIT 100
            """, new { usuarioId, fazendaId, dias = DiasNaLista });
        return [.. linhas.Select(l => l.ParaNotificacao())];
    }

    /// <summary>
    /// Quantas a pessoa ainda não abriu (o número do sino), mais os relatórios do CAR e os pedidos para ver os dados da
    /// fazenda esperando a resposta dela (esses só saem da conta quando ela aceita ou recusa, ou quando quem mandou retira).
    /// </summary>
    public async Task<int> NaoLidasAsync(Guid usuarioId, CancellationToken cancelamento = default) =>
        (await SinoAsync(usuarioId, cancelamento)).NaoLidas;

    /// <summary>
    /// O número do sino (<see cref="NaoLidasAsync"/>) e a notificação mais nova que a pessoa vê, lida ou não (a de maior
    /// id: o app compara com a da última vez para saber se chegou alguma). Uma consulta só, para o app perguntar a cada
    /// poucos minutos sem trazer a lista.
    /// </summary>
    public async Task<SinoDaPessoa> SinoAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var (naoLidas, ultima) = await conexao.QuerySingleAsync<(int, long?)>($"""
            SELECT (SELECT count(*) FROM notificacao n {DoUsuario}
                      AND NOT EXISTS (SELECT 1 FROM notificacao_lida l WHERE l.notificacao_id = n.id AND l.usuario_id = @usuarioId))::int
                 + (SELECT count(*) FROM consulta_car_envio e
                    WHERE e.destinatario_id = @usuarioId AND e.aceito_em IS NULL AND e.recusado_em IS NULL AND e.retirado_em IS NULL)::int
                 + (SELECT count(*) FROM autorizacao_dados a
                    WHERE a.produtor_id = @usuarioId AND a.aceito_em IS NULL AND a.recusado_em IS NULL AND a.revogado_em IS NULL)::int,
                   (SELECT max(n.id) FROM notificacao n {DoUsuario})
            """, new { usuarioId, dias = DiasNaLista });
        return new(naoLidas, ultima);
    }

    /// <summary>Marca uma como lida e devolve o caminho dela (nulo se a pessoa não pode ver essa notificação).</summary>
    public async Task<(bool Existe, string? Link)> AbrirAsync(long id, Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var achada = await conexao.QuerySingleOrDefaultAsync<(long Id, string? Link)?>($"""
            SELECT n.id, n.link FROM notificacao n {DoUsuario} AND n.id = @id
            """, new { usuarioId, id, dias = DiasNaLista });
        if (achada is not { } n) return (false, null);
        await conexao.ExecuteAsync("""
            INSERT INTO notificacao_lida (notificacao_id, usuario_id) VALUES (@id, @usuarioId) ON CONFLICT DO NOTHING
            """, new { id, usuarioId });
        return (true, n.Link);
    }

    /// <summary>Marca todas as que a pessoa vê como lidas.</summary>
    public async Task MarcarTodasAsync(Guid usuarioId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync($"""
            INSERT INTO notificacao_lida (notificacao_id, usuario_id)
            SELECT n.id, @usuarioId FROM notificacao n {DoUsuario}
            ON CONFLICT DO NOTHING
            """, new { usuarioId, dias = DiasNaLista });
    }

    private sealed class Linha
    {
        public long Id { get; init; }
        public Guid FazendaId { get; init; }
        public string FazendaNome { get; init; } = "";
        public string Tipo { get; init; } = "";
        public DateOnly Data { get; init; }
        public string Titulo { get; init; } = "";
        public string Texto { get; init; } = "";
        public string? Link { get; init; }
        public DateTimeOffset CriadaEm { get; init; }
        public bool Lida { get; init; }

        public Notificacao ParaNotificacao() => new()
        {
            Id = Id, FazendaId = FazendaId, FazendaNome = FazendaNome, Tipo = ValoresBanco.DoBanco<TipoNotificacao>(Tipo), Data = Data,
            Titulo = Titulo, Texto = Texto, Link = Link, CriadaEm = CriadaEm, Lida = Lida,
        };
    }
}
