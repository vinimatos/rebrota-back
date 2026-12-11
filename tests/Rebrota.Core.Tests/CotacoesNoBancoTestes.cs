using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Parâmetros e cotações no banco: o catálogo igual ao do código, a faixa e o histórico que não se edita, o número da
/// fazenda por cima do sistema, a cotação que só se exclui, e a busca automática que não grava duas vezes e fecha
/// "fora do ar" com o motivo.
/// </summary>
public sealed class CotacoesNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Feira de Santana', 'BA', @usuario) RETURNING id", new { usuario });
        return (usuario, fazenda);
    }

    [FatoComBanco]
    public async Task Catalogo_DoBanco_IgualAoDoCodigo()
    {
        var doBanco = await new RepositorioParametros(banco.Fabrica).CatalogoDoBancoAsync();
        Assert.Equal(CatalogoParametros.Todos.OrderBy(p => p.Chave, StringComparer.Ordinal),
            doBanco.OrderBy(p => p.Chave, StringComparer.Ordinal));
    }

    [FatoComBanco]
    public async Task Parametros_FazendaPorCimaDoSistema_ForaDaFaixaRecusado_HistoricoNaoSeEdita()
    {
        var (usuario, fazenda) = await CriarAsync();
        var repositorio = new RepositorioParametros(banco.Fabrica);

        await repositorio.GravarAsync("rc_saida_pct", null, 53m, "Frigorífico da região", usuario);
        await repositorio.GravarAsync("rc_saida_pct", fazenda, 55m, "Animais mais pesados", usuario);
        await repositorio.GravarAsync("mortalidade_pct", fazenda, 1m, null, usuario);
        await repositorio.GravarAsync("mortalidade_pct", fazenda, null, "Voltar ao padrão", usuario);

        Assert.Equal(53m, (await repositorio.ParametrosAsync(null)).RcSaidaPct);
        var daFazenda = await repositorio.ParametrosAsync(fazenda);
        Assert.Equal((55m, 0.5m), (daFazenda.RcSaidaPct, daFazenda.MortalidadePct));
        // A outra fazenda não vê o número desta
        var (_, outra) = await CriarAsync();
        Assert.Equal(53m, (await repositorio.ParametrosAsync(outra)).RcSaidaPct);
        Assert.Equal(2, (await repositorio.HistoricoAsync(fazenda, "rc_saida_pct")).Count);

        var fora = await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarAsync("rc_saida_pct", null, 80m, null, usuario));
        Assert.Equal(PostgresErrorCodes.CheckViolation, fora.SqlState);
        // Sem fazenda, nulo não existe (o sistema sempre tem um número)
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.GravarAsync("rc_saida_pct", null, null, null, usuario));

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE parametro_confinamento_valor SET valor = 52 WHERE chave = 'rc_saida_pct'"));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM parametro_confinamento_valor WHERE chave = 'rc_saida_pct'"));
        // A fazenda apagada leva os números dela junto
        await c.ExecuteAsync("DELETE FROM fazenda WHERE id = @fazenda", new { fazenda });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM parametro_confinamento_valor WHERE fazenda_id = @fazenda", new { fazenda }));
    }

    [FatoComBanco]
    public async Task Cotacoes_ReferenciasDoDocumento_LancamentoSemDuplicar_SoExclui()
    {
        var (usuario, fazenda) = await CriarAsync();
        var repositorio = new RepositorioCotacoes(banco.Fabrica);

        // As referências de novembro do documento já estão no banco
        var boi = await repositorio.ParaContasAsync(null, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba);
        Assert.Contains(boi, c => (c.Praca, c.Preco, c.Origem, c.Data) == ("Feira de Santana", 410m, OrigemCotacao.Documento, new DateOnly(2026, 11, 24)));
        var magro = Assert.Single(await repositorio.ParaContasAsync(null, CategoriaCotacao.BoiMagro, UnidadeCotacao.Cabeca));
        Assert.Equal((5635m, 375m), (magro.Preco, magro.PesoReferenciaKg));
        var referencia = ServicoCotacao.Referencia(boi, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, Hoje, 15)!;
        Assert.Equal((410m, 9, false), (referencia.Preco, referencia.DiasAtras, referencia.Velha));

        // O preço que ofereceram ao produtor: o reenvio do formulário não grava duas vezes
        var envio = Guid.NewGuid();
        Assert.True(await repositorio.LancarAsync(fazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, 999m, "Feira de Santana", "ba",
            new DateOnly(2026, 12, 1), 400m, "Oferta ao produtor", null, usuario, envio));
        Assert.False(await repositorio.LancarAsync(fazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba, null, "Feira de Santana", "BA",
            new DateOnly(2026, 12, 1), 400m, "Oferta ao produtor", null, usuario, envio));
        var daFazenda = await repositorio.ParaContasAsync(fazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba);
        var oferta = daFazenda[0];
        Assert.Equal((fazenda, 400m, (decimal?)null, "BA", "Técnica"), (oferta.FazendaId, oferta.Preco, oferta.PesoReferenciaKg, oferta.Uf, oferta.Usuario));
        // A outra fazenda não vê a oferta
        Assert.DoesNotContain(await repositorio.ParaContasAsync(Guid.NewGuid(), CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), c => c.Id == oferta.Id);

        // Não se edita nem se apaga: só exclui (e só a da própria fazenda)
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE cotacao_arroba SET preco = 1 WHERE id = @id", new { id = oferta.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM cotacao_arroba WHERE id = @id", new { id = oferta.Id }));
        Assert.False(await repositorio.ExcluirAsync(oferta.Id, null, usuario));
        Assert.True(await repositorio.ExcluirAsync(oferta.Id, fazenda, usuario));
        Assert.False(await repositorio.ExcluirAsync(oferta.Id, fazenda, usuario));
        Assert.DoesNotContain(await repositorio.ParaContasAsync(fazenda, CategoriaCotacao.BoiGordo, UnidadeCotacao.Arroba), x => x.Id == oferta.Id);
        var historico = await repositorio.HistoricoAsync(fazenda, 1);
        Assert.False(Assert.Single(historico.Itens).Valendo);
    }

    [FatoComBanco]
    public async Task Busca_GravaUmaVezSo_NaoExcluiAAutomatica_FalhaFicaForaDoArComOMotivo()
    {
        var (usuario, _) = await CriarAsync();
        var repositorio = new RepositorioCotacoes(banco.Fabrica);
        var configuracao = new ConfiguracaoCotacoes { PausaEntrePaginasMs = 0 };
        var pagina = new ClienteDeTeste(CotacoesTestes.PaginaSeagri());
        var busca = new BuscaDeCotacoes(repositorio, pagina, configuracao);

        var primeira = await busca.BuscarAsync(Hoje, null);
        Assert.Equal((true, 18, 18, new DateOnly(2026, 10, 27), (string?)null), (primeira.Rodou, primeira.Lidas, primeira.Novas, primeira.UltimaData, primeira.Motivo));
        // A paginação dizia 28 páginas: pediu todas, a primeira desde o começo do ano
        Assert.Equal(28, pagina.Pedidos.Count);
        Assert.Equal((new DateOnly(2026, 1, 1), Hoje, 0), pagina.Pedidos[0]);

        // De novo: pede desde uma semana antes da última e não grava nada duas vezes
        pagina.Pedidos.Clear();
        var segunda = await busca.BuscarAsync(Hoje, usuario);
        Assert.Equal((18, 0), (segunda.Lidas, segunda.Novas));
        Assert.Equal(new DateOnly(2026, 10, 20), pagina.Pedidos[0].Desde);

        var ultimas = await repositorio.UltimasPorPracaAsync();
        var feira = Assert.Single(ultimas, c => c.PracaChave == "feira de santana");
        Assert.Equal((410m, OrigemCotacao.Documento), (feira.Preco, feira.Origem)); // a do documento (24/11) é mais nova que a da SEAGRI (27/10)
        var jequie = Assert.Single(ultimas, c => c.PracaChave == "jequie");
        Assert.Equal((335m, OrigemCotacao.Automatica, "SEAGRI-BA", "Jequié"), (jequie.Preco, jequie.Origem, jequie.Fonte, jequie.Praca));
        Assert.False(await repositorio.ExcluirAsync(jequie.Id, null, usuario));

        // Fora do ar: a rodada fecha com o motivo, sem erro
        var falha = await new BuscaDeCotacoes(repositorio, new ClienteDeTeste(null), configuracao).BuscarAsync(Hoje, null);
        Assert.Equal((true, "não respondeu em 20 segundos"), (falha.Rodou, falha.Motivo));
        var rodadas = await repositorio.BuscasAsync(LeitorSeagri.CodigoBusca);
        Assert.Equal([StatusBuscaCotacao.ForaDoAr, StatusBuscaCotacao.Concluida, StatusBuscaCotacao.Concluida], rodadas.Select(r => r.Status));
        Assert.Equal(("não respondeu em 20 segundos", "Técnica"), (rodadas[0].Mensagem, rodadas[1].Usuario));

        // Uma rodada por vez; a presa há mais de uma hora vira "fora do ar"
        var aberta = await repositorio.IniciarBuscaAsync(LeitorSeagri.CodigoBusca, Hoje, Hoje, null);
        Assert.NotNull(aberta);
        Assert.False((await busca.BuscarAsync(Hoje, null)).Rodou);
        await using (var c = await banco.Fabrica.AbrirAsync())
            await c.ExecuteAsync("UPDATE cotacao_busca SET inicio = now() - interval '2 hours' WHERE id = @aberta", new { aberta });
        Assert.True((await busca.BuscarAsync(Hoje, null)).Rodou);
        Assert.Contains(await repositorio.BuscasAsync(LeitorSeagri.CodigoBusca), r => r.Id == aberta && r.Mensagem == RepositorioCotacoes.MotivoBuscaPresa);
    }

    /// <summary>A SEAGRI de mentira: a página 0 é a gravada; as outras, o período sem cotação. Nulo: fora do ar.</summary>
    private sealed class ClienteDeTeste(string? primeira) : IClienteSeagri
    {
        public List<(DateOnly Desde, DateOnly Ate, int Pagina)> Pedidos { get; } = [];

        public Task<ResultadoFonte<string>> PaginaAsync(DateOnly desde, DateOnly ate, int pagina, CancellationToken cancelamento = default)
        {
            Pedidos.Add((desde, ate, pagina));
            if (primeira is null) return Task.FromResult(Fonte.ForaDoAr<string>("não respondeu em 20 segundos"));
            return Task.FromResult(Fonte.Certo(pagina == 0 ? primeira : """<div class="view view-cotacoes view-id-cotacoes"></div>"""));
        }
    }
}
