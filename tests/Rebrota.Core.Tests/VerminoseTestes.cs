using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Época de verme por regra (entrega 5): chuva do último mês, lote sem vermífugo recente, cabras e ovelhas à parte.</summary>
public class VerminoseTestes
{
    private static readonly ServicoVerminose Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 12, 20);
    private static readonly LoteParaVerme Cabras = new(Guid.NewGuid(), "Cabras do alto", CategoriaLote.Cabra);
    private static readonly LoteParaVerme Ovelhas = new(Guid.NewGuid(), "Ovelhas", CategoriaLote.Ovelha);
    private static readonly LoteParaVerme Vacas = new(Guid.NewGuid(), "Vacas paridas", CategoriaLote.Vaca);

    /// <summary>Três chuvas de 20 mm no último mês (60 mm que molharam) e garoa que não conta.</summary>
    private static readonly ChuvaDia[] Chovendo = [new(Hoje.AddDays(-25), 20), new(Hoje.AddDays(-12), 20), new(Hoje.AddDays(-3), 20), new(Hoje.AddDays(-2), 3)];

    private static EventoSaude Vermifugo(LoteParaVerme lote, DateOnly data, DateOnly? proxima = null) =>
        new(1, lote.Id, lote.Nome, TipoSaude.Vermifugo, data, "Vermífugo", null, null, null, null, proxima);

    [Fact]
    public void ChuvaRecente_SoAQueMolhouNoUltimoMes()
    {
        Assert.Equal(60, ServicoVerminose.ChuvaRecente([.. Chovendo, new(Hoje.AddDays(-31), 40)], Hoje));
    }

    [Fact]
    public void SemChuvaDeRisco_NenhumPonto() =>
        Assert.Empty(Servico.Pontos([Cabras, Vacas], [], [new(Hoje.AddDays(-5), 30)], Hoje));

    [Fact]
    public void CabrasEOvelhas_PontoMaisAlto_GadoOutro()
    {
        var pontos = Servico.Pontos([Cabras, Ovelhas, Vacas], [], Chovendo, Hoje);

        Assert.Equal(2, pontos.Count);
        var pequenos = pontos[0];
        Assert.Equal((RecursoAtencao.Saude, 2, "Cabras e ovelhas"), (pequenos.Recurso, pequenos.Gravidade, pequenos.Onde));
        Assert.Equal("Choveu 60 mm nos últimos 30 dias: com o pasto úmido e quente, o verme se espalha rápido. " +
            "Lotes sem vermífugo no último mês: Cabras do alto, Ovelhas.", pequenos.OQueVimos);
        Assert.Contains("pálpebra", pequenos.OQueConferir);
        Assert.Contains("veterinário", pequenos.OQueConferir);
        Assert.Equal((1, "Rebanho"), (pontos[1].Gravidade, pontos[1].Onde));
    }

    [Fact]
    public void LoteVermifugadoOuComDoseMarcada_FicaDeFora()
    {
        var eventos = new[]
        {
            Vermifugo(Cabras, Hoje.AddDays(-10)),
            // Vermifugou há 3 meses, mas a próxima dose já está marcada para daqui a 5 dias
            Vermifugo(Ovelhas, Hoje.AddDays(-90), Hoje.AddDays(5)),
            // Vermifugou há 2 meses: já não protege
            Vermifugo(Vacas, Hoje.AddDays(-60)),
        };

        Assert.Equal([Vacas], ServicoVerminose.SemProtecao([Cabras, Ovelhas, Vacas], eventos, Hoje));
        Assert.Equal("Rebanho", Assert.Single(Servico.Pontos([Cabras, Ovelhas, Vacas], eventos, Chovendo, Hoje)).Onde);
    }
}
