using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O lote que bebe em mais de uma água: a conta divide o que ele bebe em partes iguais, e a tela aceita várias.</summary>
public sealed class AguaEmVariasFontesTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 9);
    private static readonly Guid Fazenda = Guid.NewGuid();
    private static readonly ServicoAutonomia Regra = new();
    private static readonly ServicoRepresa Agua = new(Frases.Padrao, new ConfiguracaoRepresa(), new ConfiguracaoGado());
    private static readonly ServicoAguaDoLote Tela = new(Frases.Padrao);
    private static readonly Guid Garrotes = Guid.NewGuid();

    // Caixa: 2.000 litros; cisterna: 16.000 litros; 2 garrotes de 450 kg bebem 100 litros por dia
    private static readonly Estrutura Caixa = new(1, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, null, 2000, 100, Hoje);
    private static readonly Estrutura Cisterna = new(2, TipoEstrutura.Cisterna, "Cisterna", null, null, null, null, 16000, 100, Hoje);
    private static readonly LoteBebendo Lote = new(Garrotes, "Garrotes", 2, 450m);
    private static readonly string FaltaAgua = Frases.Preencher(Frases.Padrao.Autonomia.FaltaAgua, ("lote", "Garrotes"));

    private static AutonomiaDaFazenda Montar(params LoteNaConta[] lotes) =>
        Regra.Montar(new EntradasAutonomia(Fazenda, Hoje, [], [], [], [], [], [Caixa, Cisterna], lotes), new ServicoEstoque(Frases.Padrao), Agua);

    [Fact]
    public void Consumo_ComAParte_EhAParteDoLote() =>
        Assert.Equal(Agua.ConsumoM3Dia([Lote]) / 2, Agua.ConsumoM3Dia([Lote with { Parte = 0.5m }]), 6);

    [Fact]
    public void DuasAguas_CadaUmaRecebeMetade()
    {
        var umaSo = Montar(new LoteNaConta(Lote, null, 1));
        Assert.Equal(Hoje.AddDays(20), umaSo.Fontes.Single(f => f.Nome == "Caixa").Ate);

        // Bebendo na caixa e na cisterna: 50 litros por dia em cada; a caixa dura o dobro
        var duas = Montar(new LoteNaConta(Lote, null, 1, Outras: [new FonteDoLote(null, 2)]));
        Assert.Equal(Hoje.AddDays(40), duas.Fontes.Single(f => f.Nome == "Caixa").Ate);
        Assert.Equal(Hoje.AddDays(320), duas.Fontes.Single(f => f.Nome == "Cisterna").Ate);
        Assert.DoesNotContain(FaltaAgua, duas.Falta);
    }

    [Fact]
    public void OutraAguaQueNaoVale_NaoDivide()
    {
        // A fonte 99 não está na fazenda (cancelada): o lote bebe tudo na caixa
        var a = Montar(new LoteNaConta(Lote, null, 1, Outras: [new FonteDoLote(null, 99)]));
        Assert.Equal(Hoje.AddDays(20), a.Fontes.Single(f => f.Nome == "Caixa").Ate);
    }

    [Fact]
    public void SoComOutraAgua_NaoFaltaAgua()
    {
        // A principal não vale (represa que não conta mais), mas o lote também bebe na cisterna
        var a = Montar(new LoteNaConta(Lote, null, null, Outras: [new FonteDoLote(null, 2)]));
        Assert.DoesNotContain(FaltaAgua, a.Falta);
        Assert.Equal(Hoje.AddDays(160), a.Fontes.Single(f => f.Nome == "Cisterna").Ate);
    }

    [Fact]
    public void LoteNaConta_FontesTrocarENaFonte()
    {
        var represa = Guid.NewGuid();
        var l = new LoteNaConta(Lote, represa, null, Outras: [new FonteDoLote(null, 1), new FonteDoLote(represa, null)]);
        Assert.Equal([new FonteDoLote(represa, null), new FonteDoLote(null, 1)], l.Fontes);
        Assert.True(l.BebeEm(null, 1));
        Assert.Equal(0.5m, l.NaFonte.Parte);

        var trocado = l.Trocar(new FonteDoLote(represa, null), new FonteDoLote(null, 2));
        Assert.Equal([new FonteDoLote(null, 2), new FonteDoLote(null, 1)], trocado.Fontes);
        // Trocando para uma que ele já bebe: fica só nela
        Assert.Equal([new FonteDoLote(null, 1)], l.Trocar(new FonteDoLote(represa, null), new FonteDoLote(null, 1)).Fontes);
    }

    [Fact]
    public void SeSecar_OsLotesDeVariasAguasEntram()
    {
        var se = Regra.SeSecar(new EntradasAutonomia(Fazenda, Hoje, [], [], [], [], [], [Caixa, Cisterna],
            [new LoteNaConta(Lote, null, 1, Outras: [new FonteDoLote(null, 2)])]), new ServicoEstoque(Frases.Padrao), Agua);
        // Se a caixa secar, os garrotes ficam só na cisterna: 100 litros por dia, 160 dias
        var caixa = se.Single(s => s.Fonte == "Caixa");
        Assert.Equal(["Garrotes"], caixa.Lotes);
        Assert.Equal(Hoje.AddDays(160), caixa.Alternativas.Single(a => a.Nome == "Cisterna").Ate);
    }

    [Fact]
    public void Tela_ConfereEAvisa()
    {
        var represa = new FonteDoLote(Guid.NewGuid(), null);
        var cisterna = new FonteDoLote(null, 2);
        Assert.Equal(CampoAguaDoLote.Principal, Tela.ConferirFontes([], default)!.Value.Campo);
        Assert.Equal(CampoAguaDoLote.Reserva, Tela.ConferirFontes([represa, cisterna], cisterna)!.Value.Campo);
        Assert.Null(Tela.ConferirFontes([represa, cisterna], default));

        Assert.Equal("A, B e C", Tela.Lista(["A", "B", "C"]));
        var antes = new AguaDoLote(represa, "Represa das Palmas", default, null);
        var depois = new AguaDoLote(represa, "Represa das Palmas", default, null, [new FonteComNome(cisterna, "Cisterna")]);
        var aviso = Tela.Aviso(antes, depois, "Bezerros");
        Assert.True(aviso.Mudou);
        Assert.Contains("Represa das Palmas e Cisterna", aviso.Mensagem);
        // As mesmas águas em outra ordem: nada mudou
        var trocadas = new AguaDoLote(cisterna, "Cisterna", default, null, [new FonteComNome(represa, "Represa das Palmas")]);
        Assert.False(Tela.Aviso(depois, trocadas, "Bezerros").Mudou);
    }
}

