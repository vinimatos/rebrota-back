using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>A venda animal por animal no banco: os brincos saem, o lote baixa ou encerra, o reenvio não duplica.</summary>
public sealed class VendaPorAnimalNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioVendaEComida Repositorio => new(banco.Fabrica);
    private static readonly DateOnly Dia = new(2026, 12, 20);
    private static readonly CondicoesDaVenda Combinado = new(FormaDoPreco.ArrobaCarcaca, 318, 52, 1.5m, 2, 300, 2, new DateOnly(2027, 1, 15));

    private async Task<(Guid Usuario, Guid Fazenda, Guid Lote, List<AnimalNaVenda> Animais)> CriarAsync(int quantidade = 3)
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario) RETURNING id", new { usuario });
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Bois da Lagoa', 'boi', @quantidade) RETURNING id", new { fazenda, quantidade });
        await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, NULL, '2026-10-01')", new { lote });
        var animais = new List<AnimalNaVenda>();
        foreach (var (brinco, peso) in new[] { ("1021", 562m), ("1034", 548m), ("1040", 531m) }.Take(quantidade))
            animais.Add(new(await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO animal (fazenda_id, lote_id, brinco, usuario_id) VALUES (@fazenda, @lote, @brinco, @usuario) RETURNING id",
                new { fazenda, lote, brinco, usuario }), brinco, peso));
        return (usuario, fazenda, lote, animais);
    }

    [FatoComBanco]
    public async Task Venda_DaSaidaNosBrincos_BaixaOLote_EReenvioNaoDuplica()
    {
        var (usuario, fazenda, lote, animais) = await CriarAsync();
        var vendidos = animais.Take(2).ToList();
        var conta = ServicoVendaPorAnimal.Conta(vendidos, Combinado, Dia, 30);
        var envio = Guid.NewGuid();
        Assert.Equal(ResultadoSaude.Gravado, await Repositorio.RegistrarVendaPorAnimalAsync(fazenda, lote, Dia, vendidos, Combinado, conta, "Frigorífico",
            usuario, envio));
        Assert.Equal(ResultadoSaude.JaRegistrado, await Repositorio.RegistrarVendaPorAnimalAsync(fazenda, lote, Dia, vendidos, Combinado, conta, null,
            usuario, envio));

        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT quantidade FROM lote WHERE id = @lote", new { lote }));
        Assert.Equal(2, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM animal WHERE lote_id = @lote AND saida_motivo = 'vendido'", new { lote }));
        var venda = await c.QuerySingleAsync<(decimal Valor, decimal Bruto, string Forma, short Parcelas, decimal PrecoArroba)>(
            "SELECT valor, valor_bruto, forma_preco, parcelas, preco_arroba FROM venda WHERE lote_id = @lote", new { lote });
        Assert.Equal((conta.Liquido, conta.Bruto, "arroba_carcaca", (short)2, 318m), venda);
        Assert.Equal(conta.Bruto, await c.ExecuteScalarAsync<decimal>("SELECT sum(valor) FROM venda_animal"
            + " WHERE venda_id = (SELECT id FROM venda WHERE lote_id = @lote)", new { lote }));
        // A venda com animais não se cancela, e o mesmo animal não é vendido duas vezes
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "UPDATE venda SET cancelado_em = now(), cancelado_por = @usuario WHERE lote_id = @lote", new { lote, usuario }));
        Assert.Equal(ResultadoSaude.LoteMudou, await Repositorio.RegistrarVendaPorAnimalAsync(fazenda, lote, Dia, vendidos.Take(1).ToList(), Combinado,
            ServicoVendaPorAnimal.Conta(vendidos.Take(1).ToList(), Combinado, Dia, 30), null, usuario));

        // O último animal encerra o lote
        var ultimo = animais.Skip(2).ToList();
        Assert.Equal(ResultadoSaude.LoteEncerrado, await Repositorio.RegistrarVendaPorAnimalAsync(fazenda, lote, Dia, ultimo, Combinado,
            ServicoVendaPorAnimal.Conta(ultimo, Combinado, Dia, 30), null, usuario));
        Assert.Equal("vendido", await c.ExecuteScalarAsync<string>("SELECT motivo_encerramento FROM lote WHERE id = @lote", new { lote }));
    }

    [FatoComBanco]
    public async Task Animal_DeOutroLote_NaoEntra()
    {
        var (usuario, fazenda, lote, animais) = await CriarAsync(1);
        var (_, _, outroLote, _) = await CriarAsync(1);
        var conta = ServicoVendaPorAnimal.Conta(animais, Combinado, Dia, 30);
        Assert.Equal(ResultadoSaude.LoteMudou, await Repositorio.RegistrarVendaPorAnimalAsync(fazenda, outroLote, Dia, animais, Combinado, conta, null, usuario));
        await using var c = await banco.Fabrica.AbrirAsync();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT quantidade FROM lote WHERE id = @lote", new { lote }));
    }
}
