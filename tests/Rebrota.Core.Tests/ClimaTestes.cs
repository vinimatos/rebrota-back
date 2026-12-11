using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ClimaTestes
{
    private static readonly ContextoClimatico Contexto = new(Frases.Padrao);

    private static NotaClima Nota(long id, DateOnly inicio, DateOnly? fim, params string[] ufs) =>
        new(id, FenomenoClima.ElNino, $"Nota {id}", "NOAA, boletim de 12 de novembro de 2026.", inicio, fim, ufs);

    [Fact]
    public void Notas_SoAsQueValemNoPeriodoENaUf()
    {
        NotaClima[] notas = [Nota(1, new(2026, 11, 1), new(2027, 2, 28), "BA", "PE"), Nota(2, new(2023, 6, 1), new(2024, 4, 30)),
            Nota(3, new(2026, 10, 1), null, "RS")];

        var hoje = Contexto.Notas(notas, "ba", new(2026, 11, 17), new(2026, 11, 17));

        Assert.Equal([new NotaClimaNaTela("Nota 1", "Fonte: NOAA, boletim de 12 de novembro de 2026.")], hoje);
        Assert.Equal(["Nota 2"], Contexto.Notas(notas, "BA", new(2024, 1, 1), new(2024, 12, 31)).Select(n => n.Texto));
        Assert.Empty(Contexto.Notas(notas, "BA", new(2026, 10, 1), new(2026, 10, 31)));
    }

    [Fact]
    public void Notas_NoMaximoDuasAMaisNovaPrimeiro()
    {
        NotaClima[] notas = [Nota(1, new(2026, 1, 1), null), Nota(2, new(2026, 6, 1), null), Nota(3, new(2026, 3, 1), null)];

        Assert.Equal(["Nota 2", "Nota 3"], Contexto.Notas(notas, "BA", new(2026, 11, 17), new(2026, 11, 17)).Select(n => n.Texto));
    }

    [Fact]
    public void LerUfs_AceitaSeparadoresERecusaOQueNaoEUf()
    {
        Assert.Equal(["BA", "PE", "CE"], ContextoClimatico.LerUfs("ba, PE ce;ba"));
        Assert.Equal([], ContextoClimatico.LerUfs("  "));
        Assert.Null(ContextoClimatico.LerUfs("BA, Bahia"));
    }

    [Fact]
    public void Fenomeno_VaiParaOBancoComoOScriptGrava()
    {
        Assert.Equal("el_nino", FenomenoClima.ElNino.Banco());
        Assert.Equal("poeira_do_saara", FenomenoClima.PoeiraDoSaara.Banco());
        Assert.Equal(FenomenoClima.UmidadeDaAmazonia, ValoresBanco.DoBanco<FenomenoClima>("umidade_da_amazonia"));
    }
}
