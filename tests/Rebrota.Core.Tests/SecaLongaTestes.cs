using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Seca longa: a conta da Autonomia contra secas de 3 meses a 2 anos (no sertão já teve seca de um ano e mais).</summary>
public class SecaLongaTestes
{
    private static readonly ServicoSecaLonga Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 11, 22);

    private static FonteDaFazenda Fonte(TipoFonte tipo, int? de, int? ate, bool naoAcaba = false, string? semDado = null) =>
        new(tipo, tipo == TipoFonte.Agua ? "Represa" : "Silagem", OrigemDado.Estimativa, null, null,
            de is { } d ? Hoje.AddDays(d) : null, ate is { } a ? Hoje.AddDays(a) : null, naoAcaba, semDado, null, "");

    private static AutonomiaDaFazenda Autonomia(FonteDaFazenda? comida, FonteDaFazenda? agua) => new(comida, agua, [], [], []);

    [Fact]
    public void Chega_PelaDataMaisCedo_NoLimiteDentroDaFaixa_NaoChegaDepoisDela()
    {
        var silagem = Fonte(TipoFonte.Comida, 150, 200);

        Assert.Equal(Chegada.Chega, ServicoSecaLonga.Chega(silagem, Hoje.AddDays(90)));
        Assert.Equal(Chegada.NoLimite, ServicoSecaLonga.Chega(silagem, Hoje.AddDays(180)));
        Assert.Equal(Chegada.NaoChega, ServicoSecaLonga.Chega(silagem, Hoje.AddDays(365)));
    }

    [Fact]
    public void PocoEContaAlemDeDoisAnos_Chegam_SemLancamento_NaoTemConta()
    {
        var fim = Hoje.AddDays(730);

        Assert.Equal(Chegada.Chega, ServicoSecaLonga.Chega(Fonte(TipoFonte.Agua, null, null, naoAcaba: true), fim));
        Assert.Equal(Chegada.Chega, ServicoSecaLonga.Chega(Fonte(TipoFonte.Agua, null, null), fim));
        Assert.Equal(Chegada.SemDado, ServicoSecaLonga.Chega(null, fim));
        Assert.Equal(Chegada.SemDado, ServicoSecaLonga.Chega(Fonte(TipoFonte.Comida, null, null, semDado: "falta o estoque"), fim));
    }

    [Fact]
    public void Testar_DeTresMesesADoisAnos()
    {
        var testes = Servico.Testar(Autonomia(Fonte(TipoFonte.Comida, 150, 200), Fonte(TipoFonte.Agua, 400, 500)), Hoje);

        Assert.Equal([90, 180, 365, 730], testes.Select(t => t.Duracao.Dias));
        Assert.Equal([Chegada.Chega, Chegada.NoLimite, Chegada.NaoChega, Chegada.NaoChega], testes.Select(t => t.Comida));
        Assert.Equal([Chegada.Chega, Chegada.Chega, Chegada.Chega, Chegada.NaoChega], testes.Select(t => t.Agua));
        Assert.Equal(new DateOnly(2027, 11, 22), testes[2].Ate);
    }

    [Fact]
    public void SemContaDeNada_NaoHaTeste()
    {
        Assert.Empty(Servico.Testar(Autonomia(null, null), Hoje));
        Assert.Null(Servico.ResumoDoCartao(Autonomia(null, null), Hoje));
    }

    [Fact]
    public void ResumoDoCartao_UmAnoComoASecaDe2012()
    {
        var resumo = Servico.ResumoDoCartao(Autonomia(Fonte(TipoFonte.Comida, 150, 200), null), Hoje);

        Assert.Equal("Numa seca de 1 ano, como a seca de 2012: comida não chega; água sem conta.", resumo);
    }

    [Fact]
    public void AsDuracoesDasFrases_SaoAsDoSimulador_EVaoAteOndeVaiAConta()
    {
        Assert.Equal(ServicoSimulador.Horizontes, Servico.Duracoes.Select(d => d.Dias));
        Assert.All(ServicoSecaLonga.DoTeste, d => Assert.Contains(d, ServicoSimulador.Horizontes));
        Assert.Equal(ServicoRepresa.DiasMaximos, ServicoSimulador.Horizontes.Max());
        Assert.All(Servico.Duracoes, d => Assert.False(string.IsNullOrWhiteSpace(d.Lembra)));
        Assert.NotEmpty(Servico.Historia);
    }
}
