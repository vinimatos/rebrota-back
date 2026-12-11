using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;
using static Rebrota.Core.Tests.Montagem;

namespace Rebrota.Core.Tests;

public class LeituraDoPastoServiceTestes
{
    private readonly LeituraDoPastoService _servico = new();

    // Faixa de novembro em volta de 0,30: menor 0,27, p25 0,285, p75 0,315, maior 0,33
    private static readonly List<FaixaMes> Faixas = AnoInteiro(0.30);

    private SituacaoArea Avaliar(params LeituraPonto[] leituras) => _servico.Avaliar(AreaAberta, leituras, Faixas, Hoje);

    [Theory]
    [InlineData(0.35, Selo.Bom, "O pasto está mais verde do que em qualquer novembro desde 2019.")]
    [InlineData(0.32, Selo.Bom, "O pasto está mais verde que o normal para novembro. Nesta época, só em 2024 ele estava mais verde.")]
    [InlineData(0.30, Selo.Normal, "O pasto está dentro do normal para novembro.")]
    [InlineData(0.28, Selo.Atencao, "O pasto está mais seco que o normal para novembro. Nesta época, só em 2019 ele estava mais seco.")]
    [InlineData(0.20, Selo.Critico, "O pasto está mais seco do que em qualquer novembro desde 2019.")]
    public void Situacao_PelaFaixaDoMes(double verde, Selo selo, string frase)
    {
        var situacao = Avaliar(L(2026, 11, 1, 0.30), L(2026, 11, 8, verde));

        Assert.Equal(selo, situacao.Selo);
        Assert.Equal(frase, situacao.FrasePrincipal);
    }

