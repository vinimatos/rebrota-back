using Dapper;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Dados;

/// <summary>
/// O retrato da fazenda para os primeiros passos (o que já foi lançado, contado no banco) e o que o produtor marca à
/// mão: "os pastos estão certos", "não uso isso" e "fazer depois" (<c>passo_inicial</c>).
/// </summary>
public sealed class RepositorioPrimeirosPassos(FabricaConexao fabrica)
{
    private sealed record Totais(bool TemDesenho, bool TemFoto, bool PastosMexidos, int Represas, int Reservatorios, int ProdutosNoEstoque,
        int Contagens, int Minimos, int CustosFixos, int Estruturas, int ReservasNoCampo, int EventosSaude, int NotasDoCorpo,
        int DiasDePluviometro, int Equipe);

    private sealed record LinhaLote(Guid Id, string Nome, bool TemPeso, bool TemAgua, bool TemComida, bool DeLeite, bool TemLeite);

    public async Task<RetratoDaFazenda> RetratoAsync(Guid fazendaId, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        var c = await conexao.QuerySingleAsync<Totais>($"""
            SELECT
              EXISTS (SELECT 1 FROM area a WHERE a.fazenda_id = @fazendaId AND a.ativa AND a.tipo <> 'represa') AS TemDesenho,
              EXISTS (SELECT 1 FROM leitura le JOIN area a ON a.id = le.area_id WHERE a.fazenda_id = @fazendaId AND le.valida) AS TemFoto,
              (EXISTS (SELECT 1 FROM area_nome n WHERE n.fazenda_id = @fazendaId)
                OR EXISTS (SELECT 1 FROM divisao_area d WHERE d.fazenda_id = @fazendaId)
                OR EXISTS (SELECT 1 FROM juncao_area j WHERE j.fazenda_id = @fazendaId)) AS PastosMexidos,
              -- Só as represas do produtor: a aguada vizinha (fora da fazenda) nunca conta
              (SELECT count(*)::int FROM area a
                 WHERE a.fazenda_id = @fazendaId AND a.ativa AND a.tipo = 'represa' AND {RepresaDoProdutor.Condicao("a")}) AS Represas,
              (SELECT count(*)::int FROM estrutura e WHERE e.fazenda_id = @fazendaId AND e.cancelado_em IS NULL AND e.tipo IN ('cisterna', 'caixa_dagua')) AS Reservatorios,
              (SELECT count(*)::int FROM (
                 SELECT tipo, lower(btrim(coalesce(nome, ''))) FROM racao_compra WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL
                 UNION
                 SELECT tipo, lower(btrim(coalesce(nome, ''))) FROM racao_contagem WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) p) AS ProdutosNoEstoque,
              (SELECT count(*)::int FROM racao_contagem WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS Contagens,
              (SELECT count(*)::int FROM racao_minimo WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS Minimos,
              (SELECT count(*)::int FROM custo_fixo WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS CustosFixos,
              (SELECT count(*)::int FROM estrutura WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS Estruturas,
              (SELECT count(*)::int FROM reserva_campo WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS ReservasNoCampo,
              (SELECT count(*)::int FROM evento_saude es JOIN lote l ON l.id = es.lote_id
                 WHERE l.fazenda_id = @fazendaId AND es.cancelado_em IS NULL AND es.tipo IN ('vacina', 'vermifugo')) AS EventosSaude,
              (SELECT count(*)::int FROM escore_corporal WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL) AS NotasDoCorpo,
              (SELECT count(*)::int FROM chuva_diaria WHERE fazenda_id = @fazendaId AND fonte = 'pluviometro') AS DiasDePluviometro,
              (SELECT count(*)::int FROM fazenda_acesso WHERE fazenda_id = @fazendaId AND removido_em IS NULL) AS Equipe
            """, new { fazendaId });

        // Peso: o do cadastro ou uma pesagem que vale (nem a anulação nem a pesagem anulada)
        var lotes = (await conexao.QueryAsync<LinhaLote>($"""
            SELECT l.id, l.nome,
                   (l.peso_medio_kg IS NOT NULL OR EXISTS (
                      SELECT 1 FROM pesagem p WHERE p.lote_id = l.id AND NOT p.anula
                        AND NOT EXISTS (SELECT 1 FROM pesagem x WHERE x.corrige_id = p.id AND x.anula))) AS TemPeso,
                   ({RepresaDoProdutor.SoSeConta("l.represa_id")} IS NOT NULL OR l.estrutura_agua_id IS NOT NULL) AS TemAgua,
                   (l.so_pasto_desde IS NOT NULL OR EXISTS (SELECT 1 FROM suplemento s WHERE s.lote_id = l.id AND s.ate IS NULL)) AS TemComida,
                   l.finalidade = 'leite' AS DeLeite,
                   EXISTS (SELECT 1 FROM leite_producao lp WHERE lp.lote_id = l.id AND lp.cancelado_em IS NULL) AS TemLeite
            FROM lote l WHERE l.fazenda_id = @fazendaId AND l.ativo
            ORDER BY lower(l.nome)
            """, new { fazendaId })).ToList();

        // O que falta em cada represa para a conta da água: a cadastrada pelo produtor precisa do tamanho de cheia e do
        // nível (a profundidade só estreita a faixa); a coberta de plantas, do nível e da profundidade; a do satélite, da
        // profundidade. A de fora da fazenda não pede nada.
        var represas = await conexao.QueryAsync<(Guid Id, string Nome)>($"""
            SELECT a.id, a.nome FROM area a
            WHERE a.fazenda_id = @fazendaId AND a.ativa AND a.tipo = 'represa'
              AND CASE WHEN a.informada THEN a.cheia_informada_m2 IS NULL OR a.nivel_pct IS NULL
                       WHEN a.coberta_plantas THEN a.profundidade_m IS NULL OR a.nivel_pct IS NULL
                       ELSE a.profundidade_m IS NULL END
              AND {RepresaDoProdutor.Condicao("a")}
            ORDER BY lower(a.nome)
            """, new { fazendaId });
        var reservatorios = await conexao.QueryAsync<(long Id, string Nome)>("""
            SELECT id, nome FROM estrutura
            WHERE fazenda_id = @fazendaId AND cancelado_em IS NULL AND tipo IN ('cisterna', 'caixa_dagua') AND capacidade_litros IS NULL
            ORDER BY lower(nome)
            """, new { fazendaId });
        var marcados = (await conexao.QueryAsync<(string Passo, string Situacao)>(
            "SELECT passo, situacao FROM passo_inicial WHERE fazenda_id = @fazendaId", new { fazendaId })).ToList();

        static ItemPendente Lote(LinhaLote l) => new(l.Id.ToString(), l.Nome);
        return new RetratoDaFazenda
        {
            TemDesenho = c.TemDesenho,
            TemFoto = c.TemFoto,
            PastosMexidos = c.PastosMexidos,
            PastosConfirmados = marcados.Any(m => m.Situacao == "confirmado"),
            Lotes = [.. lotes.Select(Lote)],
            LotesSemPeso = [.. lotes.Where(l => !l.TemPeso).Select(Lote)],
            LotesSemAgua = [.. lotes.Where(l => !l.TemAgua).Select(Lote)],
            LotesSemComida = [.. lotes.Where(l => !l.TemComida).Select(Lote)],
            LotesDeLeite = [.. lotes.Where(l => l.DeLeite).Select(Lote)],
            LotesDeLeiteSemLeite = [.. lotes.Where(l => l.DeLeite && !l.TemLeite).Select(Lote)],
            Represas = c.Represas,
            RepresasSemProfundidade = [.. represas.Select(r => new ItemPendente(r.Id.ToString(), r.Nome))],
            Reservatorios = c.Reservatorios,
            ReservatoriosSemCapacidade = [.. reservatorios.Select(r => new ItemPendente(r.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Nome))],
            ProdutosNoEstoque = c.ProdutosNoEstoque,
            Contagens = c.Contagens,
            Minimos = c.Minimos,
            CustosFixos = c.CustosFixos,
            Estruturas = c.Estruturas,
            ReservasNoCampo = c.ReservasNoCampo,
            EventosSaude = c.EventosSaude,
            NotasDoCorpo = c.NotasDoCorpo,
            DiasDePluviometro = c.DiasDePluviometro,
            Equipe = c.Equipe,
            NaoUsa = marcados.Where(m => m.Situacao == "nao_uso").Select(m => ValoresBanco.DoBanco<PassoInicial>(m.Passo)).ToHashSet(),
            Adiados = marcados.Where(m => m.Situacao == "depois").Select(m => ValoresBanco.DoBanco<PassoInicial>(m.Passo)).ToHashSet(),
        };
    }

