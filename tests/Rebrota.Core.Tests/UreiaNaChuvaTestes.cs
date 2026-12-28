using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Ureia na chegada das chuvas: o aviso direto é só do lote com ureia informada ("Tem ureia" sim ou o nome dizendo), e
/// dispara com chuva forte de verdade, com a chuva que pegou na época ou com a previsão de chuva forte com boa chance.
/// </summary>
public class UreiaNaChuvaTestes
{
    private static readonly ServicoUreiaNaChuva Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 12, 18);
    private static readonly Guid Vacas = Guid.NewGuid(), Garrotes = Guid.NewGuid(), Bezerros = Guid.NewGuid(), Novilhas = Guid.NewGuid();

    private static Suplemento Sup(TipoSuplemento tipo, string? nome, bool? temUreia, DateOnly? ate = null) =>
        new(1, tipo, nome, 0.1m, null, Hoje.AddDays(-60), ate, TemUreia: temUreia);

    private static readonly LoteComUreia VacasComSal = new(Vacas, "Vacas paridas", ["sal mineral"], false);

    [Fact]
    public void ComUreia_SoRespostaSimOuNome_NaoSeiEEncerradoFicamDeFora()
    {
        var suplementos = new Dictionary<Guid, IReadOnlyList<Suplemento>>
        {
            [Vacas] = [Sup(TipoSuplemento.SalMineral, null, true), Sup(TipoSuplemento.Silagem, null, null)],
            [Garrotes] = [Sup(TipoSuplemento.Proteinado, "Sal ureado", null)],
            // "Não sei" não conta: fica com a nota discreta
            [Bezerros] = [Sup(TipoSuplemento.Proteinado, "Boi Forte", null)],
            // Já tirou a ureia
            [Novilhas] = [Sup(TipoSuplemento.SalMineral, null, true, Hoje.AddDays(-5))],
        };

        var lotes = ServicoUreiaNaChuva.ComUreia([(Vacas, "Vacas paridas"), (Garrotes, "Garrotes"), (Bezerros, "Bezerros"), (Novilhas, "Novilhas")],
            suplementos);

        Assert.Equal([VacasComSal, new(Garrotes, "Garrotes", ["Sal ureado"], true)], lotes, new IgualLote());
    }

    [Fact]
    public void Gatilho_ChuvaForteRecente_VemPrimeiro()
    {
        var pegou = new InvernoDoAno(2026, EstadoInverno.Pegou, new DateOnly(2026, 11, 20), 45, null, null, null, Hoje);

        var g = ServicoUreiaNaChuva.Gatilho(pegou, [new(Hoje.AddDays(-12), 40), new(Hoje.AddDays(-2), 25), new(Hoje.AddDays(-1), 8)], null, EpocaDasChuvas.DoSertao, Hoje);

        Assert.Equal(new ChuvaParaUreia(GatilhoUreia.ChuvaForte, Hoje.AddDays(-2), 25), g);
    }

    [Fact]
    public void Gatilho_ChuvaQuePegouOuComecou_SoNaEpocaDeHoje()
    {
        var pegou = new InvernoDoAno(2026, EstadoInverno.Pegou, new DateOnly(2026, 11, 20), 45, null, null, null, Hoje);
        var esperando = pegou with { Estado = EstadoInverno.Esperando, ConfirmaEm = new DateOnly(2026, 12, 20) };

        Assert.Equal(GatilhoUreia.Pegou, ServicoUreiaNaChuva.Gatilho(pegou, [], null, EpocaDasChuvas.DoSertao, Hoje)!.Gatilho);
        Assert.Equal(GatilhoUreia.Comecou, ServicoUreiaNaChuva.Gatilho(esperando, [], null, EpocaDasChuvas.DoSertao, Hoje)!.Gatilho);
        // Fora da época, a chuva que pegou no verão passado não dispara
        Assert.Null(ServicoUreiaNaChuva.Gatilho(pegou with { Ano = 2025 }, [], null, EpocaDasChuvas.DoSertao, new DateOnly(2026, 7, 10)));
        Assert.Null(ServicoUreiaNaChuva.Gatilho(pegou with { Estado = EstadoInverno.AindaNao, Data = null }, [new(Hoje.AddDays(-3), 15)], null, EpocaDasChuvas.DoSertao, Hoje));
    }

    [Fact]
    public void Gatilho_Previsao_SoComBoaChanceDeChuvaForte_EPrevisaoRecente()
    {
        Previsao Prev(double mm, int? chance, DateOnly? emitida = null) =>
            new(emitida ?? Hoje, [new(Hoje.AddDays(1), 5, 90), new(Hoje.AddDays(3), mm, chance)]);

        Assert.Equal(new ChuvaParaUreia(GatilhoUreia.Previsao, Hoje.AddDays(3), null, Hoje), ServicoUreiaNaChuva.Gatilho(null, [], Prev(30, 70), EpocaDasChuvas.DoSertao, Hoje));
        Assert.Null(ServicoUreiaNaChuva.Gatilho(null, [], Prev(30, 40), EpocaDasChuvas.DoSertao, Hoje));
        Assert.Null(ServicoUreiaNaChuva.Gatilho(null, [], Prev(30, null), EpocaDasChuvas.DoSertao, Hoje));
        Assert.Null(ServicoUreiaNaChuva.Gatilho(null, [], Prev(12, 90), EpocaDasChuvas.DoSertao, Hoje));
        Assert.Null(ServicoUreiaNaChuva.Gatilho(null, [], Prev(30, 70, Hoje.AddDays(-5)), EpocaDasChuvas.DoSertao, Hoje));
    }

    [Fact]
    public void Ponto_DoLote_LevaAoLote_MaisAltoQuandoAChuvaVeio()
    {
        var ponto = Assert.Single(Servico.Pontos([VacasComSal], new(GatilhoUreia.ChuvaForte, Hoje.AddDays(-2), 25), Hoje));

        Assert.Equal((RecursoAtencao.Rebanho, 4, Vacas, "Vacas paridas", "Chuva e ureia"),
            (ponto.Recurso, ponto.Gravidade, ponto.AreaId, ponto.Onde, ponto.Rotulo));
        Assert.StartsWith("Choveu 25 mm em ", ponto.OQueVimos);
        Assert.EndsWith("O lote Vacas paridas come sal mineral com ureia.", ponto.OQueVimos);
        Assert.Contains("suspender", ponto.OQueConferir);
        Assert.Contains("adaptação", ponto.OQueConferir);
        Assert.Equal(OrigemDado.Estimativa, ponto.Origem);

        var previsto = Assert.Single(Servico.Pontos([new(Garrotes, "Garrotes", ["Sal ureado"], true)],
            new(GatilhoUreia.Previsao, Hoje.AddDays(3), null, Hoje), Hoje));
        Assert.Equal((3, OrigemDado.Previsao), (previsto.Gravidade, previsto.Origem));
        // O nome já diz ureia: não repete "com ureia"
        Assert.EndsWith("O lote Garrotes come Sal ureado.", previsto.OQueVimos);
        Assert.Contains("cocho coberto", previsto.OQueConferir);
    }

    [Fact]
    public void SemGatilho_NenhumPontoNemAviso()
    {
        Assert.Empty(Servico.Pontos([VacasComSal], null, Hoje));
        Assert.Empty(Servico.Notificacoes([VacasComSal], null, EpocaDasChuvas.DoSertao, Hoje));
    }

    [Fact]
    public void Notificacao_UmaPorLoteEPorEpoca()
    {
        var aviso = Assert.Single(Servico.Notificacoes([VacasComSal], new(GatilhoUreia.Pegou, new DateOnly(2026, 11, 20), null), EpocaDasChuvas.DoSertao, Hoje));

        Assert.Equal((TipoNotificacao.Ureia, $"ureia:2026:{Vacas}", "Chuva e ureia no lote Vacas paridas", $"/lote/{Vacas}"),
            (aviso.Tipo, aviso.Chave, aviso.Titulo, aviso.Link));
        Assert.StartsWith("A chuva pegou em ", aviso.Texto);
        // Janeiro ainda é a época que começou em outubro; julho é seca
        Assert.Equal($"ureia:2026:{Vacas}", ServicoUreiaNaChuva.Chave(Vacas, EpocaDasChuvas.DoSertao, new DateOnly(2027, 1, 15)));
        Assert.Equal($"ureia:2027-seca:{Vacas}", ServicoUreiaNaChuva.Chave(Vacas, EpocaDasChuvas.DoSertao, new DateOnly(2027, 7, 15)));
    }

    private sealed class IgualLote : IEqualityComparer<LoteComUreia>
    {
        public bool Equals(LoteComUreia? a, LoteComUreia? b) =>
            a is not null && b is not null && (a.Id, a.Nome, a.NomeDizUreia) == (b.Id, b.Nome, b.NomeDizUreia) && a.Produtos.SequenceEqual(b.Produtos);

        public int GetHashCode(LoteComUreia l) => l.Id.GetHashCode();
    }
}

