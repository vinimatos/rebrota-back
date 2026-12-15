using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>O capim pela altura: a altura pelo corpo e a cobertura do chão viram kg de capim seco por tarefa.</summary>
public sealed class CapimPelaAlturaTestes
{
    [Fact]
    public void Canela_Metade_Da320A1240KgPorTarefa()
    {
        // (177 + 111 x 15) x 40% x 0,4356 ha = 321 → 320; (177 + 111 x 35) x 70% x 0,4356 ha = 1.239 → 1.240
        Assert.Equal(new CapimPelaAltura(320m, 1240m), ServicoCapimPelaAltura.Estimar(AlturaPeloCorpo.Canela, CoberturaDoChao.Metade, ParametrosPasto.Padrao));
    }

    [Fact]
    public void MaisAltoOuMaisCoberto_NuncaDaMenos()
    {
        var alturas = Enum.GetValues<AlturaPeloCorpo>();
        var coberturas = Enum.GetValues<CoberturaDoChao>();
        foreach (var c in coberturas)
            for (var i = 1; i < alturas.Length; i++)
                Assert.True(ServicoCapimPelaAltura.Estimar(alturas[i], c, ParametrosPasto.Padrao).De
                    >= ServicoCapimPelaAltura.Estimar(alturas[i - 1], c, ParametrosPasto.Padrao).De);
        foreach (var a in alturas)
            for (var i = 1; i < coberturas.Length; i++)
                Assert.True(ServicoCapimPelaAltura.Estimar(a, coberturas[i], ParametrosPasto.Padrao).Ate
                    > ServicoCapimPelaAltura.Estimar(a, coberturas[i - 1], ParametrosPasto.Padrao).Ate);
        foreach (var a in alturas)
            foreach (var c in coberturas)
            {
                var e = ServicoCapimPelaAltura.Estimar(a, c, ParametrosPasto.Padrao);
                Assert.True(e.De < e.Ate, $"{a} {c}");
            }
    }

    [Fact]
    public void UsaOsNumerosDaAreaTecnica()
    {
        var mudado = ParametrosPasto.Montar([
            new(1, CatalogoParametrosPasto.ChaveCapimPorCm, 50m, null, "Técnico", DateTimeOffset.UnixEpoch),
            new(2, CatalogoParametrosPasto.ChaveCapimBase, 0m, null, "Técnico", DateTimeOffset.UnixEpoch),
        ]);
        // Rente ao chão, quase todo: de 0 cm (0 kg) a 5 cm x 50 kg/ha x 100% x 0,4356 ha = 109 → 110
        Assert.Equal(new CapimPelaAltura(0m, 110m), ServicoCapimPelaAltura.Estimar(AlturaPeloCorpo.RenteAoChao, CoberturaDoChao.QuaseToda, mudado));
    }

    [Fact]
    public void NoCatalogo_ComFonteEProvisorio()
    {
        foreach (var chave in new[] { CatalogoParametrosPasto.ChaveCapimPorCm, CatalogoParametrosPasto.ChaveCapimBase })
        {
            var p = CatalogoParametrosPasto.Achar(chave)!;
            Assert.Contains("Embrapa", p.Fonte, StringComparison.Ordinal);
            Assert.True(p.Provisorio);
        }
    }

    [Fact]
    public void FrasesDasOpcoes_TodasPreenchidas()
    {
        var t = Frases.Padrao.Lotacao;
        foreach (var a in Enum.GetValues<AlturaPeloCorpo>()) Assert.False(string.IsNullOrWhiteSpace(t.Altura(a)));
        foreach (var c in Enum.GetValues<CoberturaDoChao>()) Assert.False(string.IsNullOrWhiteSpace(t.CoberturaNaFrase(c)));
        foreach (var e in Enum.GetValues<EstadoDoCapim>()) Assert.False(string.IsNullOrWhiteSpace(t.Estado(e)));
        Assert.False(string.IsNullOrWhiteSpace(t.ErroAltura));
    }
}

/// <summary>A medida pela altura no banco: grava a escolha e a faixa, e o banco recusa a medida pela metade.</summary>
public sealed class CapimPelaAlturaNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateOnly Dia = new(2026, 12, 1);

    private async Task<(Guid Usuario, Guid Fazenda, Guid Pasto)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Dora', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Lagoa Seca', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var pasto = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, 'Manga', 'Manga', 'pasto', ST_GeomFromText(@wkt, 4674)) RETURNING id",
            new { fazenda, wkt = "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.49,-41.71 -12.49,-41.71 -12.51)))" });
        return (usuario, fazenda, pasto);
    }

    [FatoComBanco]
    public async Task PelaAltura_GravaAEscolhaEAFaixa_AContaUsaAPontaDeBaixo()
    {
        var (usuario, fazenda, pasto) = await CriarAsync();
        var lotacao = new RepositorioLotacao(banco.Fabrica);
        var envio = Guid.NewGuid();
        var faixa = new CapimPelaAltura(320m, 1240m);
        Assert.True(await lotacao.RegistrarMedidaPelaAlturaAsync(fazenda, pasto, Dia, AlturaPeloCorpo.Canela, CoberturaDoChao.Metade, EstadoDoCapim.Seco,
            faixa, null, usuario, envio));
        // O reenvio da fila do celular não grava de novo
        Assert.False(await lotacao.RegistrarMedidaPelaAlturaAsync(fazenda, pasto, Dia, AlturaPeloCorpo.Canela, CoberturaDoChao.Metade, EstadoDoCapim.Seco,
            faixa, null, usuario, envio));

        var medida = (await lotacao.UltimasMedidasAsync(fazenda))[pasto];
        Assert.Equal(320m, medida.KgSecoPorTarefa);
        Assert.Equal(320m, medida.EmUso.KgPorTarefa);
        Assert.False(medida.DoCorte);
        Assert.Equal((AlturaPeloCorpo.Canela, CoberturaDoChao.Metade, EstadoDoCapim.Seco, 1240m), medida.PelaAltura);

        // A medida à mão (do técnico) continua sem altura
        Assert.True(await lotacao.RegistrarMedidaAsync(fazenda, pasto, Dia.AddDays(1), 650m, null, usuario, Guid.NewGuid()));
        Assert.Null((await lotacao.UltimasMedidasAsync(fazenda))[pasto].PelaAltura);
    }

    [FatoComBanco]
    public async Task Banco_RecusaMedidaPelaAlturaPelaMetade()
    {
        var (usuario, _, pasto) = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        // Origem altura sem a cobertura
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, kg_ate, usuario_id, origem, altura, estado)
            VALUES (@pasto, @dia, 100, 200, @usuario, 'altura', 'canela', 'seco')
            """, new { pasto, dia = Dia, usuario }));
        // Medida à mão com altura
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, usuario_id, altura)
            VALUES (@pasto, @dia, 100, @usuario, 'canela')
            """, new { pasto, dia = Dia, usuario }));
        // A ponta de cima abaixo da de baixo
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => c.ExecuteAsync("""
            INSERT INTO area_forragem (area_id, data, kg_seco_tarefa, kg_ate, usuario_id, origem, altura, cobertura, estado)
            VALUES (@pasto, @dia, 300, 200, @usuario, 'altura', 'canela', 'metade', 'seco')
            """, new { pasto, dia = Dia, usuario }));
    }
}
