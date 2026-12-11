using System.Reflection;
using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Raça, fase e descarte do lote, a cor do olho (Famacha) e as frases das telas novas.</summary>
public sealed class DetalheLoteTestes
{
    private static readonly ServicoDetalheLote Regra = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 12, 8);

    private static Dictionary<string, decimal?> Numeros(decimal? prenhes = null, decimal? paridas = null, decimal? vazias = null,
        decimal? improdutivos = null, decimal? abate = null) => new()
    {
        ["Prenhes"] = prenhes, ["Paridas"] = paridas, ["Vazias"] = vazias, ["Improdutivos"] = improdutivos, ["PesoAbate"] = abate,
    };

    [Fact]
    public void TudoEmBranco_Serve()
    {
        Assert.Empty(Regra.Validar(30, null, Numeros(), new HashSet<string>()));
    }

    [Fact]
    public void Fases_NaoPassamDaQuantidade()
    {
        Assert.Empty(Regra.Validar(30, "Sindi", Numeros(10, 10, 10), new HashSet<string>()));
        Assert.Contains("Prenhes", Regra.Validar(30, null, Numeros(10, 10, 11), new HashSet<string>()).Keys);
    }

    [Fact]
    public void Descarte_NaoPassaDaQuantidade()
    {
        Assert.Contains("Improdutivos", Regra.Validar(10, null, Numeros(improdutivos: 6, abate: 5), new HashSet<string>()).Keys);
    }

    [Fact]
    public void Raca_EscritaAMao_Aceita_AteSessentaLetras()
    {
        Assert.Empty(Regra.Validar(10, "Angus", Numeros(), new HashSet<string>()));
        Assert.Empty(Regra.Validar(10, "Cruza de Nelore com Angus", Numeros(), new HashSet<string>()));
        Assert.Contains("Raca", Regra.Validar(10, new string('a', 61), Numeros(), new HashSet<string>()).Keys);
    }

    [Theory]
    [InlineData("nelore", "Nelore")]
    [InlineData("  GUZERA ", "Guzerá")]
    [InlineData("pardo suico", "Pardo-Suíço")]
    [InlineData("curraleiro  pé-duro", "Curraleiro Pé-Duro")]
    [InlineData("  Wagyu   meio sangue ", "Wagyu meio sangue")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Raca_ComAGrafiaDaSugestao(string? digitada, string? gravada)
    {
        Assert.Equal(gravada, Regra.Raca(digitada, Especie.Bovino));
    }

    [Fact]
    public void Numero_ComLetraOuQuebrado_Recusado()
    {
        Assert.Contains("Vazias", Regra.Validar(30, null, Numeros(vazias: 1.5m), new HashSet<string>()).Keys);
        Assert.Contains("Paridas", Regra.Validar(30, null, Numeros(), new HashSet<string> { "Paridas" }).Keys);
    }

    [Fact]
    public void Racas_SugeridasPorEspecie()
    {
        var bovinos = Regra.Sugestoes(Especie.Bovino);
        Assert.Equal("Nelore", bovinos[0]);
        Assert.Contains("Angus", bovinos);
        Assert.Contains("Sindi", bovinos);
        Assert.Contains("Girolando", bovinos);
        Assert.Contains("Santa Inês", Regra.Sugestoes(Especie.Ovino));
        Assert.Contains("Boer", Regra.Sugestoes(Especie.Caprino));
        foreach (var especie in Enum.GetValues<Especie>())
        {
            var lista = Regra.Sugestoes(especie);
            Assert.NotEmpty(lista);
            Assert.Equal(lista.Count, lista.Select(ServicoCotacao.ChavePraca).Distinct().Count());
            Assert.All(lista, r => Assert.InRange(r.Length, 1, ServicoDetalheLote.TamanhoRaca));
        }
    }

    [Fact]
    public void Famacha_SoCabrasEOvelhas_E_Conferencia()
    {
        Assert.True(ServicoDetalheLote.TemFamacha(CategoriaLote.Cabra));
        Assert.True(ServicoDetalheLote.TemFamacha(CategoriaLote.Borrego));
        Assert.False(ServicoDetalheLote.TemFamacha(CategoriaLote.Vaca));
        Assert.Empty(Regra.ValidarFamacha([3, 5, null, 1, 0], false, Hoje, 20, Hoje));
        Assert.Contains("Notas", Regra.ValidarFamacha([null, null, null, null, null], false, Hoje, 20, Hoje).Keys);
        Assert.Contains("Notas", Regra.ValidarFamacha([10, 11, 0, 0, 0], false, Hoje, 20, Hoje).Keys);
        Assert.Contains("Data", Regra.ValidarFamacha([1, 0, 0, 0, 0], false, Hoje.AddDays(1), 20, Hoje).Keys);
    }

    [Fact]
    public void Famacha_Linha_ContaOsClaros()
    {
        var f = new ConferenciaFamacha(1, Guid.NewGuid(), new DateOnly(2026, 11, 8), 3, 5, 0, 1, 1, null);
        Assert.Equal(2, f.Claros);
        Assert.Equal("8 de novembro: nota 1: 3 · nota 2: 5 · nota 4: 1 · nota 5: 1 (2 com nota 4 ou 5)", Regra.Linha(f, Hoje));
    }

    [Fact]
    public void Frases_TodasPreenchidas_SemSigla()
    {
        static IEnumerable<(string Nome, string Valor)> Textos(object textos) =>
            textos.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.PropertyType == typeof(string))
                .Select(p => ($"{textos.GetType().Name}.{p.Name}", (string)p.GetValue(textos)!));
        var f = Frases.Padrao;
        var todas = Textos(f.Lotacao).Concat(Textos(f.DetalheLote)).Concat(Textos(f.SugestoesSeca)).ToList();
        // As fontes, menos a do sistema caatinga, buffel e leguminosas, ficam vazias para o responsável preencher
        var vazias = todas.Where(t => string.IsNullOrWhiteSpace(t.Valor)).Select(t => t.Nome).ToList();
        Assert.All(vazias, n => Assert.EndsWith("Fonte", n, StringComparison.Ordinal));
        Assert.False(string.IsNullOrWhiteSpace(f.SugestoesSeca.CblFonte));
        Assert.False(string.IsNullOrWhiteSpace(f.Reproducao.NascimentosTitulo));
        Assert.False(string.IsNullOrWhiteSpace(f.SemSinal.DescricaoMedidaCapim));
        foreach (var (nome, valor) in todas.Where(t => !t.Nome.EndsWith("Fonte", StringComparison.Ordinal)))
            foreach (var sigla in new[] { " UA", " MS ", "NDVI", "matéria seca", "índice" })
                Assert.DoesNotContain(sigla, valor, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>O banco das partes novas: catálogo igual ao do código, faixa, histórico, soma do lote, Famacha e água salobra.</summary>
public sealed class PastoERebanhoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Boa Vista', 'Feira de Santana', 'BA', @usuario) RETURNING id", new { usuario });
        return (usuario, fazenda);
    }

    private async Task<Guid> LoteAsync(Guid fazenda, string categoria, int quantidade)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        return await c.ExecuteScalarAsync<Guid>("INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, @nome, @categoria, @quantidade) RETURNING id",
            new { fazenda, nome = Guid.NewGuid().ToString("N")[..8], categoria, quantidade });
    }

    [FatoComBanco]
    public async Task Catalogo_DoBanco_IgualAoDoCodigo()
    {
        var doBanco = await new RepositorioParametrosPasto(banco.Fabrica).CatalogoDoBancoAsync();
        Assert.Equal(CatalogoParametrosPasto.Todos.OrderBy(p => p.Chave, StringComparer.Ordinal), doBanco.OrderBy(p => p.Chave, StringComparer.Ordinal));
    }

    [FatoComBanco]
    public async Task Parametros_ForaDaFaixaRecusado_HistoricoNaoSeEdita_OMaisNovoVale()
    {
        var (usuario, _) = await CriarAsync();
        var repo = new RepositorioParametrosPasto(banco.Fabrica);
        var chave = CatalogoParametrosPasto.ChaveGestacao(Especie.Caprino);
        await Assert.ThrowsAsync<PostgresException>(() => repo.GravarAsync(chave, 300, "teste", null, true, usuario));
        await repo.GravarAsync(chave, 148, "conferido", "Boletim técnico", false, usuario);
        var p = await repo.ParametrosAsync();
        Assert.Equal(148, p.Gestacao(Especie.Caprino));
        Assert.Equal("Boletim técnico", p.Fonte(chave));
        Assert.False(p.Provisorio(chave));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE parametro_pasto_valor SET valor = 149"));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM parametro_pasto_valor"));
        // Deixa o padrão de novo para os outros testes
        await repo.GravarAsync(chave, 150, "volta ao padrão", null, true, usuario);
    }

    [FatoComBanco]
    public async Task Detalhe_GravaNoLugar_SomaPassandoRecusada()
    {
        var (usuario, fazenda) = await CriarAsync();
        var lote = await LoteAsync(fazenda, "vaca", 20);
        var repo = new RepositorioLotacao(banco.Fabrica);
        Assert.Null(await repo.DetalheAsync(lote));
        Assert.True(await repo.GravarDetalheAsync(new DetalheLote(lote, "Guzerá", 8, 6, 6, 2, null), usuario));
        Assert.True(await repo.GravarDetalheAsync(new DetalheLote(lote, "Nelore", 8, 6, 6, 3, 1), usuario));
        var lido = await repo.DetalheAsync(lote);
        Assert.Equal("Nelore", lido!.Raca);
        // A raça é livre, mas o banco recusa a com mais de 60 letras ou com espaço sobrando
        Assert.False(await repo.GravarDetalheAsync(new DetalheLote(lote, new string('a', 61), 8, 6, 6, 3, 1), usuario));
        Assert.False(await repo.GravarDetalheAsync(new DetalheLote(lote, " Angus", 8, 6, 6, 3, 1), usuario));
        Assert.Equal("Nelore", (await repo.DetalheAsync(lote))!.Raca);
        Assert.Equal((8, 6, 6, 3, 1), (lido.Prenhes, lido.Paridas, lido.Vazias, lido.Improdutivos, lido.PesoAbate));
        Assert.Single(await repo.DetalhesAsync(fazenda));
        Assert.False(await repo.GravarDetalheAsync(new DetalheLote(lote, null, 10, 10, 1, null, null), usuario));
        Assert.False(await repo.GravarDetalheAsync(new DetalheLote(lote, null, null, null, null, 15, 6), usuario));
    }

    [FatoComBanco]
    public async Task Famacha_SoCabrasEOvelhas_EnvioGravaUmaVez_SaiComCancelado()
    {
        var (usuario, fazenda) = await CriarAsync();
        var cabras = await LoteAsync(fazenda, "cabra", 30);
        var vacas = await LoteAsync(fazenda, "vaca", 30);
        var repo = new RepositorioLotacao(banco.Fabrica);
        var envio = Guid.NewGuid();
        var hoje = new DateOnly(2026, 12, 8);
        Assert.True(await repo.RegistrarFamachaAsync(fazenda, cabras, hoje, [3, 5, 2, 1, 0], "olhei", usuario, envio));
        Assert.False(await repo.RegistrarFamachaAsync(fazenda, cabras, hoje, [3, 5, 2, 1, 0], "olhei", usuario, envio));
        Assert.False(await repo.RegistrarFamachaAsync(fazenda, vacas, hoje, [1, 0, 0, 0, 0], null, usuario, Guid.NewGuid()));
        var f = Assert.Single(await repo.FamachaAsync(cabras));
        Assert.Equal((3, 5, 2, 1, 0), (f.Nota1, f.Nota2, f.Nota3, f.Nota4, f.Nota5));
        Assert.True(await repo.CancelarFamachaAsync(cabras, f.Id, usuario));
        Assert.Empty(await repo.FamachaAsync(cabras));
    }

    [FatoComBanco]
    public async Task CapimMedido_UltimaVale_RepresaRecusada_SaiComCancelado()
    {
        var (usuario, fazenda) = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        const string Poligono = "POLYGON ((-39.73 -11.69, -39.72 -11.69, -39.72 -11.70, -39.73 -11.69))";
        var pasto = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, 'Manga', 'Manga', 'pasto', ST_Multi(ST_GeomFromText(@wkt, 4674))) RETURNING id",
            new { fazenda, wkt = Poligono });
        var represa = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, 'Açude', 'Açude', 'represa', ST_Multi(ST_GeomFromText(@wkt, 4674))) RETURNING id",
            new { fazenda, wkt = Poligono });
        var repo = new RepositorioLotacao(banco.Fabrica);
        Assert.True(await repo.RegistrarMedidaAsync(fazenda, pasto, new DateOnly(2026, 11, 1), 800, null, usuario, Guid.NewGuid()));
        Assert.True(await repo.RegistrarMedidaAsync(fazenda, pasto, new DateOnly(2026, 12, 1), 650.5m, "seco", usuario, Guid.NewGuid()));
        Assert.False(await repo.RegistrarMedidaAsync(fazenda, represa, new DateOnly(2026, 12, 1), 100, null, usuario, Guid.NewGuid()));
        var ultima = (await repo.UltimasMedidasAsync(fazenda))[pasto];
        Assert.Equal(650.5m, ultima.KgSecoPorTarefa);
        Assert.Equal(new DateOnly(2026, 12, 1), ultima.Data);
        Assert.True(await repo.CancelarMedidaAsync(fazenda, ultima.Id, usuario));
        Assert.Equal(800m, (await repo.UltimasMedidasAsync(fazenda))[pasto].KgSecoPorTarefa);
    }

    [FatoComBanco]
    public async Task AguaSalobra_ComecaDesmarcada()
    {
        var (_, fazenda) = await CriarAsync();
        var repo = new RepositorioLotacao(banco.Fabrica);
        Assert.False(await repo.AguaSalobraAsync(fazenda));
        await repo.MarcarAguaSalobraAsync(fazenda, true);
        Assert.True(await repo.AguaSalobraAsync(fazenda));
    }
}
