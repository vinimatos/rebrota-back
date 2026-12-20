using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Avisos do sino do que pede ação: dose atrasada, lote de gado sem vacina há mais de um ano, pasto muito mais seco que o
/// normal e represa baixa. Uma vez por item: a chave e a situação em aberto impedem o mesmo aviso todo dia, e ele volta só
/// quando a situação volta.
/// </summary>
public class AvisosDoSinoTestes
{
    private static readonly ServicoAvisosDoSino Servico = new(Frases.Padrao);
    private static readonly DateOnly Hoje = new(2026, 12, 20);
    private static readonly Guid Fazenda = Guid.NewGuid(), Garrotes = Guid.NewGuid(), Vacas = Guid.NewGuid(), Cabras = Guid.NewGuid();

    private static EventoSaude Evento(long id, Guid lote, string nome, TipoSaude tipo, DateOnly data, string? produto, DateOnly? proxima = null) =>
        new(id, lote, nome, tipo, data, produto, null, null, null, null, proxima);

    private static SituacaoArea Area(string nome, TipoArea tipo, Situacao? situacao, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), nome, tipo, 10, situacao switch
        {
            Situacao.MuitoAbaixo => Selo.Critico,
            Situacao.Abaixo => Selo.Atencao,
            null => Selo.SemDados,
            _ => Selo.Normal,
        }, situacao, $"{nome}: frase principal.", null, null, null, null, null, null, Hoje, 0, 0, null);

    private static SituacaoRepresa Represa(string nome, NivelAgua nivel, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), nome, nivel, $"{nome}: a água dura até março.", [], null, Hoje, null, false, 0, []);

    [Fact]
    public void Doses_SoAAtrasadaQueNaoFoiDada_UmaPorDose_ComOLinkDaSaudeDoLote()
    {
        var eventos = new[]
        {
            Evento(1, Garrotes, "Garrotes", TipoSaude.Vacina, Hoje.AddDays(-40), "Aftosa", Hoje.AddDays(-10)),
            Evento(2, Vacas, "Vacas", TipoSaude.Vermifugo, Hoje.AddDays(-60), "Ivermectina", Hoje.AddDays(-30)),
            // A segunda dose da ivermectina já foi dada: a de cima saiu da lista
            Evento(3, Vacas, "Vacas", TipoSaude.Vermifugo, Hoje.AddDays(-29), "Ivermectina"),
            // Ainda não chegou o dia
            Evento(4, Vacas, "Vacas", TipoSaude.Vacina, Hoje.AddDays(-5), "Raiva", Hoje.AddDays(3)),
        };

        var aviso = Assert.Single(Servico.Doses(eventos, Hoje));

        Assert.Equal(TipoNotificacao.DoseAtrasada, aviso.Tipo);
        Assert.Equal("dose-atrasada:1", aviso.Chave);
        Assert.Equal("Dose atrasada no lote Garrotes", aviso.Titulo);
        Assert.StartsWith("Vacina: Aftosa: a próxima dose era para", aviso.Texto, StringComparison.Ordinal);
        Assert.EndsWith(Frases.Padrao.Saude.ConferirDose, aviso.Texto, StringComparison.Ordinal);
        Assert.Equal($"/lote/{Garrotes}#saude", aviso.Link);
    }

    [Fact]
    public void SemVacina_SoGadoSemVacinaNoAno_AChaveLevaAUltimaVacina()
    {
        var lotes = new[] { (Garrotes, "Garrotes", CategoriaLote.Garrote), (Vacas, "Vacas", CategoriaLote.Vaca), (Cabras, "Cabras", CategoriaLote.Cabra) };
        var ultima = Hoje.AddDays(-400);
        var eventos = new[]
        {
            Evento(1, Vacas, "Vacas", TipoSaude.Vacina, ultima, "Aftosa"),
            // Vermífugo não é vacina
            Evento(2, Vacas, "Vacas", TipoSaude.Vermifugo, Hoje.AddDays(-10), "Ivermectina"),
        };

        var avisos = Servico.SemVacina(lotes, eventos, Hoje);

        // As cabras não são gado (a regra do calendário é dos bovinos)
        Assert.Equal([$"sem-vacina:{Garrotes}:nunca", $"sem-vacina:{Vacas}:2025-11-15"], avisos.Select(a => a.Chave));
        Assert.All(avisos, a => Assert.Equal(TipoNotificacao.SemVacina, a.Tipo));
        Assert.Equal("Lote Garrotes sem vacina lançada", avisos[0].Titulo);
        Assert.StartsWith("Nenhuma vacina lançada para o lote Garrotes nos últimos 12 meses.", avisos[0].Texto, StringComparison.Ordinal);
        Assert.StartsWith("A última vacina lançada para o lote Vacas foi em", avisos[1].Texto, StringComparison.Ordinal);
        Assert.Equal($"/lote/{Vacas}#saude", avisos[1].Link);

        // Vacinou: sai; um ano depois, a chave é outra (aviso novo)
        var vacinou = eventos.Append(Evento(3, Vacas, "Vacas", TipoSaude.Vacina, Hoje, "Aftosa")).ToArray();
        Assert.DoesNotContain(Servico.SemVacina(lotes, vacinou, Hoje), a => a.Chave.Contains(Vacas.ToString(), StringComparison.Ordinal));
        Assert.Contains($"sem-vacina:{Vacas}:2026-12-20", Servico.SemVacina(lotes, vacinou, Hoje.AddDays(366)).Select(a => a.Chave));
    }

    [Fact]
    public void Situacoes_PastoMuitoSecoERepresaBaixa_ACaatingaFicaDeFora_EOQuePassouFecha()
    {
        var (seco, normal, abaixo, semFoto, caatinga) = (Area("Manga", TipoArea.Pasto, Situacao.MuitoAbaixo),
            Area("Piquete 2", TipoArea.Piquete, Situacao.Normal), Area("Baixada", TipoArea.Pasto, Situacao.Abaixo),
            Area("Serra", TipoArea.Pasto, null), Area("Caatinga", TipoArea.Caatinga, Situacao.MuitoAbaixo));
        var (acabando, atencao, boa, seca) = (Represa("Açude", NivelAgua.Acabando), Represa("Barreiro", NivelAgua.Atencao),
            Represa("Tanque", NivelAgua.Boa), Represa("Aguada", NivelAgua.Seca));

        var s = Servico.Situacoes(Fazenda, [seco, normal, abaixo, semFoto, caatinga], [acabando, atencao, boa, seca], Hoje);

        Assert.Equal([$"pasto-seco:{seco.AreaId}", $"represa-baixa:{acabando.AreaId}", $"represa-baixa:{atencao.AreaId}"], s.Ativas.Select(a => a.Item));
        // Só passou o que voltou ao normal (ou a represa que ficou boa); mais seco que o normal ou sem foto continua em aberto
        Assert.Equal([$"pasto-seco:{normal.AreaId}", $"represa-baixa:{boa.AreaId}"], s.Passaram.Order(StringComparer.Ordinal),
            StringComparer.Ordinal);
        var pasto = s.Ativas[0].Aviso;
        Assert.Equal((TipoNotificacao.PastoSeco, "Pasto muito seco: Manga", $"pasto-seco:{seco.AreaId}:2026-12-20", $"/area/{seco.AreaId}"),
            (pasto.Tipo, pasto.Titulo, pasto.Chave, pasto.Link));
        Assert.Equal($"Manga: frase principal. {Frases.Padrao.Atencao.ConferirPasto}", pasto.Texto);
        var represa = s.Ativas[1].Aviso;
        Assert.Equal((TipoNotificacao.RepresaBaixa, "Represa baixa: Açude", $"/fazenda/{Fazenda}/agua?aberta={acabando.AreaId}#represa-{acabando.AreaId}"),
            (represa.Tipo, represa.Titulo, represa.Link));
        Assert.EndsWith(Frases.Padrao.Atencao.ConferirAguaAcabando, represa.Texto, StringComparison.Ordinal);
        Assert.EndsWith(Frases.Padrao.Atencao.ConferirAguaAtencao, s.Ativas[2].Aviso.Texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Episodios_AvisaUmaVez_FechaQuandoPassa_EVoltaComAvisoNovo()
    {
        var id = Guid.NewGuid();
        var item = $"represa-baixa:{id}";
        var baixa = Servico.Situacoes(Fazenda, [], [Represa("Açude", NivelAgua.Atencao, id)], Hoje);

        // Primeira vez: avisa e abre
        var (abrir, fechar) = ServicoAvisosDoSino.Episodios([], baixa);
        Assert.Equal([item], abrir.Select(a => a.Item));
        Assert.Empty(fechar);
        // Seguiu baixa (ou foi a acabando): não avisa de novo
        var acabando = Servico.Situacoes(Fazenda, [], [Represa("Açude", NivelAgua.Acabando, id)], Hoje.AddDays(5));
        Assert.Empty(ServicoAvisosDoSino.Episodios([item], acabando).Abrir);
        // Sem foto: continua em aberto
        var semDados = Servico.Situacoes(Fazenda, [], [Represa("Açude", NivelAgua.SemDados, id)], Hoje.AddDays(6));
        Assert.Equal((0, 0), (ServicoAvisosDoSino.Episodios([item], semDados).Abrir.Count, ServicoAvisosDoSino.Episodios([item], semDados).Fechar.Count));
        // Encheu: fecha
        var boa = Servico.Situacoes(Fazenda, [], [Represa("Açude", NivelAgua.Boa, id)], Hoje.AddDays(60));
        Assert.Equal([item], ServicoAvisosDoSino.Episodios([item], boa).Fechar);
        // Baixou de novo: aviso novo, com outra chave
        var deNovo = Servico.Situacoes(Fazenda, [], [Represa("Açude", NivelAgua.Atencao, id)], Hoje.AddDays(200));
        var novo = Assert.Single(ServicoAvisosDoSino.Episodios([], deNovo).Abrir).Aviso;
        Assert.NotEqual(abrir[0].Aviso.Chave, novo.Chave);
        // A represa que saiu da fazenda fecha também
        Assert.Equal([item], ServicoAvisosDoSino.Episodios([item], Servico.Situacoes(Fazenda, [], [], Hoje)).Fechar);
    }
}

/// <summary>A situação em aberto no banco: abre sem repetir e fecha o que passou.</summary>
public sealed class AvisosEmAbertoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task AbreSemRepetir_EFechaOQuePassou()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var dono = await Dapper.SqlMapper.ExecuteScalarAsync<Guid>(c, """
            INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Dono', @login, 'x', 'produtor') RETURNING id
            """, new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await Dapper.SqlMapper.ExecuteScalarAsync<Guid>(c,
            "INSERT INTO fazenda (nome, municipio, uf, usuario_id) VALUES ('Campo', 'Capela', 'BA', @dono) RETURNING id", new { dono });
        var abertos = new RepositorioAvisosEmAberto(banco.Fabrica);

        await abertos.AtualizarAsync(fazenda, ["pasto-seco:a", "represa-baixa:b"], [], new DateOnly(2026, 12, 20));
        await abertos.AtualizarAsync(fazenda, ["pasto-seco:a"], [], new DateOnly(2026, 12, 21));
        Assert.Equal(["pasto-seco:a", "represa-baixa:b"], (await abertos.AbertosAsync(fazenda)).Order(StringComparer.Ordinal));
        Assert.Equal(new DateOnly(2026, 12, 20), await Dapper.SqlMapper.ExecuteScalarAsync<DateOnly>(c,
            "SELECT desde FROM aviso_em_aberto WHERE fazenda_id = @fazenda AND item = 'pasto-seco:a'", new { fazenda }));

        await abertos.AtualizarAsync(fazenda, [], ["represa-baixa:b", "nao-existe"], new DateOnly(2026, 12, 22));
        Assert.Equal(["pasto-seco:a"], await abertos.AbertosAsync(fazenda));
    }
}

