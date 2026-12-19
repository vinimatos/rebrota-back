using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Capim seco a partir do corte de 1 m²: a conta, a média do dia, a validação e a confirmação antes de virar medida.</summary>
public sealed class CapimSecoDoCorteTestes
{
    private static readonly ServicoCapim Regra = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    private static readonly string[] Prefixos = ["Seco", "Erro", "Amostra"];
    private static readonly string[] Proibidos = [" MS", "matéria seca", "índice", "kg/ha", "g/m"];

    private static CorteCapim Corte(DateOnly data, decimal pesoKg, decimal? secoM2G = null, decimal? amostraVerdeG = null, decimal? amostraSecaG = null) =>
        new(1, data, pesoKg, null, false, secoM2G, amostraVerdeG, amostraSecaG);

    [Fact]
    public void MetroQuadradoSeco_160Gramas_Da1600KgPorHectare() =>
        Assert.Equal(1600m, ServicoCapim.KgSecoPorHectare(0.5m, 160m, null, null));

    [Fact]
    public void Amostra_400GramasVerdes_Amostra100E40_Da1600KgPorHectare() =>
        Assert.Equal(1600m, ServicoCapim.KgSecoPorHectare(0.4m, null, 100m, 40m));

    [Fact]
    public void SemPesoSeco_NaoConverte()
    {
        Assert.Null(ServicoCapim.KgSecoPorHectare(1.2m, null, null, null));
        Assert.Null(ServicoCapim.KgSecoPorHectare(1.2m, null, 100m, null));
        Assert.Null(ServicoCapim.SecoDoCorte([Corte(Hoje, 1.2m)], Hoje));
    }

    [Fact]
    public void PorTarefa_UsaOsMetrosDaTarefa() =>
        // 1.600 kg por hectare × 4.356 m² ÷ 10.000 m²
        Assert.Equal(697.0m, ServicoCapim.KgPorTarefa(1600m));

    [Fact]
    public void MesmoDia_MediaDosCortesComPesoSeco_ESemPesoSecoFicaDeFora()
    {
        var dia = Hoje.AddDays(-2);
        var seco = ServicoCapim.SecoDoCorte(
        [
            Corte(dia, 0.5m, secoM2G: 160m),                        // 1.600
            Corte(dia, 0.4m, amostraVerdeG: 100m, amostraSecaG: 50m), // 2.000
            Corte(dia, 0.9m),                                        // sem peso seco
            Corte(dia.AddDays(-5), 2m, secoM2G: 900m),               // outro dia, mais velho
        ], Hoje);
        Assert.NotNull(seco);
        Assert.Equal(dia, seco.Data);
        Assert.Equal(2, seco.Cortes);
        Assert.Equal(1800m, seco.KgPorHectare);
        Assert.Equal(784.1m, seco.KgPorTarefa);
        Assert.Equal(1, seco.SemPesoSeco);
    }

    [Fact]
    public void CorteVelho_NaoAparece() =>
        Assert.Null(ServicoCapim.SecoDoCorte([Corte(Hoje.AddDays(-(ServicoCapim.DiasDoCorteRecente + 1)), 0.5m, secoM2G: 160m)], Hoje));

    [Fact]
    public void Quadro_SoOfereceUsarQuandoNaoEhAMedida_ENemHaMedidaMaisNova()
    {
        var seco = ServicoCapim.SecoDoCorte([Corte(Hoje.AddDays(-1), 0.5m, secoM2G: 160m)], Hoje)!;

        var semMedida = Regra.Quadro(seco, null, Hoje);
        Assert.True(semMedida.PodeUsar);
        Assert.Contains(Frases.Padrao.Capim.SecoSemMedida, semMedida.Linhas);
        Assert.Contains(semMedida.Linhas, l => l.Contains("697 kg") && l.Contains("1.600 kg"));

        var aMao = Regra.Quadro(seco, new MedidaEmUso(Hoje.AddDays(-10), 500m, false), Hoje);
        Assert.True(aMao.PodeUsar);
        Assert.Contains(aMao.Linhas, l => l.Contains("à mão") && l.Contains("500 kg"));

        var jaEmUso = Regra.Quadro(seco, new MedidaEmUso(seco.Data, seco.KgPorTarefa, true, 1), Hoje);
        Assert.False(jaEmUso.PodeUsar);
        Assert.Equal(Frases.Padrao.Capim.SecoJaEmUso, jaEmUso.Situacao);

        var maisNova = Regra.Quadro(seco, new MedidaEmUso(Hoje, 500m, false), Hoje);
        Assert.False(maisNova.PodeUsar);
        Assert.Equal(Frases.Padrao.Capim.SecoMaisNova, maisNova.Situacao);
    }

