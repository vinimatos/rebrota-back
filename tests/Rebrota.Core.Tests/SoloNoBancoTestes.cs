using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>O solo no banco: vale a última resposta, o envio repetido não duplica, o exame vale em vários pastos e nada se apaga.</summary>
public sealed class SoloNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioSolo Repositorio => new(banco.Fabrica);

    private static readonly RespostasDoSolo Barro = new(TipoDeTerra.Barro, QuantaPedra.UmPouco, false, true, null, CapimDoPasto.Outro, "Pangolão");
    private static readonly DateOnly Dia = new(2026, 11, 3);

    private sealed record Cenario(Guid Usuario, Guid Fazenda, Guid Cima, Guid Baixo, Guid Represa);

    private async Task<Cenario> CriarAsync()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        async Task<Guid> Area(string nome, string tipo, string wkt) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@wkt, 4674)) RETURNING id
            """, new { fazenda, nome, tipo, wkt });
        return new(usuario, fazenda,
            await Area("Pasto de Cima", "pasto", "MULTIPOLYGON(((-41.71 -12.51,-41.70 -12.51,-41.70 -12.50,-41.71 -12.50,-41.71 -12.51)))"),
            await Area("Pasto de Baixo", "caatinga", "MULTIPOLYGON(((-41.70 -12.51,-41.69 -12.51,-41.69 -12.50,-41.70 -12.50,-41.70 -12.51)))"),
            await Area("Açude", "represa", "MULTIPOLYGON(((-41.705 -12.495,-41.704 -12.495,-41.704 -12.494,-41.705 -12.494,-41.705 -12.495)))"));
    }

    [FatoComBanco]
    public async Task ValeAUltimaResposta_AAnteriorFica_EOEnvioRepetidoNaoGrava()
    {
        var c = await CriarAsync();
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.ResponderAsync(c.Fazenda, c.Cima, Barro, c.Usuario, envio));
        Assert.False(await Repositorio.ResponderAsync(c.Fazenda, c.Cima, Barro, c.Usuario, envio));
        var solo = Assert.Single(await Repositorio.DasAreasAsync([c.Cima, c.Baixo])).Value;
        Assert.Equal((Barro, "Cássio"), (solo.Respostas, solo.Quem));

        var naoSabe = new RespostasDoSolo(TipoDeTerra.Areia, null, null, null, null, null, null);
        Assert.True(await Repositorio.ResponderAsync(c.Fazenda, c.Cima, naoSabe, c.Usuario, Guid.NewGuid()));
        Assert.Equal(naoSabe, (await Repositorio.DasAreasAsync([c.Cima]))[c.Cima].Respostas);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        Assert.Equal(2, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM solo_pasto WHERE area_id = @Cima", c));
    }

    [FatoComBanco]
    public async Task Exame_ValeNosPastosMarcados_ComTodosOsNumeros_ESaiDaListaAoExcluir()
    {
        var c = await CriarAsync();
        var numeros = new NumerosDoExame(720, 180.5m, UnidadeDaTextura.GPorKg, 5.4m, MeioDoPh.Cloreto, 3.25m, 0.2m, UnidadeDoLaudo.CmolcPorLitro, 0m,
            UnidadeDoLaudo.MmolcPorLitro, 45);
        var envio = Guid.NewGuid();
        byte[] pdf = [.. "%PDF-1.4"u8];
        var id = await Repositorio.GuardarExameAsync(c.Fazenda, Dia, " Laboratório ", numeros, " ", new("application/pdf", pdf), [c.Cima, c.Baixo, c.Cima], c.Usuario, envio);
        Assert.NotNull(id);
        Assert.Null(await Repositorio.GuardarExameAsync(c.Fazenda, Dia, null, numeros, null, null, [c.Cima], c.Usuario, envio));
        var soDeBaixo = await Repositorio.GuardarExameAsync(c.Fazenda, Dia.AddDays(-30), null, new() { Fosforo = 2 }, null, null, [c.Baixo], c.Usuario);

        Assert.Equal([id!.Value, soDeBaixo!.Value], (await Repositorio.ExamesAsync(c.Fazenda)).Select(e => e.Id));
        var exame = Assert.Single(await Repositorio.ExamesAsync(c.Fazenda, c.Cima));
        Assert.Equal((numeros, "Laboratório", (string?)null, "application/pdf"), (exame.Numeros, exame.Laboratorio, exame.Observacao, exame.ArquivoTipo));
        Assert.Equal(["Pasto de Baixo", "Pasto de Cima"], exame.Pastos.Select(p => p.Nome));
        Assert.Equal(pdf, (await Repositorio.ArquivoAsync(c.Fazenda, id.Value))!.Conteudo);
        Assert.Null(await Repositorio.ArquivoAsync(c.Fazenda, soDeBaixo.Value));
        // De outra fazenda não se vê nem se exclui
        Assert.Null(await Repositorio.ArquivoAsync(Guid.NewGuid(), id.Value));
        Assert.False(await Repositorio.ExcluirExameAsync(Guid.NewGuid(), id.Value, c.Usuario));

        Assert.True(await Repositorio.ExcluirExameAsync(c.Fazenda, id.Value, c.Usuario));
        Assert.False(await Repositorio.ExcluirExameAsync(c.Fazenda, id.Value, c.Usuario));
        Assert.Empty(await Repositorio.ExamesAsync(c.Fazenda, c.Cima));
        Assert.Null(await Repositorio.ArquivoAsync(c.Fazenda, id.Value));
    }

    [FatoComBanco]
    public async Task Banco_RecusaRepresaOutraFazendaExameVazioNumeroSemUnidadeEApagar()
    {
        var c = await CriarAsync();
        var outra = await CriarAsync();
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.ResponderAsync(c.Fazenda, c.Represa, Barro, c.Usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.ResponderAsync(c.Fazenda, outra.Cima, Barro, c.Usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.GuardarExameAsync(c.Fazenda, Dia, null, new(), null, null, [c.Cima], c.Usuario));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.GuardarExameAsync(c.Fazenda, Dia, null, new() { Areia = 700 }, null, null, [c.Cima], c.Usuario));
        // O pasto de outra fazenda derruba o exame inteiro: não fica exame sem pasto
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.GuardarExameAsync(c.Fazenda, Dia, null, new() { Fosforo = 2 }, null, null, [outra.Cima], c.Usuario));
        Assert.Empty(await Repositorio.ExamesAsync(c.Fazenda));

        await Repositorio.ResponderAsync(c.Fazenda, c.Cima, Barro, c.Usuario);
        await Repositorio.GuardarExameAsync(c.Fazenda, Dia, null, new() { Fosforo = 2 }, null, new("image/jpeg", [1, 2, 3]), [c.Cima], c.Usuario);
        await using var conexao = await banco.Fabrica.AbrirAsync();
        foreach (var tabela in new[] { "solo_pasto", "exame_solo_pasto", "exame_solo" })
            await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync($"DELETE FROM {tabela} WHERE fazenda_id = @Fazenda", c));

        // "Baixar meus dados" leva o solo e o exame, sem o arquivo
        var json = await new RepositorioPrivacidade(banco.Fabrica).ExportarAsync(c.Fazenda);
        Assert.Contains("\"Pangolão\"", json);
        Assert.Contains("\"exame_solo_pasto\"", json);
        Assert.DoesNotContain("\"arquivo\"", json);
    }
}
