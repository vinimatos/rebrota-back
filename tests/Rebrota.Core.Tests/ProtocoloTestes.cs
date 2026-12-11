using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

public class ProtocoloTestes
{
    private static readonly DateOnly Hoje = new(2026, 11, 18);
    private static readonly ServicoProtocolo Servico = new(Frases.Padrao);
    // O modelo de semiconfinamento do catálogo (migração 0090)
    internal static readonly Protocolo Semiconfinamento = new(0, "Ração de semiconfinamento na engorda", FaseProtocolo.Engorda,
        [new(1, 0.3m, 0.3m), new(2, 0.6m, 0.6m), new(3, 0.9m, 0.9m), new(4, 1.0m, 1.5m)]);

    [Fact]
    public void Hoje_SemanaPeloDiaEmQueComecouEKgPeloPeso()
    {
        // Começou em 5/11: 13 dias depois é a semana 2 (0,6%); 320 kg → 1,9 kg por animal
        var a = Servico.Hoje(Semiconfinamento, new DateOnly(2026, 11, 5), 320m, Hoje)!;

        Assert.Equal(2, a.Semana);
        Assert.False(a.EmDiante);
        Assert.Equal(1.9m, a.KgMin);
        Assert.Equal("Adaptação: semana 2 de 4 (começou em 5 de novembro). Hoje: 0,6% do peso vivo, cerca de 1,9 kg por animal de 320 kg.", a.Frase);
    }

    [Fact]
    public void Hoje_DepoisDaUltimaSemanaValeEmDianteComFaixa()
    {
        var a = Servico.Hoje(Semiconfinamento, new DateOnly(2026, 9, 1), 400m, Hoje)!;

        Assert.True(a.EmDiante);
        Assert.Equal((4m, 6m), (a.KgMin!.Value, a.KgMax!.Value));
        Assert.Equal("Adaptação concluída (semana 4 em diante). Hoje: 1,0% a 1,5% do peso vivo, cerca de 4 kg a 6 kg por animal de 400 kg.", a.Frase);
    }

    [Fact]
    public void Hoje_SemPesoSoAPorcentagemENaoComecouENulo()
    {
        var a = Servico.Hoje(Semiconfinamento, Hoje, null, Hoje)!;
        Assert.Equal(1, a.Semana);
        Assert.EndsWith("Hoje: 0,3% do peso vivo. Pese o lote para ver quantos kg por animal.", a.Frase);
        Assert.Null(Servico.Hoje(Semiconfinamento, Hoje.AddDays(1), 300m, Hoje));
    }

    [Fact]
    public void Validar_SemanasNaOrdemFaixaOpcionalENomeRepetido()
    {
        var (semanas, erros) = ServicoProtocolo.Validar("Minha ração", [("0,3", ""), ("0,6", null), ("1,0", "1,5"), (null, null)], ["Outro"]);
        Assert.Empty(erros);
        Assert.Equal([new(1, 0.3m, 0.3m), new(2, 0.6m, 0.6m), new SemanaProtocolo(3, 1.0m, 1.5m)], semanas);

        var (_, ruins) = ServicoProtocolo.Validar("outro", [("0,5", "0,3"), ("", ""), ("9", null)], ["Outro"]);
        Assert.Equal("Já existe um protocolo com esse nome.", ruins["Nome"]);
        Assert.True(ruins.ContainsKey("Semanas[0]"));
        Assert.True(ruins.ContainsKey("Semanas[1]"));
        Assert.True(ruins.ContainsKey("Semanas[2]"));
        Assert.Equal("Preencha pelo menos a semana 1.", ServicoProtocolo.Validar("Novo", [], []).Erros["Semanas"]);
    }
}

/// <summary>Protocolo no banco: nome único por fazenda, o lote só segue protocolo da própria fazenda e o registro não troca de protocolo.</summary>
public sealed class ProtocoloNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static async Task<(Guid Usuario, Guid Fazenda, Guid Lote)> CriarAsync(NpgsqlConnection conexao)
    {
        var usuario = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id", new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        var lote = await conexao.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
        return (usuario, fazenda, lote);
    }

    [FatoComBanco]
    public async Task Protocolo_DaFazendaDoLoteENaoTrocaNoRegistro()
    {
        await using var conexao = await banco.Fabrica.AbrirAsync();
        var (usuario, fazenda, lote) = await CriarAsync(conexao);
        var (_, outraFazenda, _) = await CriarAsync(conexao);
        var repositorio = new RepositorioProtocolo(banco.Fabrica);
        var modelo = ProtocoloTestes.Semiconfinamento;
        var id = (await repositorio.CriarAsync(fazenda, modelo.Nome, modelo.Fase, modelo.Semanas, usuario))!.Value;
        var deOutra = (await repositorio.CriarAsync(outraFazenda, modelo.Nome, modelo.Fase, modelo.Semanas, usuario))!.Value;

        var lido = Assert.Single(await repositorio.ListarAsync(fazenda));
        Assert.Equal(modelo.Semanas, lido.Semanas);
        await Assert.ThrowsAsync<PostgresException>(() => repositorio.CriarAsync(fazenda, " ração de SEMICONFINAMENTO na engorda ", FaseProtocolo.Outra, modelo.Semanas, usuario));

        // Cadastro feito sem sinal: o reenvio do mesmo formulário não grava outro nem dá erro de nome repetido
        var envio = Guid.NewGuid();
        Assert.NotNull(await repositorio.CriarAsync(fazenda, "Feito na roça", FaseProtocolo.Recria, modelo.Semanas, usuario, envio));
        Assert.Null(await repositorio.CriarAsync(fazenda, "Feito na roça", FaseProtocolo.Recria, modelo.Semanas, usuario, envio));
        Assert.True(await repositorio.EnvioGravadoAsync(fazenda, envio));
        Assert.False(await repositorio.EnvioGravadoAsync(outraFazenda, envio));
        Assert.Equal(2, (await repositorio.ListarAsync(fazenda)).Count);

        var gado = new RepositorioGado(banco.Fabrica);
        Assert.True(await gado.ComecarSuplementosAsync(lote, [new NovoSuplemento(TipoSuplemento.Racao, "Engorda", 3m, null, id)], new DateOnly(2026, 11, 5), null));
        var registro = Assert.Single(await gado.SuplementosAsync(lote));
        Assert.Equal(id, registro.ProtocoloId);
        await Assert.ThrowsAsync<PostgresException>(() =>
            gado.ComecarSuplementosAsync(lote, [new NovoSuplemento(TipoSuplemento.Silagem, null, 3m, null, deOutra)], new DateOnly(2026, 11, 5), null));
        await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync("UPDATE suplemento SET protocolo_id = NULL, ate = desde + 1 WHERE id = @Id", registro));
    }
}