    [Fact]
    public void Validacao_PesosMaioresQueZero_SecoNaoMaiorQueVerde_AmostraCompleta()
    {
        Assert.Empty(Regra.LerPesoSeco(0.4m, null, null, null).Erros);
        Assert.Empty(Regra.LerPesoSeco(0.4m, "160", null, null).Erros);
        Assert.Empty(Regra.LerPesoSeco(0.4m, "", "100", "40").Erros);
        Assert.Equal(new PesoSecoDoCorte(160.5m, null, null), Regra.LerPesoSeco(0.4m, "160,5", null, null).Peso);

        Assert.Equal(Frases.Padrao.Capim.ErroGramas, Regra.LerPesoSeco(0.4m, "0", null, null).Erros["SecoM2"]);
        Assert.Equal(Frases.Padrao.Capim.ErroGramas, Regra.LerPesoSeco(0.4m, "abc", null, null).Erros["SecoM2"]);
        Assert.Contains("400 gramas", Regra.LerPesoSeco(0.4m, "401", null, null).Erros["SecoM2"]);
        Assert.Equal(Frases.Padrao.Capim.ErroFaltaAmostraSeca, Regra.LerPesoSeco(0.4m, null, "100", null).Erros["AmostraSeca"]);
        Assert.Equal(Frases.Padrao.Capim.ErroFaltaAmostraVerde, Regra.LerPesoSeco(0.4m, null, null, "40").Erros["AmostraVerde"]);
        Assert.Equal(Frases.Padrao.Capim.ErroAmostraSecaMaior, Regra.LerPesoSeco(0.4m, null, "40", "100").Erros["AmostraSeca"]);
        Assert.Equal(Frases.Padrao.Capim.ErroGramas, Regra.LerPesoSeco(0.4m, null, "-5", "2").Erros["AmostraVerde"]);
        Assert.Equal(Frases.Padrao.Capim.ErroDuasFormas, Regra.LerPesoSeco(0.4m, "160", "100", "40").Erros["SecoM2"]);
    }