    /// <summary>As fazendas com dono produtor, para o painel de suporte: nome, dono e o último acesso dele.</summary>
    public async Task<IReadOnlyList<(Guid Id, string Nome, string? Dono, DateTimeOffset? UltimoAcesso)>> FazendasAsync(CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        return [.. await conexao.QueryAsync<(Guid, string, string?, DateTimeOffset?)>("""
            SELECT f.id, f.nome, u.nome, u.ultimo_acesso
            FROM fazenda f JOIN usuario u ON u.id = f.usuario_id
            ORDER BY lower(f.nome), f.id
            """)];
    }

    /// <summary>"Os pastos estão certos" (só os pastos se confirmam).</summary>
    public Task ConfirmarPastosAsync(Guid fazendaId, Guid usuarioId, CancellationToken cancelamento = default) =>
        MarcarAsync(fazendaId, PassoInicial.Pastos, "confirmado", usuarioId, cancelamento);

    /// <summary>"Não uso isso": o passo não fica mais pendente (o banco recusa nos pastos e no rebanho).</summary>
    public Task NaoUsoAsync(Guid fazendaId, PassoInicial passo, Guid usuarioId, CancellationToken cancelamento = default) =>
        MarcarAsync(fazendaId, passo, "nao_uso", usuarioId, cancelamento);

    /// <summary>"Fazer depois": o passo continua faltando, mas o próximo passo pula ele.</summary>
    public Task AdiarAsync(Guid fazendaId, PassoInicial passo, Guid usuarioId, CancellationToken cancelamento = default) =>
        MarcarAsync(fazendaId, passo, "depois", usuarioId, cancelamento);

    /// <summary>Desfaz a marca do passo (volta a valer só o que os dados mostram).</summary>
    public async Task DesmarcarAsync(Guid fazendaId, PassoInicial passo, CancellationToken cancelamento = default)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("DELETE FROM passo_inicial WHERE fazenda_id = @fazendaId AND passo = @passo",
            new { fazendaId, passo = passo.Banco() });
    }

    private async Task MarcarAsync(Guid fazendaId, PassoInicial passo, string situacao, Guid usuarioId, CancellationToken cancelamento)
    {
        await using var conexao = await fabrica.AbrirAsync(cancelamento);
        await conexao.ExecuteAsync("""
            INSERT INTO passo_inicial (fazenda_id, passo, situacao, usuario_id) VALUES (@fazendaId, @passo, @situacao, @usuarioId)
            ON CONFLICT (fazenda_id, passo) DO UPDATE SET situacao = EXCLUDED.situacao, usuario_id = EXCLUDED.usuario_id, criado_em = now()
            """, new { fazendaId, passo = passo.Banco(), situacao, usuarioId });
    }
}