/// <summary>Os navegadores inscritos no aviso com o app fechado: no máximo 10 por pessoa (ficam os mais novos).</summary>
public sealed class AparelhosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    [FatoComBanco]
    public async Task FicamOsDezMaisNovos_ESoEnderecoHttps()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var pessoa = await Dapper.SqlMapper.ExecuteScalarAsync<Guid>(c, """
            INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Pessoa', @login, 'x', 'produtor') RETURNING id
            """, new { login = Guid.NewGuid().ToString("N") });
        var aparelhos = new RepositorioAparelhos(banco.Fabrica);

        for (var i = 1; i <= RepositorioAparelhos.MaximoPorPessoa + 2; i++)
            await aparelhos.RegistrarAsync(pessoa, $"https://fcm.googleapis.com/fcm/send/{i:D2}", "chave", "segredo");

        var lista = await aparelhos.DaPessoaAsync(pessoa);
        Assert.Equal(RepositorioAparelhos.MaximoPorPessoa, lista.Count);
        Assert.DoesNotContain(lista, a => a.Endpoint.EndsWith("/01", StringComparison.Ordinal) || a.Endpoint.EndsWith("/02", StringComparison.Ordinal));
        Assert.True(await aparelhos.RemoverAsync(pessoa, "https://fcm.googleapis.com/fcm/send/12"));
        Assert.False(await aparelhos.RemoverAsync(pessoa, "https://fcm.googleapis.com/fcm/send/12"));
        // Endereço que não é https não entra nem por fora da API
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => aparelhos.RegistrarAsync(pessoa, "http://fcm.googleapis.com/x", "chave", "segredo"));
    }
}
