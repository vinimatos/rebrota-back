using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Crédito rural: o conteúdo do arquivo de frases se confere (chaves, perfis, objetivos) e o filtro por perfil e objetivo.</summary>
public sealed class CreditoTestes
{
    private static readonly ServicoCredito Servico = new(Frases.Padrao);

    private static string[] Chaves(GuiaCredito guia) => [.. guia.Linhas.Select(l => l.Chave)];

    [Fact]
    public void ArquivoDeFrases_TemLinhasEDocumentosCompletos()
    {
        var guia = Servico.Montar(null, null);
        Assert.True(guia.Linhas.Count >= 8);
        Assert.All(guia.Linhas, l =>
        {
            Assert.False(string.IsNullOrWhiteSpace(l.Nome));
            Assert.NotEmpty(l.Financia);
            Assert.NotEmpty(l.Perfis);
            Assert.NotEmpty(l.Objetivos);
            Assert.False(string.IsNullOrWhiteSpace(l.ComoPedir));
        });
        Assert.All(guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Concat(guia.DocumentosAMais), d =>
        {
            Assert.False(string.IsNullOrWhiteSpace(d.ParaQue));
            Assert.False(string.IsNullOrWhiteSpace(d.OndeTirar));
        });
        // Todo perfil e todo objetivo tem nome na tela e pelo menos uma linha
        var textos = Frases.Padrao.Credito;
        foreach (var p in Enum.GetValues<PerfilCredito>())
        {
            Assert.True(textos.Perfis.ContainsKey(p.ToString().ToLowerInvariant()));
            Assert.NotEmpty(Servico.Montar(p, null).Linhas);
        }
        foreach (var o in Enum.GetValues<ObjetivoCredito>())
        {
            Assert.True(textos.Objetivos.ContainsKey(o.ToString().ToLowerInvariant()));
            Assert.NotEmpty(Servico.Montar(null, o).Linhas);
        }
    }

    [Fact]
    public void ListaBasica_TemCarCcirItrEOsGruposNaOrdem()
    {
        var guia = Servico.Montar(null, null);
        var basicos = guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Select(d => d.Chave).ToList();
        Assert.Contains("car", basicos);
        Assert.Contains("ccir", basicos);
        Assert.Contains("itr", basicos);
        Assert.DoesNotContain("caf", basicos);
        Assert.Equal(guia.DocumentosDeTodas.Select(g => g.Grupo).OrderBy(g => g), guia.DocumentosDeTodas.Select(g => g.Grupo));
        Assert.All(guia.DocumentosDeTodas, g => Assert.False(string.IsNullOrWhiteSpace(g.Titulo)));
    }

    [Fact]
    public void AgriculturaFamiliar_ComAgua_MostraPronafSemiaridoEPedeCaf()
    {
        var guia = Servico.Montar(PerfilCredito.Familiar, ObjetivoCredito.Agua);
        Assert.Contains("pronafSemiarido", Chaves(guia));
        Assert.Contains("pronafMaisAlimentos", Chaves(guia));
        Assert.DoesNotContain("pronampInvestimento", Chaves(guia));
        Assert.DoesNotContain("moderinfra", Chaves(guia));
        var aMais = guia.DocumentosAMais.Select(d => d.Chave).ToList();
        Assert.Contains("caf", aMais);
        Assert.Contains("outorga", aMais);
        Assert.Equal(aMais.Distinct(), aMais);
    }

    [Fact]
    public void MedioProdutor_NaoVePronaf()
    {
        var guia = Servico.Montar(PerfilCredito.Medio, null);
        Assert.DoesNotContain(guia.Linhas, l => l.Chave.StartsWith("pronaf", StringComparison.Ordinal));
        Assert.Contains("pronampCusteio", Chaves(guia));
        Assert.DoesNotContain(guia.DocumentosAMais, d => d.Chave == "caf");
    }

