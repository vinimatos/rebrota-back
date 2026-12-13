using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Tests;

/// <summary>O código de convite do "Criar meu acesso": formato, leitura do que a pessoa digita, hash e situação.</summary>
public sealed class RegrasConviteTestes
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Gerar_DozeCaracteresSemOsQueSeConfundem_EmTresGrupos()
    {
        var codigos = Enumerable.Range(0, 500).Select(_ => RegrasConvite.Gerar()).ToList();
        Assert.All(codigos, c => Assert.Matches("^[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}-[2-9A-HJ-NP-Z]{4}$", c));
        Assert.Equal(codigos.Count, codigos.Distinct().Count());
    }

    [Theory]
    [InlineData("K7QM-4XTR-9PNC", "K7QM4XTR9PNC")]
    [InlineData("k7qm4xtr9pnc", "K7QM4XTR9PNC")]
    [InlineData("  K7QM 4XTR 9PNC ", "K7QM4XTR9PNC")]
    [InlineData("K7QM.4XTR_9PNC", "K7QM4XTR9PNC")]
    public void Normalizar_AceitaComOuSemTracinho_EmMaiusculasOuMinusculas(string digitado, string esperado) =>
        Assert.Equal(esperado, RegrasConvite.Normalizar(digitado));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("K7QM-4XTR")]
    [InlineData("K7QM-4XTR-9PNC-A")]
    [InlineData("K7QM-4XTR-9PN0")] // 0 não está no alfabeto
    [InlineData("K7QM-4XTR-9PNI")] // nem I
    [InlineData("K7QM-4XTR-9PÑC")]
    public void Normalizar_RecusaOQueNaoEConvite(string? digitado) => Assert.Null(RegrasConvite.Normalizar(digitado));

    [Fact]
    public void Hash_EOFinal_SaoDoCodigoNormalizado()
    {
        var hash = RegrasConvite.Hash("K7QM4XTR9PNC");
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.Equal(hash, RegrasConvite.Hash(RegrasConvite.Normalizar("k7qm-4xtr-9pnc")!));
        Assert.NotEqual(hash, RegrasConvite.Hash("K7QM4XTR9PND"));
        Assert.Equal("9PNC", RegrasConvite.Final("K7QM4XTR9PNC"));
        Assert.Equal("K7QM-4XTR-9PNC", RegrasConvite.Formatar("K7QM4XTR9PNC"));
    }

    [Fact]
    public void Situacao_RevogadoGanhaDeUsado_QueGanhaDeVencido()
    {
        Assert.Equal(SituacaoConvite.Valendo, RegrasConvite.Situacao(null, Agora.AddDays(1), 0, 1, Agora));
        Assert.Equal(SituacaoConvite.Vencido, RegrasConvite.Situacao(null, Agora, 0, 1, Agora));
        Assert.Equal(SituacaoConvite.Usado, RegrasConvite.Situacao(null, Agora.AddDays(-1), 1, 1, Agora));
        Assert.Equal(SituacaoConvite.Valendo, RegrasConvite.Situacao(null, Agora.AddDays(1), 1, 3, Agora));
        Assert.Equal(SituacaoConvite.Revogado, RegrasConvite.Situacao(Agora, Agora.AddDays(1), 1, 1, Agora));
    }
}

