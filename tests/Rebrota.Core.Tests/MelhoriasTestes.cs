using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Melhorias e obras sem banco: a leitura do desenho do editor, a ordem da lista, as medidas e o orçamento.</summary>
public class MelhoriasTestes
{
    private static readonly FrasesMelhorias T = Frases.Padrao.Melhorias;
    private static readonly DateOnly Hoje = new(2026, 12, 7);

    private static string Desenho(params string[] feicoes) => $$"""{"type":"FeatureCollection","features":[{{string.Join(",", feicoes)}}]}""";

    private static string Feicao(string camada, string modelo, string geometria, string extras = "") =>
        $$$"""{"type":"Feature","geometry":{{{geometria}}},"properties":{"camada":"{{{camada}}}","modelo":"{{{modelo}}}"{{{extras}}}}}""";

    [Fact]
    public void LerDesenho_PecaDePonto_GanhaAsMedidasDePartidaEOGiroVaiPara0a360()
    {
        var (pecas, erro) = ServicoMelhorias.LerDesenho(Desenho(
            Feicao("plano", "balanca", """{"type":"Point","coordinates":[-41.7,-12.5]}""", ""","rotacao":-30"""),
            Feicao("hoje", "tronco", """{"type":"Point","coordinates":[-41.7001,-12.5001]}""", ""","largura":"0,9","comprimento":3,"rotacao":375,"rotulo":"  Tronco velho  " """)));

        Assert.Null(erro);
        Assert.Equal(2, pecas!.Count);
        var balanca = pecas[0];
        Assert.Equal((CamadaPeca.Plano, ModeloPeca.Balanca, 1.0m, 2.6m, 330m), (balanca.Camada, balanca.Modelo, balanca.LarguraM, balanca.ComprimentoM, balanca.Rotacao));
        Assert.Equal("""{"type":"Point","coordinates":[-41.7,-12.5]}""", balanca.GeoJson);
        var tronco = pecas[1];
        Assert.Equal((CamadaPeca.Hoje, 0.9m, 3m, 15m, "Tronco velho"), (tronco.Camada, tronco.LarguraM, tronco.ComprimentoM, tronco.Rotacao, tronco.Rotulo));
    }

    [Fact]
    public void LerDesenho_AreaSemFechar_Fecha_EToqueRepetidoNaoViraPonto()
    {
        var (pecas, erro) = ServicoMelhorias.LerDesenho(Desenho(
            Feicao("plano", "curral", """{"type":"Polygon","coordinates":[[[-41.7,-12.5],[-41.7,-12.5],[-41.6999,-12.5],[-41.6999,-12.4999]]]}"""),
            Feicao("plano", "cerca", """{"type":"LineString","coordinates":[[-41.7,-12.5],[-41.69,-12.5]]}""")));

        Assert.Null(erro);
        Assert.Equal("""{"type":"Polygon","coordinates":[[[-41.7,-12.5],[-41.6999,-12.5],[-41.6999,-12.4999],[-41.7,-12.5]]]}""", pecas![0].GeoJson);
        Assert.Null(pecas[0].LarguraM);
        Assert.Equal(FormaPeca.Linha, pecas[1].Modelo.Forma());
    }