    [Fact]
    public void Posicao_VariosAnosMaisSecos()
    {
        // Faixa larga: 0,20 0,22 0,24 0,30 0,36 0,38 0,40 → p25 0,23; 0,225 fica abaixo dele com 2 anos mais secos
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double>
            {
                [2019] = 0.20, [2020] = 0.22, [2021] = 0.24, [2022] = 0.30, [2023] = 0.36, [2024] = 0.38, [2025] = 0.40,
            }),
        };

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 11, 2, 0.3), L(2026, 11, 8, 0.225)], faixas, Hoje);

        Assert.Equal("O pasto está mais seco que o normal para novembro. Nesta época, só 2 dos últimos 7 anos estavam mais secos.", situacao.FrasePrincipal);
        Assert.Equal(2, situacao.PosicaoEntreAnos);
    }

    [Theory]
    [InlineData(Selo.Bom, "Melhor que o normal")]
    [InlineData(Selo.Normal, "Normal para a época")]
    [InlineData(Selo.Atencao, "Mais seco que o normal")]
    [InlineData(Selo.Critico, "Muito mais seco que o normal")]
    [InlineData(Selo.SemDados, "Sem foto recente")]
    public void Selo_EmPalavrasDeCampo(Selo selo, string texto) => Assert.Equal(texto, selo.Nome());

    [Theory]
    [InlineData(0.35, Selo.Bom)]
    [InlineData(0.32, Selo.Bom)]
    public void MaisVerdeQueONormal_SeloMelhorQueONormal(double verde, Selo selo)
    {
        var situacao = Avaliar(L(2026, 11, 1, 0.30), L(2026, 11, 8, verde));

        Assert.Equal(selo, situacao.Selo);
        Assert.Equal("Melhor que o normal", situacao.Selo.Nome());
    }

    [Fact]
    public void FotoDe11a30Dias_AindaTemSeloEADataNaoVaiProCartao()
    {
        var situacao = Avaliar(L(2026, 10, 10, 0.30), L(2026, 10, 21, 0.30));

        Assert.Equal(Selo.Normal, situacao.Selo);
        Assert.Equal("O pasto está dentro do normal para outubro.", situacao.FrasePrincipal);
        Assert.DoesNotContain(situacao.Frases, f => f.Contains("outubro", StringComparison.Ordinal) || f.Contains("Foto", StringComparison.Ordinal));
    }

    [Fact]
    public void SemFotoBoaHaMaisDeUmMes_SemSelo()
    {
        var situacao = Avaliar(L(2026, 10, 14, 0.30), L(2026, 11, 10, 0.9, valida: false));

        Assert.Equal(Selo.SemDados, situacao.Selo);
        Assert.Equal("Sem foto boa do satélite há mais de um mês.", situacao.FrasePrincipal);
        Assert.Equal(new DateOnly(2026, 10, 14), situacao.DataUltimaFoto);
    }

    [Fact]
    public void NuncaTeveFotoBoa()
    {
        var situacao = Avaliar();

        Assert.Equal(Selo.SemDados, situacao.Selo);
        Assert.Equal("Ainda não temos foto boa do satélite desta área.", situacao.FrasePrincipal);
    }

    [Fact]
    public void MenosDeQuatroAnosNoMes_NaoCompara()
    {
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double> { [2023] = 0.3, [2024] = 0.31, [2025] = 0.29 }),
        };

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 11, 2, 0.1), L(2026, 11, 8, 0.1)], faixas, Hoje);

        Assert.Equal(Selo.SemDados, situacao.Selo);
        Assert.Equal("Ainda não temos anos suficientes para comparar este mês.", situacao.FrasePrincipal);
        Assert.Null(situacao.Regua);
        Assert.Empty(situacao.Frases);
        Assert.Equal(new DateOnly(2026, 11, 8), situacao.DataUltimaFoto);
    }

    [Fact]
    public void SoUmaFotoNoMes_AcaoPedeParaConferirNoCampo()
    {
        var normal = Avaliar(L(2026, 10, 25, 0.30), L(2026, 11, 8, 0.30));
        var rapado = Avaliar(L(2026, 10, 25, 0.30), L(2026, 11, 8, 0.28, 0.05));

        Assert.Equal("Saiu só uma foto boa do satélite no mês: vale ver de perto.", normal.Acao);
        Assert.Equal("Confira se o pasto está rapado e quanto gado está nele. Saiu só uma foto boa do satélite no mês: vale ver de perto.", rapado.Acao);
        // No resumo da fazenda a ação vai sem o "Confira no campo."
        Assert.Equal("confira se o pasto da Área aberta está rapado e quanto gado está nele.", rapado.AcaoNoResumo);
    }

    [Theory]
    [InlineData(0.30, 0.12, "Tem pasto verde e reserva de capim seco.")]
    [InlineData(0.20, 0.12, "O verde caiu, mas o capim seco em pé está como de costume. É comida para atravessar a seca.")]
    [InlineData(0.20, 0.05, "Tem pouco capim em pé e mais chão aparecendo.")]
    [InlineData(0.30, 0.05, "Pasto verde, mas baixo. Pode ser rebrota depois de chuva.")]
    public void Significado_CruzaOVerdeComOCapimSecoEmPe(double verde, double capim, string frase)
    {
        var situacao = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, verde, capim));

        Assert.Equal(frase, situacao.Significado);
    }

    [Fact]
    public void Significado_NaoValeParaCaatinga()
    {
        var situacao = _servico.Avaliar(Caatinga, [L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.30, 0.01)], Faixas, Hoje);

        Assert.Null(situacao.Significado);
        Assert.DoesNotContain(situacao.Frases, f => f.Contains("capim", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    // Abaixo/muito abaixo com pouco capim seco em pé: pasto rapado
    [InlineData(0.28, 0.05, "Confira se o pasto está rapado e quanto gado está nele.")]
    [InlineData(0.20, 0.05, "Confira se o pasto está rapado e quanto gado está nele.")]
    // Abaixo com capim seco no normal
    [InlineData(0.28, 0.12, "Ainda tem capim seco em pé. Fique de olho no ritmo de consumo.")]
    [InlineData(0.20, 0.12, "Ainda tem capim seco em pé. Fique de olho no ritmo de consumo.")]
    // Normal ou acima: sem ação
    [InlineData(0.30, 0.12, null)]
    [InlineData(0.30, 0.05, null)]
    [InlineData(0.32, 0.12, null)]
    [InlineData(0.35, 0.05, null)]
    public void Acao_PelaSituacaoEPeloCapimSeco(double verde, double capim, string? acao)
    {
        var situacao = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, verde, capim));

        Assert.Equal(acao, situacao.Acao);
    }

    [Fact]
    public void Acao_CaatingaComMenosFolha()
    {
        var seca = _servico.Avaliar(Caatinga, [L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.28)], Faixas, Hoje);
        var normal = _servico.Avaliar(Caatinga, [L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.30)], Faixas, Hoje);

        Assert.Equal("Fique de olho: a reserva de folha para a seca está menor este ano.", seca.Acao);
        Assert.Equal("fique de olho na Caatinga: a reserva de folha para a seca está menor este ano.", seca.AcaoNoResumo);
        Assert.Null(normal.Acao);
    }

    [Fact]
    public void Acao_PastoSecoSemDadoDoCapimSeco()
    {
        var soVerde = Faixas.Where(f => f.Indice == Indice.Ndvi).ToList();

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.28)], soVerde, Hoje);

        Assert.Null(situacao.Significado);
        Assert.Equal("Passe no pasto e veja quanto capim ainda tem.", situacao.Acao);
    }

    [Theory]
    // Novembro de 2025 na faixa de teste: 0,28
    [InlineData(0.29, "No ano passado, nesta época, o pasto estava parecido.")]
    [InlineData(0.305, "No ano passado, nesta época, o pasto estava parecido.")]
    [InlineData(0.24, "No ano passado, nesta época, o pasto estava um pouco melhor.")]
    [InlineData(0.18, "No ano passado, nesta época, o pasto estava bem melhor.")]
    [InlineData(0.33, "No ano passado, nesta época, o pasto estava um pouco pior.")]
    [InlineData(0.40, "No ano passado, nesta época, o pasto estava bem pior.")]
    public void AnoPassado_ComparaComOMesmoMes(double verde, string frase)
    {
        var situacao = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, verde));

        Assert.Equal(frase, situacao.AnoPassado);
    }

    [Fact]
    public void AnoPassado_SemDadoDoAnoPassadoNoMes_NaoAparece()
    {
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double> { [2019] = 0.30, [2020] = 0.28, [2021] = 0.33, [2022] = 0.26, [2023] = 0.24 }),
        };

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.30)], faixas, Hoje);

        Assert.Null(situacao.AnoPassado);
    }

    [Fact]
    public void Frases_NaOrdemFixaDoCartao()
    {
        var faixas = AnoInteiro(0.40);
        var leituras = new[]
        {
            L(2026, 8, 10, 0.40), L(2026, 9, 10, 0.30), L(2026, 9, 24, 0.40), L(2026, 10, 10, 0.30),
            L(2026, 11, 2, 0.25, 0.05), L(2026, 11, 8, 0.25, 0.05),
        };

        var situacao = _servico.Avaliar(AreaAberta, leituras, faixas, Hoje);

        Assert.Equal(
            [
                "Secou cedo este ano: desde setembro está abaixo do normal.",
                "No ano passado, nesta época, o pasto estava bem melhor.",
                "Está secando mais rápido que o normal.",
                "Tem pouco capim em pé e mais chão aparecendo.",
                "Confira se o pasto está rapado e quanto gado está nele.",
            ],
            situacao.Frases);
    }

    [Fact]
    public void DesdeQuando_AtravessaOAnoEPulaMesSemFoto()
    {
        var faixas = AnoInteiro(0.40);
        var leituras = new[]
        {
            L(2025, 11, 10, 0.40), // normal: começo da sequência é dezembro
            L(2025, 12, 10, 0.30),
            // janeiro sem foto boa (nublado) não quebra a sequência
            L(2026, 2, 10, 0.30), L(2026, 3, 10, 0.30), L(2026, 4, 10, 0.30), L(2026, 5, 10, 0.30),
            L(2026, 6, 10, 0.30), L(2026, 7, 10, 0.30), L(2026, 8, 10, 0.30), L(2026, 9, 10, 0.30),
            L(2026, 10, 10, 0.30), L(2026, 11, 1, 0.30), L(2026, 11, 8, 0.30),
        };

        var situacao = _servico.Avaliar(AreaAberta, leituras, faixas, Hoje);

        Assert.Equal("Secou cedo este ano: desde dezembro de 2025 está abaixo do normal.", situacao.DesdeQuando);
    }

    [Fact]
    public void DesdeQuando_SoNoMesAtual_NaoAparece()
    {
        var situacao = Avaliar(L(2026, 10, 10, 0.30), L(2026, 11, 2, 0.20), L(2026, 11, 8, 0.20));

        Assert.Null(situacao.DesdeQuando);
        Assert.DoesNotContain(situacao.Frases, f => f.Contains("desde", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.40, 0.30, "Está secando mais rápido que o normal.")]
    [InlineData(0.30, 0.38, "Começou a verdejar.")]
    // No ritmo de sempre, ou secando mais devagar: nenhuma frase de ritmo
    [InlineData(0.34, 0.30, null)]
    [InlineData(0.36, 0.35, null)]
    public void Ritmo_SoQuandoFogeDoNormal(double antes, double agora, string? frase)
    {
        // Ano comum caindo 0,04 de 24/set a 8/nov (de 0,34 para 0,30)
        var faixas = new List<FaixaMes>
        {
            FaixaEmVolta(Indice.Ndvi, 9, 0.35), FaixaEmVolta(Indice.Ndvi, 10, 0.33), FaixaEmVolta(Indice.Ndvi, 11, 0.30),
        };

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 9, 24, antes), L(2026, 11, 2, agora), L(2026, 11, 8, agora)], faixas, Hoje);

        Assert.Equal(frase, situacao.Ritmo);
        Assert.DoesNotContain(situacao.Frases, f => f.Contains("ritmo de sempre", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ritmo_SemFotoPerto_De45DiasAtras_NaoAparece()
    {
        var situacao = Avaliar(L(2026, 8, 1, 0.5), L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.30));

        Assert.Null(situacao.Ritmo);
    }

    [Fact]
    public void FotoDuplicadaNoMesmoDia_ContaUmaVez()
    {
        var situacao = Avaliar(L(2026, 11, 8, 0.30), L(2026, 11, 8, 0.30));

        Assert.Equal("Saiu só uma foto boa do satélite no mês: vale ver de perto.", situacao.Acao);
    }

    [Fact]
    public void Represa_FicaParaDepois()
    {
        var represa = new AreaParaLeitura(Guid.NewGuid(), "Represa", TipoArea.Represa, 2m);

        var situacao = _servico.Avaliar(represa, [L(2026, 11, 8, 0.1)], Faixas, Hoje);

        Assert.Equal(Selo.SemDados, situacao.Selo);
        Assert.Equal("A água desta represa fica na tela Água.", situacao.FrasePrincipal);
    }

    [Fact]
    public void Regua_AnosAnterioresFaixaNormalEAnoAtual()
    {
        // Novembro: 2019 0,27 · 2020 0,29 · 2021 0,30 · 2022 0,31 · 2023 0,32 · 2024 0,33 · 2025 0,28
        var meio = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.30)).Regua!;
        var topo = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.39)).Regua!;
        var fundo = Avaliar(L(2026, 11, 2, 0.30), L(2026, 11, 8, 0.15)).Regua!;

        Assert.Equal(2026, meio.AnoAtual);
        Assert.Equal(0.5, meio.PosicaoAtual, 3);
        Assert.Equal([2019, 2020, 2021, 2022, 2023, 2024, 2025], meio.Anos.Select(a => a.Ano));
        Assert.Equal(0, meio.Anos[0].Posicao, 3);
        Assert.Equal(1, meio.Anos[5].Posicao, 3);
        // p25 0,285 e p75 0,315 numa escala de 0,27 a 0,33
        Assert.Equal(0.25, meio.InicioNormal, 3);
        Assert.Equal(0.75, meio.FimNormal, 3);
        Assert.Equal("normal para novembro", meio.RotuloNormal);
        Assert.Equal("2026 está mais verde que 3 dos 7 anos anteriores em novembro.", meio.TextoAlternativo);

        // O ano atual entra na escala: na ponta verde ou na ponta seca
        Assert.Equal(1, topo.PosicaoAtual);
        Assert.Equal("2026 está mais verde que todos os 7 anos anteriores em novembro.", topo.TextoAlternativo);
        Assert.Equal(0, fundo.PosicaoAtual);
        Assert.Equal("2026 está mais seco que todos os 7 anos anteriores em novembro.", fundo.TextoAlternativo);
    }

    [Fact]
    public void Regua_SemAnosSuficientes_NaoAparece()
    {
        var faixas = new List<FaixaMes>
        {
            Faixa(Indice.Ndvi, 11, new Dictionary<int, double> { [2023] = 0.3, [2024] = 0.31, [2025] = 0.29 }),
        };

        var situacao = _servico.Avaliar(AreaAberta, [L(2026, 11, 2, 0.3), L(2026, 11, 8, 0.3)], faixas, Hoje);

        Assert.Null(situacao.Regua);
    }

    [Fact]
    public void Frases_TodasPreenchidasNoArquivo()
    {
        var frases = Frases.Padrao;
        var textos = new[] { frases.DoTipo(TipoArea.Pasto), frases.DoTipo(TipoArea.Caatinga) }
            .SelectMany(t => new[]
            {
                t.Situacao.MuitoAcima, t.Situacao.Acima, t.Situacao.Normal, t.Situacao.Abaixo, t.Situacao.MuitoAbaixo,
                t.Posicao.MaisSecoUmAno, t.Posicao.MaisSecoVariosAnos, t.Posicao.MaisVerdeUmAno, t.Posicao.MaisVerdeVariosAnos,
                t.DesdeQuando, t.AnoPassado.Parecido, t.AnoPassado.UmPoucoMelhor, t.AnoPassado.BemMelhor,
                t.AnoPassado.UmPoucoPior, t.AnoPassado.BemPior,
            })
            .Concat([
                frases.CapimSeco.VerdeComReserva, frases.CapimSeco.SecoComReserva, frases.CapimSeco.Rapado, frases.CapimSeco.Rebrota,
                frases.Ritmo.SecandoRapido, frases.Ritmo.Verdejando,
                frases.Acao.Rapado.Cartao, frases.Acao.Rapado.Resumo, frases.Acao.SecoComReserva.Cartao, frases.Acao.SecoComReserva.Resumo,
                frases.Acao.SecoSemCapim.Cartao, frases.Acao.SecoSemCapim.Resumo, frases.Acao.CaatingaSeca.Cartao,
                frases.Acao.CaatingaSeca.Resumo, frases.Acao.ConfiraNoCampo,
                frases.Resumo.MaisSeca, frases.Resumo.Normal, frases.Resumo.MaisVerde, frases.Resumo.Acao,
                frases.Foto.Topo, frases.Foto.Hoje, frases.Foto.Ontem, frases.Foto.HaDias, frases.Foto.OutraFoto,
                frases.Regua.Normal, frases.Regua.MaisSecoQueTodos, frases.Regua.MaisVerdeQueTodos, frases.Regua.Entre,
                frases.Confianca.SemFotoRecente, frases.Confianca.SemFoto, frases.Confianca.PoucosAnos, frases.Represa,
            ]);

        Assert.All(textos, t => Assert.False(string.IsNullOrWhiteSpace(t)));
    }

    [Theory]
    [InlineData("NDVI")]
    [InlineData("NDTI")]
    [InlineData("p25")]
    [InlineData("p75")]
    [InlineData("mediana")]
    [InlineData("pixel")]
    [InlineData("Sentinel")]
    [InlineData("índice")]
    public void Frases_SemSiglaNemTermoTecnico(string termo)
    {
        using var arquivo = typeof(Frases).Assembly.GetManifestResourceStream("Rebrota.Core.Textos.frases.pt-BR.json")!;
        var texto = new StreamReader(arquivo).ReadToEnd();
        // O comentário do arquivo é para quem edita; as frases são o resto
        var frases = texto[texto.IndexOf("\"tipos\"", StringComparison.Ordinal)..];

        Assert.DoesNotContain(termo, frases, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(3, 0.33)]
    [InlineData(15, 0.33)]
    [InlineData(30, 0.32)]
    public void MedianaNaData_LigaOsMeiosDeMes(int dia, double esperado)
    {
        var faixas = LeituraDoPastoService.PorMes([FaixaEmVolta(Indice.Ndvi, 10, 0.33), FaixaEmVolta(Indice.Ndvi, 11, 0.31),
            FaixaEmVolta(Indice.Ndvi, 9, 0.33)], Indice.Ndvi);

        var valor = LeituraDoPastoService.MedianaNaData(faixas, new DateOnly(2026, 10, dia));

        Assert.Equal(esperado, valor!.Value, 2);
    }
}