/// <summary>
/// No banco (migration 0098): o convite gasta um uso por conta criada, na mesma transação; código recusado ou login já
/// usado não gastam; o convite preso a um e-mail só serve para ele; e as travas (uso só sobe, nunca passa do máximo, não
/// se apaga, código não muda, revogação não se desfaz).
/// </summary>
public sealed class ConvitesNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private RepositorioConvites Convites => new(banco.Fabrica);

    private async Task<Guid> SuporteAsync() =>
        (await new RepositorioUsuarios(banco.Fabrica).CriarAsync("Suporte", $"7198{Random.Shared.Next(1000000, 9999999)}", Perfil.Admin, "x", false))!.Value;

    private async Task<(long Id, string Hash)> ConviteAsync(Guid suporte, string? email = null, int usos = 1, int dias = 30)
    {
        var normalizado = RegrasConvite.Normalizar(RegrasConvite.Gerar())!;
        var hash = RegrasConvite.Hash(normalizado);
        var id = await Convites.CriarAsync(hash, RegrasConvite.Final(normalizado), "Para teste", email, usos, Agora.AddDays(dias), suporte, Agora);
        return (id, hash);
    }

    private static string Email() => $"convidado-{Guid.NewGuid():N}@teste.com";

    [FatoComBanco]
    public async Task CriarConta_GastaUmUso_NasceAprovada_EOUltimoUsoNaoPassa()
    {
        var suporte = await SuporteAsync();
        var (id, hash) = await ConviteAsync(suporte, usos: 2);

        var primeira = await Convites.CriarContaAsync(hash, "Maria", Email(), "x", [Criacao.Corte], Agora);
        Assert.NotNull(primeira.Id);
        var usuario = (await new RepositorioUsuarios(banco.Fabrica).ObterAsync(primeira.Id!.Value))!;
        Assert.Equal(AcessoConta.Aprovado, usuario.Acesso);
        Assert.Equal(Agora, usuario.AcessoDecididoEm);
        Assert.Equal(["corte"], usuario.Cria);

        // Login já usado: não cria e não gasta
        var repetido = await Convites.CriarContaAsync(hash, "Outra", usuario.Login, "x", [Criacao.Corte], Agora);
        Assert.True(repetido.LoginEmUso);
        Assert.Equal(1, (await Convites.ObterAsync(id))!.Usos);

        Assert.NotNull((await Convites.CriarContaAsync(hash, "João", Email(), "x", [Criacao.Leite], Agora)).Id);
        var esgotado = await Convites.CriarContaAsync(hash, "Zé", Email(), "x", [Criacao.Leite], Agora);
        Assert.Equal(new ContaPorConvite(null, RecusaConvite.Usado, false), esgotado);

        var lista = (await Convites.ListarAsync(50)).Single(c => c.Id == id);
        Assert.Equal(2, lista.Usos);
        Assert.Equal("Maria;João", lista.UsadoPor);
        Assert.Equal("Suporte", lista.CriadoPorNome);
        Assert.Equal(SituacaoConvite.Usado, lista.Situacao(Agora));
    }

    [FatoComBanco]
    public async Task Conferir_VencidoRevogadoOutroEmail_EOQueNaoExiste()
    {
        var suporte = await SuporteAsync();
        Assert.Equal(RecusaConvite.NaoExiste, (await Convites.ConferirAsync(RegrasConvite.Hash("K7QM4XTR9PNC"), null, Agora)).Recusa);

        var (_, curto) = await ConviteAsync(suporte, dias: 1);
        Assert.True((await Convites.ConferirAsync(curto, null, Agora)).Serve);
        Assert.Equal(RecusaConvite.Vencido, (await Convites.ConferirAsync(curto, null, Agora.AddDays(1))).Recusa);
        Assert.Equal(RecusaConvite.Vencido, (await Convites.CriarContaAsync(curto, "Tarde", Email(), "x", [Criacao.Corte], Agora.AddDays(2))).Recusa);

        var email = Email();
        var (presoId, preso) = await ConviteAsync(suporte, email: email);
        var conferido = await Convites.ConferirAsync(preso, null, Agora);
        Assert.Equal(new ConviteConferido(null, email), conferido);
        Assert.Equal(RecusaConvite.OutroEmail, (await Convites.ConferirAsync(preso, Email(), Agora)).Recusa);
        Assert.Equal(RecusaConvite.OutroEmail, (await Convites.CriarContaAsync(preso, "Outro", Email(), "x", [Criacao.Corte], Agora)).Recusa);

        Assert.True(await Convites.RevogarAsync(presoId, suporte, Agora));
        Assert.False(await Convites.RevogarAsync(presoId, suporte, Agora));
        Assert.Equal(RecusaConvite.Revogado, (await Convites.CriarContaAsync(preso, "Certo", email, "x", [Criacao.Corte], Agora)).Recusa);
        Assert.Equal(0, (await Convites.ObterAsync(presoId))!.Usos);
    }

    [FatoComBanco]
    public async Task Travas_UsoNaoPassaNemDesce_NaoApaga_CodigoNaoMuda_RevogacaoFica()
    {
        var suporte = await SuporteAsync();
        var (id, _) = await ConviteAsync(suporte);
        await using var conexao = await banco.Fabrica.AbrirAsync();

        async Task Recusa(string sql) =>
            Assert.Equal(PostgresErrorCodes.CheckViolation,
                (await Assert.ThrowsAsync<PostgresException>(() => conexao.ExecuteAsync(sql, new { id }))).SqlState);

        await Recusa("UPDATE convite SET usos = 2 WHERE id = @id");
        await Recusa("DELETE FROM convite WHERE id = @id");
        await Recusa("UPDATE convite SET codigo_hash = repeat('a', 64) WHERE id = @id");
        await Recusa("UPDATE convite SET final = 'ABCD' WHERE id = @id");
        await Recusa("UPDATE convite SET email = 'Maiuscula@Teste.com' WHERE id = @id");
        await conexao.ExecuteAsync("UPDATE convite SET usos = 1 WHERE id = @id", new { id });
        await Recusa("UPDATE convite SET usos = 0 WHERE id = @id");
        await conexao.ExecuteAsync("UPDATE convite SET revogado_em = now(), revogado_por = criado_por WHERE id = @id", new { id });
        await Recusa("UPDATE convite SET revogado_em = NULL, revogado_por = NULL WHERE id = @id");
    }
}