    [Theory]
    [InlineData("""{"type":"Point","coordinates":[-41.7,-12.5]}""", "cerca")]                          // cerca é linha
    [InlineData("""{"type":"LineString","coordinates":[[-41.7,-12.5]]}""", "cerca")]                    // linha de um ponto
    [InlineData("""{"type":"Polygon","coordinates":[[[-41.7,-12.5],[-41.6,-12.5],[-41.7,-12.5]]]}""", "curral")] // área de dois pontos
    [InlineData("""{"type":"Point","coordinates":[2.35,48.85]}""", "balanca")]                          // fora do Brasil
    [InlineData("""{"type":"Point","coordinates":["-41.7","-12.5"]}""", "balanca")]                     // número em texto
    [InlineData("""{"type":"Point","coordinates":[-41.7,-12.5]}""", "piscina")]                         // modelo que não existe
    [InlineData("""{"type":"Point","coordinates":[-41.7,-12.5]}""", "1")]                               // número no lugar do modelo
    public void LerDesenho_PecaQueNaoConfere_RecusaODesenhoInteiro(string geometria, string modelo)
    {
        var (pecas, erro) = ServicoMelhorias.LerDesenho(Desenho(Feicao("plano", "balanca", """{"type":"Point","coordinates":[-41.7,-12.5]}"""),
            Feicao("plano", modelo, geometria)));
        Assert.Null(pecas);
        Assert.NotNull(erro);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"features":3}""")]
    [InlineData("""[1,2]""")]
    public void LerDesenho_TextoQueNaoEDesenho_Recusa(string json) => Assert.Null(ServicoMelhorias.LerDesenho(json).Pecas);

    [Fact]
    public void LerDesenho_Vazio_EUmDesenhoSemPecas() => Assert.Empty(ServicoMelhorias.LerDesenho("").Pecas!);

    [Fact]
    public void LerDesenho_MedidaForaDoLimite_Recusa()
    {
        var (pecas, _) = ServicoMelhorias.LerDesenho(Desenho(Feicao("plano", "brete", """{"type":"Point","coordinates":[-41.7,-12.5]}""", ""","largura":500""")));
        Assert.Null(pecas);
    }

    [Fact]
    public void Ordenar_EmObraPrimeiro_DepoisOrcadoIdeiaEProntoPorUltimo_ComAPrevisaoMaisPerto()
    {
        Melhoria M(long id, string nome, SituacaoMelhoria s, DateOnly? previsao = null) =>
            new(id, nome, TipoMelhoria.Outro, s, previsao, null, null, null, DateTimeOffset.UnixEpoch, false, 0, 0, 0);
        var lista = ServicoMelhorias.Ordenar([
            M(1, "Galpão", SituacaoMelhoria.Pronto), M(2, "Cerca", SituacaoMelhoria.Ideia), M(3, "Balança", SituacaoMelhoria.Ideia, new(2027, 3, 1)),
            M(4, "Tronco", SituacaoMelhoria.EmObra), M(5, "Cocho", SituacaoMelhoria.Orcado)]);
        Assert.Equal([4, 5, 3, 2, 1], lista.Select(m => m.Id));
    }

    [Fact]
    public void Medidas_JuntaPorTipo_EmPalavras()
    {
        PecaMelhoria P(ModeloPeca m, decimal? metros = null, decimal? area = null, decimal? l = null, decimal? c = null, CamadaPeca camada = CamadaPeca.Plano) =>
            new(0, camada, m, "{}", null, l, c, l is null ? null : 0, null, metros, area);
        var medidas = ServicoMelhorias.Medidas([
            P(ModeloPeca.Cerca, metros: 120.4m), P(ModeloPeca.Cerca, metros: 200m),
            P(ModeloPeca.Curral, metros: 118m, area: 850.2m),
            P(ModeloPeca.Cocho, l: 0.6m, c: 5m), P(ModeloPeca.Cocho, l: 0.6m, c: 5m), P(ModeloPeca.Balanca, l: 1m, c: 2.6m),
            P(ModeloPeca.Galpao, metros: 80, area: 400, camada: CamadaPeca.Hoje)], CamadaPeca.Plano, T);

        Assert.Equal(["Balança: 1 × 2,6 m", "Cocho: 2 de 0,6 × 5 m", "Cerca: 320 m (2 trechos)", "Curral: 850 m² · 118 m em volta"], medidas);
    }

    [Theory]
    [InlineData(850, "850 m²")]
    [InlineData(4356, "1 tarefa")]
    [InlineData(13068, "3 tarefas")]
    public void AreaEmPalavras_EmTarefasAcimaDeUma(decimal m2, string esperado) => Assert.Equal(esperado, ServicoMelhorias.AreaEmPalavras(m2));

    [Fact]
    public void LerItem_QuantidadeEmBrancoValeUma_EOTotalECalculado()
    {
        var (empreita, _) = ServicoMelhorias.LerItem("Empreita da balança", "", null, "4.500,00", T);
        Assert.Equal((1m, 4500m, 4500m), (empreita!.Quantidade, empreita.ValorUnitario, empreita.Total));
        Assert.Equal("R$ 4.500,00", ServicoMelhorias.ItemEmPalavras(empreita));

        var (tubos, _) = ServicoMelhorias.LerItem("Tubo de ferro", "12", " barras ", "180,50", T);
        Assert.Equal(("barras", 2166m), (tubos!.Unidade, tubos.Total));
        Assert.Equal("12 barras × R$ 180,50", ServicoMelhorias.ItemEmPalavras(tubos));
    }

    [Fact]
    public void LerItem_ErrosPorCampo()
    {
        var (item, erros) = ServicoMelhorias.LerItem("x", "0", "unidade-grande-demais", "abc", T);
        Assert.Null(item);
        Assert.Equal(["Item", "Quantidade", "Unidade", "ValorUnitario"], erros.Keys.Order());
    }

    [Fact]
    public void GastoEPrevisao_EmPalavras()
    {
        Assert.Equal("Gasto até agora: R$ 2.000,00 de R$ 9.660,00 orçado", ServicoMelhorias.GastoEmPalavras(2000, 9660, T));
        Assert.Equal("Gasto até agora: R$ 2.000,00", ServicoMelhorias.GastoEmPalavras(2000, 0, T));
        Assert.Equal("para março de 2027", ServicoMelhorias.PrevisaoEmPalavras(new(2027, 3, 1), Hoje, T));
        Assert.Equal("para dezembro", ServicoMelhorias.PrevisaoEmPalavras(new(2026, 12, 1), Hoje, T));
    }

    [Fact]
    public void ObraPronta_ViraOTipoCertoDeEstrutura()
    {
        Assert.Equal(TipoEstrutura.Balanca, TipoMelhoria.Balanca.Estrutura());
        Assert.Equal(TipoEstrutura.Curral, TipoMelhoria.Curral.Estrutura());
        Assert.Equal(TipoEstrutura.Outro, TipoMelhoria.Aguada.Estrutura());
        // Todo tipo de obra tem uma peça principal para o editor
        Assert.All(Enum.GetValues<TipoMelhoria>(), t => Assert.True(Enum.IsDefined(t.PecaPrincipal())));
    }

    [Fact]
    public void ModelosParaOEditor_APecaPrincipalVemPrimeiro()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(ServicoMelhorias.ModelosParaOEditor(TipoMelhoria.Cerca));
        var primeiro = doc.RootElement[0];
        Assert.Equal(("cerca", "linha"), (primeiro.GetProperty("valor").GetString(), primeiro.GetProperty("forma").GetString()));
        Assert.Equal(Enum.GetValues<ModeloPeca>().Length, doc.RootElement.GetArrayLength());
    }

    [Fact]
    public void AreaComAsLinhasCruzadas_ERecusadaComOMotivo()
    {
        // O curral do print: os cantos tocados fora de ordem fazem um "laço"
        (double, double)[] laco = [(-41.7, -12.5), (-41.699, -12.499), (-41.7, -12.499), (-41.699, -12.5), (-41.7, -12.5)];
        (double, double)[] quadrado = [(-41.7, -12.5), (-41.699, -12.5), (-41.699, -12.499), (-41.7, -12.499), (-41.7, -12.5)];
        (double, double)[] emFila = [(-41.7, -12.5), (-41.6995, -12.5), (-41.699, -12.5), (-41.7, -12.5)];
        Assert.True(ServicoMelhorias.AnelSeCruza(laco));
        Assert.False(ServicoMelhorias.AnelSeCruza(quadrado));
        Assert.True(ServicoMelhorias.AnelSeCruza(emFila));
        // Um "L" (côncavo) não se cruza
        Assert.False(ServicoMelhorias.AnelSeCruza([(0d, 0d), (2d, 0d), (2d, 1d), (1d, 1d), (1d, 2d), (0d, 2d), (0d, 0d)]));

        var (pecas, motivo) = ServicoMelhorias.LerDesenho("""
            {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"camada":"plano","modelo":"curral"},
              "geometry":{"type":"Polygon","coordinates":[[[-41.7,-12.5],[-41.699,-12.499],[-41.7,-12.499],[-41.699,-12.5],[-41.7,-12.5]]]}}]}
            """);
        Assert.Null(pecas);
        Assert.Equal(ServicoMelhorias.ErroCruzada, motivo);
    }

    [Fact]
    public void LimpezaDeRepresa_NaoVaiParaAManutencao_EGanhaONomeDaRepresa()
    {
        Assert.Equal("Limpeza de represa", TipoMelhoria.LimpezaRepresa.Nome());
        Assert.Equal("limpeza_represa", TipoMelhoria.LimpezaRepresa.Banco());
        Assert.False(TipoMelhoria.LimpezaRepresa.VaiParaManutencao());
        Assert.True(TipoMelhoria.Curral.VaiParaManutencao());
        Assert.Equal(ModeloPeca.Area, TipoMelhoria.LimpezaRepresa.PecaPrincipal());
        Assert.Equal("Limpeza: Açude grande", ServicoMelhorias.NomeDaLimpeza("  Açude grande "));
        var longa = ServicoMelhorias.NomeDaLimpeza(new string('a', 70));
        Assert.Equal(60, longa.Length);
    }

    [Fact]
    public void TentarDoBanco_SoAceitaOValorGravadoExato()
    {
        Assert.True(ValoresBanco.TentarDoBanco<SituacaoMelhoria>("em_obra", out var s) && s == SituacaoMelhoria.EmObra);
        Assert.False(ValoresBanco.TentarDoBanco<SituacaoMelhoria>("emobra", out _));
        Assert.False(ValoresBanco.TentarDoBanco<SituacaoMelhoria>("2", out _));
        Assert.False(ValoresBanco.TentarDoBanco<SituacaoMelhoria>("EmObra", out _));
        Assert.False(ValoresBanco.TentarDoBanco<SituacaoMelhoria>(null, out _));
    }
}

/// <summary>Melhorias e obras no banco: o desenho (versão, fora da fazenda, medidas), o orçamento, as fotos, o gasto e a obra pronta.</summary>
public sealed class MelhoriasNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioMelhorias Melhorias => new(banco.Fabrica);
    private RepositorioDespesas Despesas => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        return (usuario, fazenda);
    }

    private static IReadOnlyList<PecaNova> Pecas(string json) => ServicoMelhorias.LerDesenho(json).Pecas!;

    // Uma balança, 100 m de cerca para o leste e um curral de ~20 × 20 m, no meio da fazenda
    private const string DesenhoDaBalanca = """
        {"type":"FeatureCollection","features":[
          {"type":"Feature","geometry":{"type":"Point","coordinates":[-41.7,-12.5]},"properties":{"camada":"plano","modelo":"balanca"}},
          {"type":"Feature","geometry":{"type":"LineString","coordinates":[[-41.7,-12.5],[-41.69908,-12.5]]},"properties":{"camada":"plano","modelo":"cerca"}},
          {"type":"Feature","geometry":{"type":"Polygon","coordinates":[[[-41.7,-12.5],[-41.69982,-12.5],[-41.69982,-12.49982],[-41.7,-12.49982],[-41.7,-12.5]]]},"properties":{"camada":"hoje","modelo":"curral"}}
        ]}
        """;

    [FatoComBanco]
    public async Task Desenho_Grava_MedeNoBanco_ERecusaAVersaoVelha()
    {
        var (usuario, fazenda) = await CriarAsync();
        var envio = Guid.NewGuid();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Balanca, "Balança do curral", usuario, envio);
        Assert.Equal(id, await Melhorias.CriarAsync(fazenda, TipoMelhoria.Balanca, "Balança do curral", usuario, envio));
        var obra = (await Melhorias.ObterAsync(fazenda, id))!;

        Assert.Equal(ResultadoDesenho.Salvo, await Melhorias.SalvarDesenhoAsync(fazenda, id, Pecas(DesenhoDaBalanca), obra.DesenhoEm, usuario));
        var pecas = await Melhorias.PecasAsync(fazenda, id);
        Assert.Equal(3, pecas.Count);
        var cerca = pecas.Single(p => p.Modelo == ModeloPeca.Cerca);
        Assert.InRange(cerca.Metros!.Value, 99m, 101m);
        var curral = pecas.Single(p => p.Modelo == ModeloPeca.Curral);
        Assert.Equal(CamadaPeca.Hoje, curral.Camada);
        Assert.InRange(curral.AreaM2!.Value, 380m, 410m);
        Assert.InRange(curral.Metros!.Value, 78m, 81m);
        Assert.Equal((1.0m, 2.6m, 0m), (pecas[0].LarguraM, pecas[0].ComprimentoM, pecas[0].Rotacao));

        // O editor que abriu antes desta gravação não grava por cima
        Assert.Equal(ResultadoDesenho.AlteradoPorOutro, await Melhorias.SalvarDesenhoAsync(fazenda, id, [], obra.DesenhoEm, usuario));
        Assert.Equal(3, (await Melhorias.PecasAsync(fazenda, id)).Count);

        // Com a versão nova, o desenho se troca inteiro
        var nova = (await Melhorias.ObterAsync(fazenda, id))!;
        Assert.Equal(3, nova.Pecas);
        Assert.Equal(ResultadoDesenho.Salvo, await Melhorias.SalvarDesenhoAsync(fazenda, id, [Pecas(DesenhoDaBalanca)[0]], nova.DesenhoEm, usuario));
        Assert.Single(await Melhorias.PecasAsync(fazenda, id));
    }

    [FatoComBanco]
    public async Task Desenho_PecaForaDaFazenda_NaoGravaNada()
    {
        var (usuario, fazenda) = await CriarAsync();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Cerca, "Cerca nova", usuario, null);
        var obra = (await Melhorias.ObterAsync(fazenda, id))!;
        var fora = Pecas("""
            {"type":"FeatureCollection","features":[
              {"type":"Feature","geometry":{"type":"Point","coordinates":[-41.7,-12.5]},"properties":{"camada":"plano","modelo":"porteira"}},
              {"type":"Feature","geometry":{"type":"Point","coordinates":[-41.6,-12.5]},"properties":{"camada":"plano","modelo":"porteira"}}
            ]}
            """);
        Assert.Equal(ResultadoDesenho.ForaDaFazenda, await Melhorias.SalvarDesenhoAsync(fazenda, id, fora, obra.DesenhoEm, usuario));
        Assert.Empty(await Melhorias.PecasAsync(fazenda, id));
        // A versão não mudou: dá para corrigir e salvar
        Assert.Equal(ResultadoDesenho.Salvo, await Melhorias.SalvarDesenhoAsync(fazenda, id, [fora[0]], obra.DesenhoEm, usuario));
    }

    [FatoComBanco]
    public async Task OutraFazenda_NaoVeNemMudaAObra()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, outra) = await CriarAsync();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Curral, "Curral", usuario, null);
        Assert.Null(await Melhorias.ObterAsync(outra, id));
        Assert.Equal(ResultadoDesenho.NaoEncontrado, await Melhorias.SalvarDesenhoAsync(outra, id, [], DateTimeOffset.UtcNow, usuario));
        Assert.False(await Melhorias.AdicionarItemAsync(outra, id, new ItemOrcamento(0, "Tábua", 1, null, 10, 10), usuario, null));

        // O gasto não liga a obra de outra fazenda
        var erro = await Assert.ThrowsAsync<PostgresException>(() =>
            Despesas.LancarAsync(outra, CategoriaDespesa.Compras, "Arame", 100, new(2026, 12, 1), null, usuario, melhoriaId: id));
        Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
    }

    [FatoComBanco]
    public async Task Orcamento_GastoEFotos()
    {
        var (usuario, fazenda) = await CriarAsync();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Balanca, "Balança", usuario, null);
        var envio = Guid.NewGuid();
        Assert.True(await Melhorias.AdicionarItemAsync(fazenda, id, new ItemOrcamento(0, "Tubo de ferro", 12, "barras", 180, 0), usuario, envio));
        Assert.False(await Melhorias.AdicionarItemAsync(fazenda, id, new ItemOrcamento(0, "Tubo de ferro", 12, "barras", 180, 0), usuario, envio));
        Assert.True(await Melhorias.AdicionarItemAsync(fazenda, id, new ItemOrcamento(0, "Balança mecânica", 1, null, 7500, 0), usuario, null));
        var itens = await Melhorias.ItensAsync(fazenda, id);
        Assert.Equal([2160m, 7500m], itens.Select(i => i.Total));

        Assert.True(await Despesas.LancarAsync(fazenda, CategoriaDespesa.Compras, "Ferro", 2000, new(2026, 12, 1), null, usuario, melhoriaId: id));
        var obra = (await Melhorias.ObterAsync(fazenda, id))!;
        Assert.Equal((9660m, 2000m), (obra.Orcado, obra.Gasto));
        Assert.Equal(id, Assert.Single(await Despesas.ValendoAsync(fazenda)).MelhoriaId);

        Assert.True(await Melhorias.TirarItemAsync(fazenda, id, itens[0].Id));
        Assert.Equal(7500m, (await Melhorias.ObterAsync(fazenda, id))!.Orcado);

        var foto = new FotoRetorno("image/jpeg", [1, 2, 3]);
        Assert.True(await Melhorias.GuardarFotoAsync(fazenda, id, foto, "Curral hoje", usuario, null));
        var guardada = Assert.Single(await Melhorias.FotosAsync(fazenda, id));
        Assert.Equal("Curral hoje", guardada.Legenda);
        Assert.Equal([1, 2, 3], (await Melhorias.FotoAsync(fazenda, id, guardada.Id))!.Conteudo);
        Assert.True(await Melhorias.TirarFotoAsync(fazenda, id, guardada.Id, usuario));
        Assert.Empty(await Melhorias.FotosAsync(fazenda, id));
        Assert.Null(await Melhorias.FotoAsync(fazenda, id, guardada.Id));
        // A foto tirada fica guardada (não se apaga)
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM melhoria_foto WHERE melhoria_id = @id", new { id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM melhoria WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task ObraPronta_VaiParaAManutencao_UmaVez_ComOPontoEOsMetros()
    {
        var (usuario, fazenda) = await CriarAsync();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Cerca, "Cerca do pasto novo", usuario, null);
        var obra = (await Melhorias.ObterAsync(fazenda, id))!;
        await Melhorias.SalvarDesenhoAsync(fazenda, id, Pecas(DesenhoDaBalanca), obra.DesenhoEm, usuario);

        // Antes de pronta, não vai
        Assert.Null(await Melhorias.LevarParaManutencaoAsync(fazenda, id, usuario));
        Assert.True(await Melhorias.SalvarSituacaoAsync(fazenda, id, "Cerca do pasto novo", SituacaoMelhoria.Pronto, null, null, new(2026, 12, 7), usuario));
        Assert.Equal(new DateOnly(2026, 12, 7), (await Melhorias.ObterAsync(fazenda, id))!.ProntaEm);

        var estrutura = await Melhorias.LevarParaManutencaoAsync(fazenda, id, usuario);
        Assert.NotNull(estrutura);
        Assert.Equal(estrutura, await Melhorias.LevarParaManutencaoAsync(fazenda, id, usuario));
        var nova = Assert.Single(await new RepositorioManutencao(banco.Fabrica).EstruturasAsync(fazenda));
        Assert.Equal((TipoEstrutura.Cerca, "Cerca do pasto novo"), (nova.Tipo, nova.Nome));
        Assert.InRange(nova.Medidas!.ExtensaoM!.Value, 99, 101);
        Assert.NotNull(nova.Latitude);

        // Voltar atrás tira a data de pronta
        Assert.True(await Melhorias.SalvarSituacaoAsync(fazenda, id, "Cerca do pasto novo", SituacaoMelhoria.EmObra, new(2027, 1, 1), null, new(2026, 12, 8), usuario));
        Assert.Null((await Melhorias.ObterAsync(fazenda, id))!.ProntaEm);
    }

    [FatoComBanco]
    public async Task Arquivada_SaiDaListaENaoMuda_EVolta()
    {
        var (usuario, fazenda) = await CriarAsync();
        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Galpao, "Galpão", usuario, null);
        Assert.True(await Melhorias.ArquivarAsync(fazenda, id, true, usuario));
        Assert.False(await Melhorias.ArquivarAsync(fazenda, id, true, usuario));
        var arquivada = (await Melhorias.ObterAsync(fazenda, id))!;
        Assert.True(arquivada.Arquivada);
        Assert.False(await Melhorias.SalvarSituacaoAsync(fazenda, id, "Galpão", SituacaoMelhoria.Orcado, null, null, new(2026, 12, 7), usuario));
        Assert.Equal(ResultadoDesenho.NaoEncontrado, await Melhorias.SalvarDesenhoAsync(fazenda, id, [], arquivada.DesenhoEm, usuario));
        Assert.True(await Melhorias.ArquivarAsync(fazenda, id, false, usuario));
        Assert.False((await Melhorias.ObterAsync(fazenda, id))!.Arquivada);
    }

    private async Task<Guid> RepresaAsync(Guid fazenda, string tipo = "represa", string nome = "Represa do Brejo")
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        // ~44 × 44 m no meio da fazenda
        return await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText('MULTIPOLYGON(((-41.7 -12.5,-41.6996 -12.5,-41.6996 -12.4996,-41.7 -12.4996,-41.7 -12.5)))', 4674))
            RETURNING id
            """, new { fazenda, nome, tipo });
    }

    [FatoComBanco]
    public async Task LimpezaDeRepresa_LigaARepresa_DaMesmaFazenda()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, outra) = await CriarAsync();
        var represa = await RepresaAsync(fazenda);
        var pasto = await RepresaAsync(fazenda, "pasto", "Manga");
        var deOutra = await RepresaAsync(outra);

        var id = await Melhorias.CriarAsync(fazenda, TipoMelhoria.LimpezaRepresa, "Limpeza: Represa do Brejo", usuario, null, represa);
        var obra = (await Melhorias.ObterAsync(fazenda, id))!;
        Assert.Equal((represa, "Represa do Brejo"), (obra.RepresaId, obra.RepresaNome));
        Assert.InRange(obra.RepresaM2!.Value, 1800m, 2100m);
        Assert.Equal(id, (await Melhorias.LimpezasAsync(fazenda))[represa].Id);
        Assert.Empty(await Melhorias.LimpezasAsync(outra));

        // Pasto ou represa de outra fazenda: o banco recusa
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Melhorias.CriarAsync(fazenda, TipoMelhoria.LimpezaRepresa, "Limpeza", usuario, null, pasto));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Melhorias.CriarAsync(fazenda, TipoMelhoria.LimpezaRepresa, "Limpeza", usuario, null, deOutra));
        // Em outra obra, a represa fica de fora
        var curral = await Melhorias.CriarAsync(fazenda, TipoMelhoria.Curral, "Curral", usuario, null, represa);
        Assert.Null((await Melhorias.ObterAsync(fazenda, curral))!.RepresaId);
        await using (var c = await banco.Fabrica.AbrirAsync())
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync("UPDATE melhoria SET represa_id = @represa WHERE id = @curral",
                new { represa, curral }));

        // Pronta, não vira estrutura da manutenção (a represa já está na água); dá para desligar a represa
        Assert.True(await Melhorias.SalvarSituacaoAsync(fazenda, id, "Limpeza", SituacaoMelhoria.Pronto, null, null, new(2026, 12, 7), usuario));
        Assert.Equal(represa, (await Melhorias.ObterAsync(fazenda, id))!.RepresaId);
        Assert.Null(await Melhorias.LevarParaManutencaoAsync(fazenda, id, usuario));
        Assert.True(await Melhorias.SalvarSituacaoAsync(fazenda, id, "Limpeza", SituacaoMelhoria.Pronto, null, null, new(2026, 12, 7), usuario, (null, true)));
        Assert.Null((await Melhorias.ObterAsync(fazenda, id))!.RepresaId);
        Assert.Empty(await Melhorias.LimpezasAsync(fazenda));
    }
}
