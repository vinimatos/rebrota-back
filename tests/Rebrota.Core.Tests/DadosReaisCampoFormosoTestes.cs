using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Os arquivos de verdade que o analisar_fazenda.py gerou para a Campo Formoso (2018 a 8/11/2026),
/// passando pelo mesmo caminho da importação: leitura do CSV, plano, faixa normal e frases.
/// </summary>
public class DadosReaisCampoFormosoTestes
{
    private static readonly Guid Aberta = Guid.NewGuid();
    private static readonly Guid Caatinga = Guid.NewGuid();
    private static readonly DateOnly Hoje = new(2026, 11, 15);

    private static FileStream Abrir(string nome) => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Dados", nome));

    private static readonly IReadOnlyList<LinhaCena> Cenas = ResultadoDoScript.Ler(Abrir("serie_cenas.csv"));

    [Fact]
    public void Arquivos_ReconhecidosPeloCabecalho()
    {
        using var cenas = new StreamReader(Abrir("serie_cenas.csv"));
        using var mensal = new StreamReader(Abrir("serie_mensal.csv"));

        Assert.Equal(ArquivoDoScript.SerieCenas, ResultadoDoScript.Identificar(cenas.ReadLine()));
        Assert.Equal(ArquivoDoScript.SerieMensal, ResultadoDoScript.Identificar(mensal.ReadLine()));
        Assert.Equal(ArquivoDoScript.Desconhecido, ResultadoDoScript.Identificar("<?xml version=\"1.0\"?>"));
    }

    [Fact]
    public void MedianasMensais_BatemComOSerieMensalDoScript()
    {
        var conferencia = ResultadoDoScript.Conferir(Cenas, ResultadoDoScript.LerMensal(Abrir("serie_mensal.csv")));

        Assert.Empty(conferencia.Divergencias);
        Assert.Equal(218, conferencia.MesesConferidos);
        // Meses em que o script escolheu ao acaso entre as versões _0 e _1 da mesma cena, ambas 100% limpas
        Assert.InRange(conferencia.MesesComEmpate, 1, 218);
    }

    [Fact]
    public void Conferencia_AcusaArquivoDeOutraRodada()
    {
        var mensal = ResultadoDoScript.LerMensal(Abrir("serie_mensal.csv"))
            .Select(l => l.Zona == "caatinga" && l.Ano == 2025 && l.Mes == 11 ? l with { Ndvi = 0.9 } : l);

        var conferencia = ResultadoDoScript.Conferir(Cenas, mensal);

        Assert.Equal(["caatinga 11/2025: NDVI 0.4050 nas cenas e 0.9000 no mensal"], conferencia.Divergencias);
    }

    [Fact]
    public void Plano_TresZonasEDuasAreas()
    {
        var plano = ResultadoDoScript.Planejar(Cenas, [(Aberta, "Área aberta"), (Caatinga, "Caatinga")]);

        Assert.Equal(1302, Cenas.Count);
        Assert.Equal(434, plano.ZonasIgnoradas["fazenda"]);
        Assert.Empty(plano.CenasRecusadas);
        // Cenas sem nenhum pixel limpo (pandas grava NaN) não viram leitura
        Assert.Equal(868, plano.Leituras.Count + plano.LinhasSemPixelLimpo);
    }

    [Fact]
    public void Frases_ReproduzemOExemploDaEspecificacao()
    {
        var plano = ResultadoDoScript.Planejar(Cenas, [(Aberta, "Área aberta"), (Caatinga, "Caatinga")]);
        var servico = new LeituraDoPastoService();

        var aberta = Avaliar(servico, plano, new AreaParaLeitura(Aberta, "Área aberta", TipoArea.Pasto, 291.2m));
        var caatinga = Avaliar(servico, plano, new AreaParaLeitura(Caatinga, "Caatinga", TipoArea.Caatinga, 38.5m));

        Assert.Equal(Selo.Critico, aberta.Selo);
        Assert.Equal("O pasto está mais seco do que em qualquer novembro desde 2019.", aberta.FrasePrincipal);
        Assert.Equal("Secou cedo este ano: desde agosto está abaixo do normal.", aberta.DesdeQuando);
        Assert.Equal("No ano passado, nesta época, o pasto estava um pouco melhor.", aberta.AnoPassado);
        Assert.Equal("Tem pouco capim em pé e mais chão aparecendo.", aberta.Significado);
        // Novembro tem uma foto boa só: a ação termina pedindo para conferir no campo
        Assert.Equal("Confira se o pasto está rapado e quanto gado está nele. Saiu só uma foto boa do satélite no mês: vale ver de perto.", aberta.Acao);
        Assert.NotNull(aberta.Regua);

        Assert.Equal(Selo.Atencao, caatinga.Selo);
        Assert.Equal("A caatinga perdeu folha mais cedo que o normal. Nesta época, só em 2023 ela estava mais seca.", caatinga.FrasePrincipal);
        Assert.Equal("Desde setembro está abaixo do normal.", caatinga.DesdeQuando);
        Assert.Null(caatinga.Ritmo);
        Assert.Equal("Fique de olho: a reserva de folha para a seca está menor este ano. Saiu só uma foto boa do satélite no mês: vale ver de perto.", caatinga.Acao);

        // Resumo do topo, com a área aberta renomeada pelo produtor
        var manga = aberta with { Nome = "Manga de baixo" };
        manga = manga with { AcaoNoResumo = aberta.AcaoNoResumo!.Replace("Área aberta", "Manga de baixo", StringComparison.Ordinal) };
        var resumo = servico.Resumir([manga, caatinga], Hoje);
        Assert.Equal("A fazenda está mais seca que o normal para novembro.", resumo.Frase);
        Assert.Equal("Esta semana: confira se o pasto da Manga de baixo está rapado e quanto gado está nele.", resumo.Acao);
        Assert.Equal("Foto do satélite de 8 de novembro (há 7 dias)", resumo.FraseFoto);
        Assert.Empty(resumo.AvisoFoto);
    }

    // Como o banco entrega à regra: leituras válidas, uma por dia (a de mais área limpa), e a faixa dos anos anteriores
    private static SituacaoArea Avaliar(LeituraDoPastoService servico, PlanoImportacao plano, AreaParaLeitura area)
    {
        var datas = plano.Imagens.ToDictionary(i => i.Cena, i => i.Data);
        var validas = plano.Leituras
            .Where(l => l.AreaId == area.Id && l.Valida)
            .GroupBy(l => datas[l.Cena])
            .Select(g => g.OrderByDescending(l => l.PctLimpa).ThenBy(l => l.Cena, StringComparer.Ordinal).First())
            .Select(l => new LeituraDoDia(datas[l.Cena], l.Ndvi, l.Ndti))
            .ToList();
        var faixas = CalculoFaixaNormal.Calcular(validas, Hoje.Year);
        return servico.Avaliar(area, validas.Select(l => new LeituraPonto(l.Data, l.Ndvi, l.Ndti)), faixas, Hoje);
    }
}