/// <summary>Várias águas no banco: as outras do lote, a de hoje que sai dá lugar a outra, e a represa marca sem tirar o lote de onde bebia.</summary>
public sealed class AguaEmVariasFontesNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private async Task<(Guid Fazenda, Guid RepresaA, Guid RepresaB, long Cisterna, Guid Lote)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Lia', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Tanque Novo', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Represa(string nome, string wkt) => await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, 'represa', ST_GeomFromText(@wkt, 4674)) RETURNING id",
            new { fazenda, nome, wkt });
        var a = await Represa("Represa das Palmas", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.50,-41.71 -12.50,-41.71 -12.51)))");
        var b = await Represa("Represa maior", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.50,-41.70 -12.50,-41.70 -12.51)))");
        var cisterna = await new RepositorioManutencao(banco.Fabrica).CriarEstruturaAsync(fazenda, TipoEstrutura.Cisterna, "Cisterna", null, null, null, usuario);
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Bezerros', 'garrote', 20) RETURNING id", new { fazenda });
        return (fazenda, a, b, cisterna, lote);
    }

    [FatoComBanco]
    public async Task VariasAguas_GravaLeETiraAReservaIgual()
    {
        var (fazenda, a, b, cisterna, lote) = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);
        Assert.True(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(a, null), new FonteDoLote(null, cisterna),
            [new FonteDoLote(b, null)]));
        var lida = (await agua.AguaDoLoteAsync(fazenda, lote))!;
        Assert.Equal([new FonteDoLote(a, null), new FonteDoLote(b, null)], lida.Fontes);
        Assert.Equal(["Represa das Palmas", "Represa maior"], lida.Nomes);
        Assert.Equal(new FonteDoLote(null, cisterna), lida.Reserva);

        // A cisterna passa a ser uma das águas de hoje: deixa de ser a reserva
        Assert.True(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(a, null), new FonteDoLote(null, cisterna),
            [new FonteDoLote(b, null), new FonteDoLote(null, cisterna)]));
        lida = (await agua.AguaDoLoteAsync(fazenda, lote))!;
        Assert.Equal(3, lida.Fontes.Count);
        Assert.True(lida.Reserva.Vazia);

        // Uma só de novo: as outras saem
        Assert.True(await agua.DefinirAguaDoLoteAsync(fazenda, lote, new FonteDoLote(b, null), default, []));
        Assert.Equal([new FonteDoLote(b, null)], (await agua.AguaDoLoteAsync(fazenda, lote))!.Fontes);
    }

    [FatoComBanco]
    public async Task MarcarNaRepresa_SomaSemTirar_EDesmarcarPassaAOutra()
    {
        var (fazenda, a, b, _, lote) = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);
        // Sem água: a primeira marcada vira a de hoje
        await agua.DefinirLotesAsync(fazenda, a, [lote]);
        Assert.Equal([new FonteDoLote(a, null)], (await agua.AguaDoLoteAsync(fazenda, lote))!.Fontes);
        // Marcado também na outra represa: bebe nas duas
        await agua.DefinirLotesAsync(fazenda, b, [lote]);
        Assert.Equal([new FonteDoLote(a, null), new FonteDoLote(b, null)], (await agua.AguaDoLoteAsync(fazenda, lote))!.Fontes);
        // Marcar de novo não repete
        await agua.DefinirLotesAsync(fazenda, a, [lote]);
        Assert.Equal(2, (await agua.AguaDoLoteAsync(fazenda, lote))!.Fontes.Count);
        // Desmarcado da de hoje: a outra toma o lugar
        await agua.DefinirLotesAsync(fazenda, a, []);
        var lida = (await agua.AguaDoLoteAsync(fazenda, lote))!;
        Assert.Equal((new FonteDoLote(b, null), 1), (lida.Principal, lida.Fontes.Count));
        Assert.Equal([new FonteDoLote(b, null)], (await agua.LotesComFonteAsync(fazenda)).Where(l => l.Lote.Id == lote)
            .Select(l => new FonteDoLote(l.RepresaId, l.EstruturaId)));
        Assert.Empty(await agua.OutrasAguasAsync(fazenda));
    }

    [FatoComBanco]
    public async Task MarcarNaCisterna_SomaSemTirarDaRepresa()
    {
        var (fazenda, a, _, cisterna, lote) = await CriarAsync();
        var agua = new RepositorioAgua(banco.Fabrica);
        await agua.DefinirLotesAsync(fazenda, a, [lote]);
        await new RepositorioManutencao(banco.Fabrica).SalvarAguaAsync(fazenda, cisterna, 16000, null, [lote]);
        Assert.Equal([new FonteDoLote(a, null), new FonteDoLote(null, cisterna)], (await agua.AguaDoLoteAsync(fazenda, lote))!.Fontes);
        Assert.Equal([new FonteDoLote(null, cisterna)], (await agua.OutrasAguasAsync(fazenda))[lote]);
    }
}
