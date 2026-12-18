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

    [Fact]
    public void Limite_ARegraDaPessoaVenceOPadraoDoPerfil()
    {
        Assert.Null(LimiteDeConvites.Efetivo(RegraDeConvites.Padrao, null, null));
        Assert.Equal(5, LimiteDeConvites.Efetivo(RegraDeConvites.Padrao, null, 5));
        Assert.Null(LimiteDeConvites.Efetivo(RegraDeConvites.SemLimite, null, 5));
        Assert.Equal(10, LimiteDeConvites.Efetivo(RegraDeConvites.Limite, 10, 5));
        Assert.Equal(0, LimiteDeConvites.Efetivo(RegraDeConvites.Limite, 0, null));
    }

    [Fact]
    public void Restantes_NuncaNegativo_ESemLimiteENulo()
    {
        Assert.Equal(3, LimiteDeConvites.Restantes(5, 2));
        Assert.Equal(0, LimiteDeConvites.Restantes(5, 7));
        Assert.Null(LimiteDeConvites.Restantes(null, 40));
    }

    [Fact]
    public void Vaga_ValendoEAceitoOcupam_CanceladoEVencidoDevolvem()
    {
        Assert.True(LimiteDeConvites.OcupaVaga(SituacaoConvite.Valendo));
        Assert.True(LimiteDeConvites.OcupaVaga(SituacaoConvite.Usado));
        Assert.False(LimiteDeConvites.OcupaVaga(SituacaoConvite.Vencido));
        Assert.False(LimiteDeConvites.OcupaVaga(SituacaoConvite.Revogado));

        Assert.True(LimiteDeConvites.PodeReenviar(SituacaoConvite.Valendo));
        Assert.True(LimiteDeConvites.PodeReenviar(SituacaoConvite.Vencido));
        Assert.False(LimiteDeConvites.PodeReenviar(SituacaoConvite.Usado));
        Assert.False(LimiteDeConvites.PodeReenviar(SituacaoConvite.Revogado));
    }

    [Fact]
    public void SoOProdutorEOAdministradorTemPadrao()
    {
        Assert.Equal("produtor", LimiteDeConvites.PerfilDoPadrao(Perfil.Produtor));
        Assert.Equal("admin", LimiteDeConvites.PerfilDoPadrao(Perfil.Admin));
        Assert.Null(LimiteDeConvites.PerfilDoPadrao(Perfil.Tecnico));
        Assert.Null(LimiteDeConvites.PerfilDoPadrao(Perfil.Credito));
        Assert.Null(LimiteDeConvites.PerfilDoPadrao(Perfil.TecnicoCredito));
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

    private async Task<Guid> ProdutorAsync() =>
        (await new RepositorioUsuarios(banco.Fabrica).CriarAsync("Joana Produtora", $"7197{Random.Shared.Next(1000000, 9999999)}", Perfil.Produtor, "x", false))!.Value;

    private static NovoConvite Novo(string email, Guid? fazenda = null)
    {
        var normalizado = RegrasConvite.Normalizar(RegrasConvite.Gerar())!;
        return new NovoConvite(RegrasConvite.Hash(normalizado), RegrasConvite.Final(normalizado), email, "Vizinho", fazenda, Agora.AddDays(30));
    }

    [FatoComBanco]
    public async Task DaPessoa_Limite_VagaVoltaAoCancelar_EmailRepetidoECComContaRecusados()
    {
        var produtora = await ProdutorAsync();
        await using (var conexao = await banco.Fabrica.AbrirAsync())
        {
            var fazenda = await conexao.ExecuteScalarAsync<Guid>(
                "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Fazenda Campo Formoso', 'Jacobina', 'BA', @produtora) RETURNING id", new { produtora });
            Assert.Equal([new FazendaDoConvite(fazenda, "Fazenda Campo Formoso")], await Convites.FazendasDoDonoAsync(produtora));

            var primeiro = Novo(Email().ToUpperInvariant(), fazenda);
            var criado = await Convites.CriarDaPessoaAsync(produtora, primeiro, 2, null, Agora);
            Assert.NotNull(criado.Id);

            // O mesmo e-mail (em minúsculas) com convite valendo: recusado, de quem for
            Assert.Equal(RecusaNovoConvite.EmailJaConvidadoPorVoce,
                (await Convites.CriarDaPessoaAsync(produtora, Novo(primeiro.Email.ToLowerInvariant()), null, null, Agora)).Recusa);
            Assert.Equal(RecusaNovoConvite.EmailJaConvidado,
                (await Convites.CriarDaPessoaAsync(await ProdutorAsync(), Novo(primeiro.Email), null, null, Agora)).Recusa);

            // Quem já tem conta não recebe convite
            var comConta = Email();
            await conexao.ExecuteAsync("UPDATE usuario SET email = @comConta WHERE id = @produtora", new { comConta, produtora });
            Assert.Equal(RecusaNovoConvite.EmailComConta, (await Convites.CriarDaPessoaAsync(produtora, Novo(comConta), null, null, Agora)).Recusa);

            Assert.NotNull((await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), 2, null, Agora)).Id);
            Assert.Equal(RecusaNovoConvite.LimiteAtingido, (await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), 2, null, Agora)).Recusa);
            Assert.Equal(new ContagemDeConvites(2, 2), await Convites.ContarAsync(produtora, Agora));

            // Cancelar devolve a vaga; cancelar de novo não faz nada
            Assert.True(await Convites.CancelarDaPessoaAsync(criado.Id!.Value, produtora, Agora));
            Assert.False(await Convites.CancelarDaPessoaAsync(criado.Id!.Value, produtora, Agora));
            Assert.Equal(1, (await Convites.ContarAsync(produtora, Agora)).Ocupados);
            Assert.NotNull((await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), 2, null, Agora)).Id);

            // O que venceu também devolve
            Assert.Equal(0, (await Convites.ContarAsync(produtora, Agora.AddDays(31))).Ocupados);

            var lista = await Convites.ListarDaPessoaAsync(produtora, 50);
            Assert.Equal(3, lista.Count);
            var cancelado = lista.Single(c => c.Id == criado.Id);
            Assert.Equal(primeiro.Email.ToLowerInvariant(), cancelado.Email);
            Assert.Equal("Fazenda Campo Formoso", cancelado.FazendaNome);
            Assert.Equal(SituacaoConvite.Revogado, cancelado.Situacao(Agora));
            Assert.Null(await Convites.ObterDaPessoaAsync(criado.Id!.Value, Guid.NewGuid()));
        }
    }

    [FatoComBanco]
    public async Task DaPessoa_Reenviar_CancelaOAntigo_ESeORecusarOAntigoFica_EOAceitoOcupaAVaga()
    {
        var produtora = await ProdutorAsync();
        var email = Email();
        var antigo = (await Convites.CriarDaPessoaAsync(produtora, Novo(email), 1, null, Agora)).Id!.Value;

        // No limite, o reenviar cabe: o antigo sai antes de contar
        var novo = Novo(email);
        var reenviado = (await Convites.CriarDaPessoaAsync(produtora, novo, 1, antigo, Agora)).Id!.Value;
        Assert.Equal(SituacaoConvite.Revogado, (await Convites.ObterDaPessoaAsync(antigo, produtora))!.Situacao(Agora));
        Assert.Equal([reenviado], (await Convites.ListarDaPessoaAsync(produtora, 50)).Select(c => c.Id));

        // Recusado (limite zero): o convite de antes continua valendo
        Assert.Equal(RecusaNovoConvite.LimiteAtingido, (await Convites.CriarDaPessoaAsync(produtora, Novo(email), 0, reenviado, Agora)).Recusa);
        Assert.Equal(SituacaoConvite.Valendo, (await Convites.ObterDaPessoaAsync(reenviado, produtora))!.Situacao(Agora));

        // O convidado entra: a conferência mostra quem convidou, a lista mostra quem entrou, e a vaga continua ocupada
        var conferido = await Convites.ConferirAsync(novo.CodigoHash, null, Agora);
        Assert.Equal(new ConviteConferido(null, email, "Joana Produtora", null), conferido);
        Assert.NotNull((await Convites.CriarContaAsync(novo.CodigoHash, "Pedro Vizinho", email, "x", [Criacao.Corte], Agora)).Id);
        var aceito = (await Convites.ListarDaPessoaAsync(produtora, 50)).Single();
        Assert.Equal("Pedro Vizinho", aceito.EntrouNome);
        Assert.Equal(SituacaoConvite.Usado, aceito.Situacao(Agora));
        Assert.False(await Convites.CancelarDaPessoaAsync(reenviado, produtora, Agora));
        Assert.Equal(1, (await Convites.ContarAsync(produtora, Agora.AddDays(60))).Ocupados);
    }

    [FatoComBanco]
    public async Task DaPessoa_FreioDoDia_ERegraEPadroes()
    {
        var produtora = await ProdutorAsync();
        for (var i = 0; i < LimiteDeConvites.PorDia; i++)
            Assert.NotNull((await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), null, null, Agora.AddMinutes(-i))).Id);
        Assert.Equal(RecusaNovoConvite.MuitosHoje, (await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), null, null, Agora)).Recusa);
        Assert.NotNull((await Convites.CriarDaPessoaAsync(produtora, Novo(Email()), null, null, Agora.AddDays(1))).Id);

        var regra = (await Convites.RegraAsync(produtora))!;
        Assert.Equal(Perfil.Produtor, regra.Perfil);
        Assert.Equal(RegraDeConvites.Padrao, regra.Regra);

        var antes = await Convites.PadroesAsync();
        try
        {
            await Convites.GravarPadroesAsync(new LimitesPadrao(5, null), produtora, Agora);
            Assert.Equal(new LimitesPadrao(5, null), await Convites.PadroesAsync());
            Assert.Equal(5, (await Convites.RegraAsync(produtora))!.Efetivo);

            Assert.True(await Convites.GravarRegraAsync(produtora, RegraDeConvites.Limite, 8));
            Assert.Equal(8, (await Convites.RegraAsync(produtora))!.Efetivo);
            Assert.True(await Convites.GravarRegraAsync(produtora, RegraDeConvites.SemLimite, 8));
            var semLimite = (await Convites.RegraAsync(produtora))!;
            Assert.Null(semLimite.Limite);
            Assert.Null(semLimite.Efetivo);
            Assert.False(await Convites.GravarRegraAsync(Guid.NewGuid(), RegraDeConvites.Padrao, null));
        }
        finally
        {
            await Convites.GravarPadroesAsync(antes, produtora, Agora);
        }
    }
}