/// <summary>No banco: o lote com "Tem ureia" sim e chuva forte no pluviômetro ganha o aviso no sino uma vez só; o "não sei", nada.</summary>
public sealed class UreiaNaChuvaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task Notificar_SoOLoteComUreia_UmaVez()
    {
        var hoje = new DateOnly(2026, 12, 18);
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Dono', @login, 'x', 'produtor') RETURNING id
            """, new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var gado = new RepositorioGado(banco.Fabrica);
        var vacas = await gado.CriarAsync(fazenda, "Vacas", CategoriaLote.Vaca, 10, null, null, hoje.AddDays(-90));
        var bezerros = await gado.CriarAsync(fazenda, "Bezerros", CategoriaLote.Bezerro, 10, null, null, hoje.AddDays(-90));
        await gado.ComecarSuplementosAsync(vacas, [new NovoSuplemento(TipoSuplemento.SalMineral, null, 0.1m, null, TemUreia: true)],
            hoje.AddDays(-60), null);
        await gado.ComecarSuplementosAsync(bezerros, [new NovoSuplemento(TipoSuplemento.Proteinado, "Boi Forte", 0.2m, null)],
            hoje.AddDays(-60), null);
        var chuva = new RepositorioChuva(banco.Fabrica);
        await chuva.GravarPluviometroAsync(fazenda, hoje.AddDays(-1), 32);
        var notificacoes = new RepositorioNotificacoes(banco.Fabrica);
        var ureia = new UreiaNaChuvaDaFazenda(gado, chuva, new ServicoUreiaNaChuva(Frases.Padrao));

        Assert.Equal(1, await ureia.NotificarAsync(fazenda, notificacoes, hoje));
        Assert.Equal(0, await ureia.NotificarAsync(fazenda, notificacoes, hoje.AddDays(1)));

        var aviso = Assert.Single(await notificacoes.DoUsuarioAsync(dono, fazenda));
        Assert.Equal((TipoNotificacao.Ureia, $"/lote/{vacas}"), (aviso.Tipo, aviso.Link));
        Assert.Equal(["Vacas"], (await ureia.PontosAsync(fazenda, hoje, await gado.ListarDaFazendaAsync(fazenda))).Select(p => p.Onde));
    }
}
