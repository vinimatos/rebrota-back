using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class CustosTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ServicoCustos Servico = new(Frases.Padrao, new ConfiguracaoGado());
    private static readonly DateOnly Novembro = new(2026, 11, 1);

    private static readonly CustoFixo Vaqueiro = new(1, CategoriaCusto.MaoDeObra, "Vaqueiro", 1800m, new DateOnly(2026, 1, 1), true, null);
    private static readonly CustoFixo Diesel = new(2, CategoriaCusto.Diesel, null, 600m, Novembro, false, null);
    // 40 garrotes de 450 kg = 40 UA; 20 vacas de 450 kg = 20 UA
    private static readonly LoteNoCusto Garrotes = new(Guid.NewGuid(), "Garrotes", 40, 450m);
    private static readonly LoteNoCusto Vacas = new(Guid.NewGuid(), "Vacas", 20, 450m);
    private static readonly LoteNoCusto SemPeso = new(Guid.NewGuid(), "Bezerros", 30, null);

    [Fact]
    public void GastosDoMes_DespesasDoMesPrimeiro_DepoisOsFixosQueValem()
    {
        Despesa D(long id, DateOnly data, decimal valor) => new(id, CategoriaDespesa.Outros, $"despesa {id}", valor, data, null, null);
        var parado = new CustoFixo(3, CategoriaCusto.Energia, null, 300m, new DateOnly(2026, 1, 1), true, new DateOnly(2026, 10, 1));
        var dezembro = new CustoFixo(4, CategoriaCusto.Outros, "Cerca", 900m, new DateOnly(2026, 12, 1), false, null);
        var despesas = new[]
        {
            D(10, new(2026, 11, 3), 50m),
            D(11, new(2026, 11, 20), 120m),
            D(12, new(2026, 10, 31), 999m),  // outro mês
            D(13, new(2026, 11, 20), 80m),   // mesmo dia: a lançada depois vem antes
        };

        var gastos = ServicoCustos.GastosDoMes([Diesel, Vaqueiro, parado, dezembro], despesas, Novembro);

        Assert.Equal(["despesa 13", "despesa 11", "despesa 10", "Mão de obra: Vaqueiro", "Óleo diesel"], gastos.Select(g => g.Nome));
        Assert.Equal([80m, 120m, 50m, 1800m, 600m], gastos.Select(g => g.Valor));
        Assert.All(gastos.Take(3), g => Assert.NotNull(g.Despesa));
        Assert.Same(Vaqueiro, gastos[3].Fixo);
        Assert.Empty(ServicoCustos.GastosDoMes([], [], Novembro));
    }

    [Fact]
    public void DoMes_TotalPorCategoriaEDivisaoPeloPeso()
    {
        var mes = Servico.DoMes([Vaqueiro, Diesel], [Garrotes, Vacas, SemPeso], Novembro);

        Assert.Equal(2400m, mes.Total);
        Assert.Equal([(CategoriaCusto.MaoDeObra, 1800m), (CategoriaCusto.Diesel, 600m)], mes.PorCategoria);
        Assert.Equal(1600m, mes.Lotes.Single(l => l.Nome == "Garrotes").Valor);
        Assert.Equal(40m, mes.Lotes.Single(l => l.Nome == "Garrotes").PorCabeca);
        Assert.Equal(800m, mes.Lotes.Single(l => l.Nome == "Vacas").Valor);
        Assert.Equal(1, mes.LotesSemPeso);
    }

    [Fact]
    public void ValeNo_UmMesSoTodoMesEParado()
    {
        Assert.True(Diesel.ValeNo(Novembro));
        Assert.False(Diesel.ValeNo(new DateOnly(2026, 12, 1)));
        Assert.True(Vaqueiro.ValeNo(new DateOnly(2027, 5, 1)));
        Assert.False((Vaqueiro with { AteMes = Novembro }).ValeNo(new DateOnly(2026, 12, 1)));
        Assert.False(Vaqueiro.ValeNo(new DateOnly(2025, 12, 1)));
    }

    [Fact]
    public void FixoPorArroba_ParteDoLoteNoPeriodoPelaArrobaGanha()
    {
        // Setembro inteiro (30 dias): 1.800 do vaqueiro; os garrotes têm 2/3 da UA = 1.200; por animal = 30.
        // Cada animal ganhou 15 kg = 0,5 arroba: R$ 60,00 por arroba
        var periodo = new GanhoNoPeriodo(new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), 300m, 315m);

        var fixo = Servico.FixoPorArroba([Vaqueiro], Garrotes, [Garrotes, Vacas], periodo);

        Assert.Equal(60m, fixo);
        Assert.Equal("Com os custos fixos da fazenda, a arroba custou R$ 160,00 (R$ 60,00 dos custos fixos).", Servico.FraseArroba(60m, 100m));
        Assert.Equal("Só com os custos fixos da fazenda, a arroba custou R$ 60,00.", Servico.FraseArroba(60m, null));
    }

    [Fact]
    public void FixoPorArroba_SemGanhoSemPesoOuSemCustoENulo()
    {
        var perdeu = new GanhoNoPeriodo(new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), 315m, 300m);
        var ganhou = new GanhoNoPeriodo(new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), 300m, 315m);

        Assert.Null(Servico.FixoPorArroba([Vaqueiro], Garrotes, [Garrotes], perdeu));
        Assert.Null(Servico.FixoPorArroba([Vaqueiro], SemPeso, [Garrotes, SemPeso], ganhou));
        Assert.Null(Servico.FixoPorArroba([Diesel], Garrotes, [Garrotes], ganhou));
    }

    [Fact]
    public void Validar_ErroPorCampo()
    {
        Assert.Empty(ServicoCustos.Validar("Vaqueiro", 1800m, Novembro, Hoje));
        var erros = ServicoCustos.Validar(new string('a', 61), 0, new DateOnly(2027, 3, 1), Hoje);
        Assert.Equal(["Descricao", "Mes", "Valor"], erros.Keys.Order());
    }
}

/// <summary>Custos fixos no banco: o lançamento só pode ser parado, uma vez.</summary>
public sealed class CustosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task Custo_ParaUmaVezSo()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var repositorio = new RepositorioCustos(banco.Fabrica);
        await repositorio.LancarAsync(fazenda, CategoriaCusto.MaoDeObra, " Vaqueiro ", 1800m, new DateOnly(2026, 1, 1), true, usuario);
        await repositorio.LancarAsync(fazenda, CategoriaCusto.Diesel, null, 600m, new DateOnly(2026, 11, 1), false, usuario);
        var lista = await repositorio.ListarAsync(fazenda);
        var vaqueiro = lista.Single(c => c.TodoMes);
        Assert.Equal("Vaqueiro", vaqueiro.Descricao);

        Assert.True(await repositorio.PararAsync(fazenda, vaqueiro.Id, new DateOnly(2026, 11, 1), usuario));
        Assert.False(await repositorio.PararAsync(fazenda, vaqueiro.Id, new DateOnly(2026, 12, 1), usuario));
        Assert.False(await repositorio.PararAsync(fazenda, lista.Single(c => !c.TodoMes).Id, new DateOnly(2026, 11, 1), usuario));
        Assert.Equal(new DateOnly(2026, 11, 1), (await repositorio.ListarAsync(fazenda)).Single(c => c.TodoMes).AteMes);
        // Mudar direto no banco, sem dizer quem: recusado (a correção passa pelo repositório, com rastro)
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE custo_fixo SET valor = 1 WHERE id = @Id", vaqueiro));
        Assert.Empty(await repositorio.LotesAsync(fazenda));
    }
}
