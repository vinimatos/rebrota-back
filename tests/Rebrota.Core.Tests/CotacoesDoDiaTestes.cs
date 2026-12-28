using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// "Lançar o dia" na área técnica: várias praças do mesmo dia e da mesma fonte, com a mesma conferência do lançamento
/// de uma praça, e o reenvio que não grava de novo.
/// </summary>
public sealed class CotacoesDoDiaTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private static readonly Guid Envio = Guid.Parse("5b1c2d3e-0000-4000-8000-000000000001");

    private static (IReadOnlyList<CotacaoDoDia> Lancar, Dictionary<string, string> Erros) Validar(IReadOnlyList<LinhaDoDia> linhas,
        DateOnly? data = null, string? fonte = "Frigorífico Sertão") =>
        ServicoCotacao.ValidarDia(CategoriaCotacao.BoiGordo, linhas, data ?? Hoje, fonte, null, Envio, Hoje);

    [Fact]
    public void LancaSoAsMarcadasComPreco()
    {
        var (lancar, erros) = Validar([
            new("Feira de Santana", "BA", "420", true),
            new("Jequié", "ba", "390,50", true),
            new("Barreiras", "BA", "390", false),   // desmarcada
            new("Salvador", "BA", "", true),        // sem preço
        ]);
        Assert.Empty(erros);
        Assert.Equal([("Feira de Santana", "BA", 420m), ("Jequié", "BA", 390.5m)], lancar.Select(c => (c.Praca, c.Uf, c.Preco)));
        // Cada praça tem o seu código, e o mesmo formulário dá sempre o mesmo
        Assert.NotEqual(lancar[0].Envio, lancar[1].Envio);
        Assert.Equal(lancar[0].Envio, Validar([new("Feira de Santana", "BA", "420", true)]).Lancar[0].Envio);
        Assert.NotEqual(lancar[0].Envio, ServicoCotacao.EnvioDaPraca(Guid.NewGuid(), "BA|feira de santana"));
    }

    [Fact]
    public void ErroDoDiaEDaFonteUmaVez_ErroDaPracaNaLinha()
    {
        var (lancar, erros) = Validar([
            new("Feira de Santana", "BA", "4200", true),   // fora da faixa por arroba
            new("Jequié", "BA", "abc", true),
            new("Alagoinhas", "BA", "400", true),
        ], data: Hoje.AddDays(2), fonte: " ");
        Assert.Equal(["Data", "Fonte", "Linhas[0].Preco", "Linhas[1].Preco"], erros.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Informe o preço em reais, ex.: 410.", erros["Linhas[1].Preco"]);
        Assert.Single(lancar);
    }

    [Fact]
    public void ODiaDeAmanha_Entra() =>
        Assert.Empty(Validar([new("Eunápolis", "BA", "386", true)], data: Hoje.AddDays(1)).Erros);

    [Fact]
    public void NenhumaPraca_ePracaRepetida()
    {
        Assert.Equal(["Linhas"], Validar([new("Feira de Santana", "BA", "", true)]).Erros.Keys);
        var (lancar, erros) = Validar([new("Feira de Santana", "BA", "420", true), new("FEIRA DE SANTANA", "BA", "421", true)]);
        Assert.Single(lancar);
        Assert.Equal(["Linhas[1].Praca"], erros.Keys);
        // Outra praça sem nome
        Assert.Contains("Linhas[0].Praca", Validar([new(" ", "BA", "420", true)]).Erros.Keys);
    }

    [FatoComBanco]
    public async Task NoBanco_GravaTodasNumaVez_EOReenvioNaoDuplica()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Técnica', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var repositorio = new RepositorioCotacoes(banco.Fabrica);
        var envio = Guid.NewGuid();
        var lancar = ServicoCotacao.ValidarDia(CategoriaCotacao.BoiGordo,
            [new("Praça Teste Um", "BA", "420", true), new("Praça Teste Dois", "BA", "395", true)], Hoje, "Frigorífico Sertão", null, envio, Hoje).Lancar;

        Assert.Equal(2, await repositorio.LancarDiaAsync(CategoriaCotacao.BoiGordo, Hoje, "Frigorífico Sertão", null, lancar, usuario));
        Assert.Equal(0, await repositorio.LancarDiaAsync(CategoriaCotacao.BoiGordo, Hoje, "Frigorífico Sertão", null, lancar, usuario));

        var gravadas = (await repositorio.UltimasPorPracaAsync()).Where(x => x.Praca.StartsWith("Praça Teste", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, gravadas.Count);
        Assert.All(gravadas, x => Assert.Equal((OrigemCotacao.Manual, UnidadeCotacao.Arroba, Hoje, "Frigorífico Sertão"), (x.Origem, x.Unidade, x.Data, x.Fonte)));
    }
}
