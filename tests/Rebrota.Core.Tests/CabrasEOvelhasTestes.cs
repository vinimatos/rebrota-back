using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Cabras e ovelhas no Rebanho: categorias, espécie, peso de exemplo e UA pelo peso vivo.</summary>
public class CabrasEOvelhasTestes
{
    [Theory]
    [InlineData(CategoriaLote.Vaca, Especie.Bovino)]
    [InlineData(CategoriaLote.Touro, Especie.Bovino)]
    [InlineData(CategoriaLote.Cabrito, Especie.Caprino)]
    [InlineData(CategoriaLote.Cabra, Especie.Caprino)]
    [InlineData(CategoriaLote.Bode, Especie.Caprino)]
    [InlineData(CategoriaLote.Borrego, Especie.Ovino)]
    [InlineData(CategoriaLote.Ovelha, Especie.Ovino)]
    [InlineData(CategoriaLote.Carneiro, Especie.Ovino)]
    [InlineData(CategoriaLote.Misto, Especie.NaoInformada)]
    [InlineData(CategoriaLote.Outro, Especie.NaoInformada)]
    public void Especie_SaiDaCategoria(CategoriaLote categoria, Especie especie) => Assert.Equal(especie, categoria.Especie());

    [Fact]
    public void Cadastro_GrupoNaOrdemDaTela_GadoCabrasOvelhasOutros() =>
        Assert.Equal(["Gado", "Cabras", "Ovelhas", "Outros"],
            Enum.GetValues<CategoriaLote>().GroupBy(c => c.Especie()).Select(g => g.Key.Grupo()));

    [Theory]
    [InlineData("cabra", CategoriaLote.Cabra, "Cabras")]
    [InlineData("bode", CategoriaLote.Bode, "Bodes")]
    [InlineData("cabrito", CategoriaLote.Cabrito, "Cabritos")]
    [InlineData("ovelha", CategoriaLote.Ovelha, "Ovelhas")]
    [InlineData("carneiro", CategoriaLote.Carneiro, "Carneiros")]
    [InlineData("borrego", CategoriaLote.Borrego, "Borregos")]
    public void Categoria_LidaDoFormularioEGravadaComoOPython(string texto, CategoriaLote esperada, string nome)
    {
        Assert.True(RotulosGado.TentarLer(texto, out var lida));
        Assert.Equal(esperada, lida);
        Assert.Equal(texto, lida.Banco());
        Assert.Equal(nome, lida.Nome());
    }

    [Fact]
    public void PesoDeExemplo_DoTamanhoDoAnimal()
    {
        Assert.Equal("380", CategoriaLote.Vaca.Especie().ExemploPeso());
        Assert.Equal("35", CategoriaLote.Cabra.Especie().ExemploPeso());
        Assert.Equal("40", CategoriaLote.Ovelha.Especie().ExemploPeso());
        Assert.Equal("380", CategoriaLote.Misto.Especie().ExemploPeso());
    }

    [Fact]
    public void Lotacao_CabrasContamPeloPesoVivo()
    {
        var servico = new ServicoGado(Frases.Padrao, new ConfiguracaoGado());

        // 40 cabras de 35 kg (1.400 kg) + 30 ovelhas de 40 kg (1.200 kg) = 2.600 kg ÷ 450 = 5,8 UA
        var lotacao = servico.Lotacao([new LoteParaLotacao(40, 35m), new LoteParaLotacao(30, 40m)]);

        Assert.Equal(70, lotacao.Animais);
        Assert.Equal(5.8m, lotacao.Ua);
    }
}

/// <summary>O banco aceita todas as categorias da tela (a regra CHECK da tabela lote acompanha o enum).</summary>
public sealed class CabrasEOvelhasNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task TodasAsCategorias_GravamNoBanco()
    {
        Guid fazenda;
        await using (var c = await banco.Fabrica.AbrirAsync())
        {
            var usuario = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
                new { login = Guid.NewGuid().ToString("N") });
            fazenda = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        }
        var repositorio = new RepositorioGado(banco.Fabrica);

        foreach (var categoria in Enum.GetValues<CategoriaLote>())
            await repositorio.CriarAsync(fazenda, $"Lote {categoria}", categoria, 10, 35m, null, new DateOnly(2026, 11, 20));

        var gravadas = (await repositorio.ListarDaFazendaAsync(fazenda)).Select(l => l.Categoria).Order();
        Assert.Equal(Enum.GetValues<CategoriaLote>().Order(), gravadas);
    }
}
