using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class RepresaTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 17);
    private static readonly ConfiguracaoRepresa Configuracao = new();
    private static readonly ServicoRepresa Servico = new(Frases.Padrao, Configuracao, new ConfiguracaoGado());
    private static readonly Guid Id = Guid.NewGuid();

    /// <summary>Um ano de fotos: cheia (5.000 m²) no meio do ano e, nas últimas, o tamanho de agora.</summary>
    private static List<LeituraAgua> Historico(double agoraM2, int diasDaUltimaFoto = 5)
    {
        var lista = Enumerable.Range(0, 12).Select(i => new LeituraAgua(new DateOnly(2025, 6, 1).AddDays(20 * i), 5000, 100)).ToList();
        lista.AddRange([new(Hoje.AddDays(-diasDaUltimaFoto - 20), agoraM2, 95), new(Hoje.AddDays(-diasDaUltimaFoto - 10), agoraM2, 90),
            new(Hoje.AddDays(-diasDaUltimaFoto), agoraM2, 100)]);
        return lista;
    }

    private static readonly LoteBebendo Vacas = new(Guid.NewGuid(), "Vacas paridas", 40, 450);

    [Fact]
    public void Avaliar_DizAteQuandoDuraComFaixaEPedeAProfundidade()
    {
        var s = Servico.Avaliar(Id, "Represa 1", null, Historico(2500), [Vacas], Hoje);

        Assert.StartsWith("Se não chover, a água deve durar até ", s.FrasePrincipal);
        Assert.True(s.PedirProfundidade);
        Assert.Equal("Na foto de 12 de novembro, a água ocupava cerca de 50% do tamanho de quando a represa enche.", s.Linhas[0]);
        Assert.StartsWith("Pode ser entre ", s.Linhas[1]);
        Assert.EndsWith("a conta fica mais certa quando você informa a profundidade.", s.Linhas[1]);
        Assert.Contains("A conta considera 40 animais bebendo aqui (Vacas paridas).", s.Linhas);
        Assert.Contains(s.Linhas, l => l.StartsWith("Com metade desses animais, iria até ", StringComparison.Ordinal));
        Assert.Equal(40, s.Animais);
        Assert.NotNull(s.Fonte);
    }

    [Fact]
    public void Previsao_ComAProfundidadeAFaixaFicaMaisEstreita()
    {
        var semProfundidade = Servico.Previsao(5000, 2500, null, 2);
        var comProfundidade = Servico.Previsao(5000, 2500, 2.5, 2);

        Assert.True(semProfundidade.Tarde - semProfundidade.Cedo > comProfundidade.Tarde - comProfundidade.Cedo);
        Assert.True(comProfundidade.Cedo <= comProfundidade.Meio && comProfundidade.Meio <= comProfundidade.Tarde);
    }

    [Fact]
    public void Dias_MaisGadoAcabaAntesERepresaMaisFundaDuraMais()
    {
        var pouco = Servico.Dias(5000, 3000, 2.5, 6, 0.5)!.Value;
        var muito = Servico.Dias(5000, 3000, 2.5, 6, 5)!.Value;
        var funda = Servico.Dias(5000, 3000, 4, 6, 0.5)!.Value;

        Assert.True(muito < pouco);
        Assert.True(funda > pouco);
        // Sem perda e sem gado, não acaba
        Assert.Null(Servico.Dias(5000, 3000, 2.5, 0, 0));
    }

    [Fact]
    public void Dias_VolumeConfereComOFormatoDaBacia()
    {
        // Cheia com 5.000 m² e 2,7 m: volume = A·h/α = 5.000 m³. Só o gado bebendo 100 m³/dia, sem perda:
        // acaba quando a profundidade chega a 0,3 m, com (0,3/2,7)^2,7 do volume = cerca de 13 m³ sobrando
        var dias = Servico.Dias(5000, 5000, 2.7, 0, 100);

        Assert.Equal(50, dias);
    }

    [Fact]
    public void ConsumoM3Dia_PelaUaOuPorCabeca()
    {
        Assert.Equal(0.5, Servico.ConsumoM3Dia([new(Guid.NewGuid(), "A", 10, 450)]), 6);
        Assert.Equal(0.4, Servico.ConsumoM3Dia([new(Guid.NewGuid(), "B", 10, null)]), 6);
    }

    [Fact]
    public void Avaliar_AguaNaoIdentificadaSemAfirmarQueSecou()
    {
        var s = Servico.Avaliar(Id, "Represa 1", 2, Historico(0), [], Hoje);

        Assert.Equal(NivelAgua.Seca, s.Nivel);
        Assert.Equal("Água não identificada", s.Nivel.Nome());
        Assert.Equal("Não foi possível identificar água na foto do satélite de 12 de novembro.", s.FrasePrincipal);
        // A foto sem água não prova que secou: a incerteza vem sempre junto
        Assert.Equal([Frases.Padrao.Represas.SecaIncerteza], s.Linhas);
        Assert.Equal([Frases.Padrao.Represas.SecaIncerteza, "Os 40 animais marcados como bebendo aqui (Vacas paridas) podem precisar de água em outro lugar."],
            Servico.Avaliar(Id, "Represa 1", 2, Historico(0), [Vacas], Hoje).Linhas);
        Assert.DoesNotContain("seca", s.FrasePrincipal, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CompararComAnoPassado_MesmoMesDoAnoAnterior()
    {
        Assert.Equal("Em outubro de 2025, a água ocupava cerca de 80% do tamanho de cheia; em outubro de 2026, cerca de 45%.",
            Servico.CompararComAnoPassado([new(2025, 10, 81), new(2026, 9, 50), new(2026, 10, 44)]));
        // Sem o mesmo mês no ano anterior (nuvem), não compara
        Assert.Null(Servico.CompararComAnoPassado([new(2025, 9, 81), new(2026, 10, 44)]));
        Assert.Null(Servico.CompararComAnoPassado([]));
    }

    [Fact]
    public void Avaliar_SemFotoRecenteOuPoucasFotos()
    {
        Assert.Equal("Sem foto boa da represa desde 18 de setembro (nuvem). Assim que vier uma, a conta da água volta.",
            Servico.Avaliar(Id, "R", null, Historico(2500, diasDaUltimaFoto: 60), [], Hoje).FrasePrincipal);
        Assert.Equal("Ainda há poucas fotos boas desta represa para dizer como está a água.",
            Servico.Avaliar(Id, "R", null, [new(Hoje, 3000, 100)], [], Hoje).FrasePrincipal);
    }

    [Fact]
    public void Avaliar_FotoComNuvemNaoConta()
    {
        // A última foto (cheia, mas com 50% de nuvem) não entra: vale a mediana das três boas anteriores
        var leituras = Historico(1000);
        leituras.Add(new LeituraAgua(Hoje.AddDays(-1), 5000, 50));

        Assert.Contains("cerca de 20%", Servico.Avaliar(Id, "R", 2, leituras, [], Hoje).Linhas[0]);
    }

    [Fact]
    public void Avaliar_NivelPelaDataMaisCedo()
    {
        Assert.Equal(NivelAgua.Acabando, Servico.Avaliar(Id, "R", 1.5, Historico(600), [Vacas], Hoje).Nivel);
        Assert.Equal(NivelAgua.Boa, Servico.Avaliar(Id, "R", 6, Historico(5000), [], Hoje).Nivel);
        Assert.Equal("Nenhum lote está marcado como bebendo aqui: a conta é só do sol e do vento.",
            Servico.Avaliar(Id, "R", 6, Historico(5000), [], Hoje).Linhas[^1]);
    }

    [Theory]
    [InlineData(2026, 12, 5, "o começo de dezembro")]
    [InlineData(2026, 12, 15, "o meio de dezembro")]
    [InlineData(2027, 2, 28, "o fim de fevereiro de 2027")]
    public void Periodo_ComecoMeioOuFimDoMes(int ano, int mes, int dia, string esperado) =>
        Assert.Equal(esperado, Datas.Periodo(new DateOnly(ano, mes, dia), Hoje));
}