    [Fact]
    public void RecuperarPasto_TemRenovAgroParaTodosOsPerfisComAnaliseDeSolo()
    {
        foreach (var p in Enum.GetValues<PerfilCredito>())
            Assert.Contains("renovagro", Chaves(Servico.Montar(p, ObjetivoCredito.Pasto)));
        var renovagro = Servico.Linhas.Single(l => l.Chave == "renovagro");
        Assert.Contains(renovagro.DocumentosAMais, d => d.Chave == "analiseSolo");
    }

    [Fact]
    public void SemEscolha_MostraTodasNaOrdemDoArquivo()
    {
        Assert.Equal(Frases.Padrao.Credito.Linhas.Select(l => l.Chave), Chaves(Servico.Montar(null, null)));
    }

    [Theory]
    [InlineData("familiar", PerfilCredito.Familiar)]
    [InlineData("MEDIO", PerfilCredito.Medio)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("banqueiro", null)]
    [InlineData("7", null)]
    public void LerPerfil_DoEndereco(string? valor, PerfilCredito? esperado) => Assert.Equal(esperado, ServicoCredito.LerPerfil(valor));

    [Theory]
    [InlineData("agua", ObjetivoCredito.Agua)]
    [InlineData("1", null)]
    [InlineData("qualquer", null)]
    public void LerObjetivo_DoEndereco(string? valor, ObjetivoCredito? esperado) => Assert.Equal(esperado, ServicoCredito.LerObjetivo(valor));