    [Fact]
    public void Frases_SemSiglaNemTermoTecnico()
    {
        var textos = Frases.Padrao.Capim;
        foreach (var texto in typeof(FrasesCapim).GetProperties().Where(p => Prefixos.Any(i => p.Name.StartsWith(i, StringComparison.Ordinal)))
                     .Select(p => (string)p.GetValue(textos)!))
        {
            Assert.False(string.IsNullOrWhiteSpace(texto));
            foreach (var proibido in Proibidos)
                Assert.DoesNotContain(proibido, texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Reservas_AvisaComoFoiCalculado_SemMudarAConta()
    {
        var tela = new ServicoTelaLotacao(Frases.Padrao);
        string Linha(TipoSuplemento tipo) => tela.Reserva(new ReservaNaConta(new ReservaParaAjuste(tipo, "Estoque", 1000m, 30m), 300m, 3));
        Assert.EndsWith("(calculado como silagem de sorgo)", Linha(TipoSuplemento.Silagem));
        Assert.EndsWith("(calculado como feno de capim-buffel)", Linha(TipoSuplemento.Feno));
        Assert.DoesNotContain("calculado como", Linha(TipoSuplemento.Palma));
        // A palma do campo: a linha diz quanto ainda está lá
        var doCampo = tela.Reserva(new ReservaNaConta(new ReservaParaAjuste(TipoSuplemento.Palma, "Estoque", 16000m, 11m, 15000m), 1760m, 12));
        Assert.EndsWith("(inclui 15.000 kg ainda no campo)", doCampo);
        // Sem o que o gado come por dia (lotes sem peso), a linha fica sem os dias, em vez de "menos de um dia a mais"
        var semGado = tela.Reserva(new ReservaNaConta(new ReservaParaAjuste(TipoSuplemento.Palma, "Palma", 16000m, 11m), 1760m, 0), comGado: false);
        Assert.Equal("Palma: 16.000 kg guardados", semGado);
    }
}

/// <summary>O capim seco do corte no banco: gravado opcional, as travas, e a medida do pasto só muda com a confirmação.</summary>
public sealed class CapimSecoDoCorteNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Dia = new(2026, 12, 1);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Pasto)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Dora', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Lagoa Seca', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var pasto = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, 'Manga', 'Manga', 'pasto', ST_GeomFromText(@wkt, 4674)) RETURNING id",
            new { fazenda, wkt = "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))" });
        return (usuario, fazenda, pasto);
    }

    [FatoComBanco]
    public async Task CorteSemPesoSeco_NaoMudaAMedidaDoPasto()
    {
        var (usuario, fazenda, pasto) = await CriarAsync();
        var lotacao = new RepositorioLotacao(banco.Fabrica);
        var capim = new RepositorioCapim(banco.Fabrica);
        Assert.True(await lotacao.RegistrarMedidaAsync(fazenda, pasto, Dia.AddDays(-5), 500m, null, usuario, Guid.NewGuid()));

        Assert.NotNull(await capim.RegistrarCorteAsync(pasto, Dia, 1.2m, null, null, usuario));
        var cortes = await capim.CortesAsync(pasto, 10);
        Assert.Null(cortes.Single().SecoM2G);
        Assert.Null(ServicoCapim.SecoDoCorte(cortes, Dia));

        var medida = (await lotacao.UltimasMedidasAsync(fazenda))[pasto];
        Assert.Equal(500m, medida.KgSecoPorTarefa);
        Assert.False(medida.DoCorte);
    }

    [FatoComBanco]
    public async Task CorteComPesoSeco_SoViraMedidaQuandoConfirmado_ComOrigemECortes()
    {
        var (usuario, fazenda, pasto) = await CriarAsync();
        var lotacao = new RepositorioLotacao(banco.Fabrica);
        var capim = new RepositorioCapim(banco.Fabrica);
        Assert.True(await lotacao.RegistrarMedidaAsync(fazenda, pasto, Dia.AddDays(-5), 500m, null, usuario, Guid.NewGuid()));

        await capim.RegistrarCorteAsync(pasto, Dia, 0.5m, null, null, usuario, pesoSeco: new PesoSecoDoCorte(160m, null, null));
        await capim.RegistrarCorteAsync(pasto, Dia, 0.4m, null, null, usuario, pesoSeco: new PesoSecoDoCorte(null, 100m, 40m));
        var seco = ServicoCapim.SecoDoCorte(await capim.CortesAsync(pasto, 10), Dia)!;
        Assert.Equal((2, 1600m, 697.0m), (seco.Cortes, seco.KgPorHectare, seco.KgPorTarefa));

        // Gravar o corte não muda a medida: continua a informada à mão
        Assert.Equal(500m, (await lotacao.UltimaMedidaAsync(pasto))!.KgSecoPorTarefa);

        var envio = Guid.NewGuid();
        Assert.True(await lotacao.RegistrarMedidaDoCorteAsync(fazenda, pasto, seco.Data, seco.KgPorTarefa, seco.Cortes, usuario, envio));
        Assert.False(await lotacao.RegistrarMedidaDoCorteAsync(fazenda, pasto, seco.Data, seco.KgPorTarefa, seco.Cortes, usuario, envio));
        var medida = (await lotacao.UltimasMedidasAsync(fazenda))[pasto];
        Assert.Equal((697.0m, Dia, true, (int?)2), (medida.KgSecoPorTarefa, medida.Data, medida.DoCorte, medida.Cortes));

        // A medida à mão continua funcionando: a mais nova vale
        Assert.True(await lotacao.RegistrarMedidaAsync(fazenda, pasto, Dia.AddDays(2), 650m, null, usuario, Guid.NewGuid()));
        var aMao = (await lotacao.UltimasMedidasAsync(fazenda))[pasto];
        Assert.Equal((650m, false, (int?)null), (aMao.KgSecoPorTarefa, aMao.DoCorte, aMao.Cortes));
    }

    [FatoComBanco]
    public async Task Banco_RecusaPesoSecoInvalido()
    {
        var (usuario, _, pasto) = await CriarAsync();
        var capim = new RepositorioCapim(banco.Fabrica);
        // seco maior que o verde, amostra sem a seca, amostra seca maior que a verde, as duas formas, zero
        foreach (var peso in new[]
                 {
                     new PesoSecoDoCorte(600m, null, null), new PesoSecoDoCorte(null, 100m, null), new PesoSecoDoCorte(null, 40m, 100m),
                     new PesoSecoDoCorte(160m, 100m, 40m), new PesoSecoDoCorte(0m, null, null),
                 })
            await Assert.ThrowsAsync<PostgresException>(() => capim.RegistrarCorteAsync(pasto, Dia, 0.5m, null, null, usuario, pesoSeco: peso));
        Assert.Empty(await capim.CortesAsync(pasto, 10));
    }
}