    [Fact]
    public void LinhaComDocumentoQueNaoExiste_FalhaAoCarregar()
    {
        var json = """
        { "credito": {
            "grupos": { "pessoais": "Seus documentos" },
            "documentos": [ { "chave": "identidade", "grupo": "pessoais", "deTodas": true, "nome": "CPF", "paraQue": "x", "ondeTirar": "y" } ],
            "linhas": [ { "chave": "x", "nome": "X", "perfis": ["familiar"], "objetivos": ["agua"], "documentos": ["inventado"] } ]
        } }
        """;
        var frases = Frases.Carregar(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));
        Assert.Throws<InvalidOperationException>(() => new ServicoCredito(frases));
    }

    private static readonly DateOnly Hoje = new(2026, 11, 22);

    [Fact]
    public void Lista_ContaOQueTemENaoContaONaoPreciso()
    {
        var guia = Servico.Montar(PerfilCredito.Familiar, ObjetivoCredito.Agua);
        var naTela = guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Count() + guia.DocumentosAMais.Count;
        var marcas = new Dictionary<string, MarcaDocumento>
        {
            ["identidade"] = new(SituacaoDocumento.Tenho, Hoje.AddDays(-3)),
            ["car"] = new(SituacaoDocumento.Tenho, Hoje),
            ["caf"] = new(SituacaoDocumento.Tenho, Hoje),
            ["conjuge"] = new(SituacaoDocumento.NaoPreciso, Hoje),
            ["posse"] = new(SituacaoDocumento.NaoPreciso, Hoje),
            ["documentoQueSaiu"] = new(SituacaoDocumento.Tenho, Hoje),
        };
        var lista = ServicoCredito.Conferir(guia, marcas, Hoje);
        Assert.Equal(3, lista.Tenho);
        Assert.Equal(naTela - 2, lista.Total);
        Assert.False(lista.Completa);
        Assert.True(lista.Estado("car").Tenho);
        Assert.True(lista.Estado("conjuge").NaoPreciso);
        Assert.False(lista.Estado("ccir").Tenho);
        Assert.False(lista.Estados.ContainsKey("documentoQueSaiu"));
    }

    [Fact]
    public void Lista_SoODocumentoDeUmCasoAceitaNaoPreciso()
    {
        var guia = Servico.Montar(null, null);
        // CAR é de todos: um "não preciso" que tenha ficado no banco não vale e o documento volta a contar
        var lista = ServicoCredito.Conferir(guia, new Dictionary<string, MarcaDocumento> { ["car"] = new(SituacaoDocumento.NaoPreciso, Hoje) }, Hoje);
        Assert.False(lista.Estado("car").PodeNaoPrecisar);
        Assert.Null(lista.Estado("car").Marca);
        Assert.True(lista.Estado("terraDeOutro").PodeNaoPrecisar);
        Assert.Equal(lista.Estados.Count, lista.Total);
    }

    [Fact]
    public void Lista_TenhoDeMaisDeUmAnoPedeParaConferirAValidade()
    {
        var guia = Servico.Montar(null, null);
        var marcas = new Dictionary<string, MarcaDocumento>
        {
            ["ccir"] = new(SituacaoDocumento.Tenho, Hoje.AddDays(-ServicoCredito.DiasParaConferir - 1)),
            ["itr"] = new(SituacaoDocumento.Tenho, Hoje.AddDays(-ServicoCredito.DiasParaConferir)),
            ["conjuge"] = new(SituacaoDocumento.NaoPreciso, Hoje.AddYears(-3)),
        };
        var lista = ServicoCredito.Conferir(guia, marcas, Hoje);
        Assert.True(lista.Estado("ccir").ConferirValidade);
        Assert.False(lista.Estado("itr").ConferirValidade);
        Assert.False(lista.Estado("conjuge").ConferirValidade);
    }

    [Fact]
    public void Lista_CompletaQuandoTemTudoQueVale()
    {
        var guia = Servico.Montar(PerfilCredito.Medio, ObjetivoCredito.Custeio);
        var marcas = guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Concat(guia.DocumentosAMais)
            .ToDictionary(d => d.Chave, d => new MarcaDocumento(ServicoCredito.PodeNaoPrecisar(d) ? SituacaoDocumento.NaoPreciso : SituacaoDocumento.Tenho, Hoje));
        var lista = ServicoCredito.Conferir(guia, marcas, Hoje);
        Assert.True(lista.Completa);
        Assert.Equal(lista.Total, lista.Tenho);
    }

    [Fact]
    public void Lista_ContaCadaGrupoSemONaoPreciso()
    {
        var guia = Servico.Montar(null, null);
        var pessoais = guia.DocumentosDeTodas.Single(g => g.Grupo == GrupoDocumento.Pessoais).Documentos;
        var marcas = new Dictionary<string, MarcaDocumento>
        {
            [pessoais[0].Chave] = new(SituacaoDocumento.Tenho, Hoje),
            ["conjuge"] = new(SituacaoDocumento.NaoPreciso, Hoje),
        };
        Assert.Contains(pessoais, d => d.Chave == "conjuge");
        var lista = ServicoCredito.Conferir(guia, marcas, Hoje);
        var conta = lista.Contar(pessoais);
        Assert.Equal(1, conta.Tenho);
        Assert.Equal(pessoais.Count - 1, conta.Total);
        Assert.False(conta.Pronto);
        Assert.True(lista.Contar([]).Pronto);
    }

    [Fact]
    public void Lista_GrupoSoComNaoPrecisoEstaPronto()
    {
        var guia = Servico.Montar(null, null);
        var conjuge = guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Single(d => d.Chave == "conjuge");
        var lista = ServicoCredito.Conferir(guia, new Dictionary<string, MarcaDocumento> { ["conjuge"] = new(SituacaoDocumento.NaoPreciso, Hoje) }, Hoje);
        Assert.Equal(new ContagemDocumentos(0, 0), lista.Contar([conjuge]));
        Assert.True(lista.Contar([conjuge]).Pronto);
    }

    [Fact]
    public void Documento_PelaChave()
    {
        Assert.Equal("car", Servico.Documento("car")?.Chave);
        Assert.Null(Servico.Documento("inventado"));
        Assert.Null(Servico.Documento(null));
    }
}
