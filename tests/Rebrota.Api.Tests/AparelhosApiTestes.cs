using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Rebrota.Api.Jobs;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// O aviso com o app fechado: a chave pública, a inscrição do navegador (só serviços de push conhecidos, chaves do padrão),
/// e o envio de cada aviso novo do sino a quem o vê e quer o aviso no celular, uma vez só.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AparelhosApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    /// <summary>Uma inscrição como a do navegador: endereço do FCM e chaves P-256 e de autenticação de verdade.</summary>
    private static object Inscricao(string endpoint)
    {
        using var chave = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p = chave.ExportParameters(false).Q;
        byte[] publica = [0x04, .. p.X!, .. p.Y!];
        return new { endpoint, p256dh = System.Buffers.Text.Base64Url.EncodeToString(publica),
            auth = System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)) };
    }

    private static string Endereco() => $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}";

    private async Task<(Guid Id, HttpClient Cliente)> PessoaComAvisosAsync(bool avisos = true)
    {
        var (id, login) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(login);
        if (avisos) (await cliente.PutAsJsonAsync("/api/v1/conta/preferencias", new { notificacoes = true })).EnsureSuccessStatusCode();
        return (id, cliente);
    }

    private EnvioDePush Envio() => new(api.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<EnvioDePush>.Instance);

    [FatoComApi]
    public async Task Chave_publica_e_inscricao_so_de_servico_de_push_com_chaves_validas()
    {
        var (id, cliente) = await PessoaComAvisosAsync();
        var chave = await CorpoAsync(await cliente.GetAsync("/api/v1/aparelhos/chave"));
        Assert.Equal(PushDeTeste.Chave, chave.GetProperty("data").GetProperty("chavePublica").GetString());

        // Endereço fora dos serviços de push (o servidor chamaria qualquer endereço), em http, ou chaves fora do padrão
        var ruim = await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao("https://exemplo.com.br/push/1"));
        Assert.Equal(HttpStatusCode.BadRequest, ruim.StatusCode);
        Assert.True((await CorpoAsync(ruim)).GetProperty("campos").TryGetProperty("endpoint", out _));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao("http://fcm.googleapis.com/fcm/send/abc"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao("https://fcm.googleapis.com.exemplo.com/x"))).StatusCode);
        var chavesRuins = await CorpoAsync(await cliente.PostAsJsonAsync("/api/v1/aparelhos",
            new { endpoint = Endereco(), p256dh = "abc", auth = "" }));
        Assert.True(chavesRuins.GetProperty("campos").TryGetProperty("p256dh", out _));
        Assert.True(chavesRuins.GetProperty("campos").TryGetProperty("auth", out _));

        var endereco = Endereco();
        (await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao(endereco))).EnsureSuccessStatusCode();
        // De novo (o app abre de novo): continua um só
        (await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao(endereco))).EnsureSuccessStatusCode();
        var repo = new RepositorioAparelhos(api.Fabrica);
        Assert.Equal(endereco, Assert.Single(await repo.DaPessoaAsync(id)).Endpoint);

        // O mesmo navegador entra com outra conta: a inscrição passa para ela
        var (outra, clienteDaOutra) = await PessoaComAvisosAsync();
        (await clienteDaOutra.PostAsJsonAsync("/api/v1/aparelhos", Inscricao(endereco))).EnsureSuccessStatusCode();
        Assert.Empty(await repo.DaPessoaAsync(id));
        Assert.Single(await repo.DaPessoaAsync(outra));

        // Tirar: só a da própria conta; tirar de novo responde igual
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"/api/v1/aparelhos?endpoint={Uri.EscapeDataString(endereco)}")).StatusCode);
        Assert.Single(await repo.DaPessoaAsync(outra));
        Assert.Equal(HttpStatusCode.OK, (await clienteDaOutra.DeleteAsync($"/api/v1/aparelhos?endpoint={Uri.EscapeDataString(endereco)}")).StatusCode);
        Assert.Empty(await repo.DaPessoaAsync(outra));
        Assert.Equal(HttpStatusCode.OK, (await clienteDaOutra.DeleteAsync($"/api/v1/aparelhos?endpoint={Uri.EscapeDataString(endereco)}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clienteDaOutra.DeleteAsync("/api/v1/aparelhos")).StatusCode);
    }

    [FatoComApi]
    public async Task Aviso_novo_vai_ao_celular_de_quem_ve_no_sino_e_quer_uma_vez_so()
    {
        var (dono, clienteDoDono) = await PessoaComAvisosAsync();
        var (gerente, clienteDoGerente) = await PessoaComAvisosAsync();
        var (vaqueiro, clienteDoVaqueiro) = await PessoaComAvisosAsync();
        var (semAvisos, clienteSemAvisos) = await PessoaComAvisosAsync(avisos: false);
        var (_, clienteDeFora) = await PessoaComAvisosAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        await using (var conexao = await api.Fabrica.AbrirAsync())
        {
            await conexao.ExecuteAsync("""
                INSERT INTO fazenda_acesso (fazenda_id, usuario_id, papel, criado_por)
                SELECT @fazenda, u, p, @dono FROM (VALUES (@gerente, 'gerente'), (@vaqueiro, 'vaqueiro'), (@semAvisos, 'vaqueiro')) v(u, p)
                """, new { fazenda, dono, gerente, vaqueiro, semAvisos });
        }
        var (doDono, doDonoSumido, doGerente, doVaqueiro, semAviso, deFora) = (Endereco(), Endereco(), Endereco(), Endereco(), Endereco(), Endereco());
        foreach (var (cliente, endereco) in new[] { (clienteDoDono, doDono), (clienteDoDono, doDonoSumido), (clienteDoGerente, doGerente),
                     (clienteDoVaqueiro, doVaqueiro), (clienteSemAvisos, semAviso), (clienteDeFora, deFora) })
            (await cliente.PostAsJsonAsync("/api/v1/aparelhos", Inscricao(endereco))).EnsureSuccessStatusCode();
        api.Push.Sumidos[doDonoSumido] = true;

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        await new RepositorioNotificacoes(api.Fabrica).GravarAsync(fazenda, [
            new NovaNotificacao(TipoNotificacao.DoseAtrasada, "push-todos", hoje, "Dose atrasada no lote Vacas", "Passou do dia.", "/lote/1#saude"),
            new NovaNotificacao(TipoNotificacao.Mercado, "push-gerente", hoje, "Só para o gerente", "Texto.", null, gerente),
            // Aviso do mercado de uma pessoa só que não é dono nem gerente: não aparece no sino dela, nem no celular
            new NovaNotificacao(TipoNotificacao.Mercado, "push-vaqueiro", hoje, "Só para o vaqueiro", "Texto.", null, vaqueiro),
        ]);

        await Envio().MandarAsync(CancellationToken.None);

        var conteudo = JsonDocument.Parse(Assert.Single(api.Push.Para(doDono))).RootElement;
        Assert.Equal("Dose atrasada no lote Vacas", conteudo.GetProperty("titulo").GetString());
        Assert.Equal("Passou do dia.", conteudo.GetProperty("texto").GetString());
        Assert.Equal("Fazenda Boa Vista", conteudo.GetProperty("fazenda").GetString());
        Assert.True(conteudo.GetProperty("id").GetInt64() > 0);
        Assert.Equal(["Dose atrasada no lote Vacas", "Só para o gerente"],
            api.Push.Para(doGerente).Select(c => JsonDocument.Parse(c).RootElement.GetProperty("titulo").GetString()).Order());
        Assert.Equal(["Dose atrasada no lote Vacas"],
            api.Push.Para(doVaqueiro).Select(c => JsonDocument.Parse(c).RootElement.GetProperty("titulo").GetString()));
        Assert.Empty(api.Push.Para(semAviso));
        Assert.Empty(api.Push.Para(deFora));
        // A inscrição que acabou saiu da lista; a outra do dono ficou
        Assert.Equal([doDono], (await new RepositorioAparelhos(api.Fabrica).DaPessoaAsync(dono)).Select(a => a.Endpoint));

        // Na rodada seguinte, nada repete
        await Envio().MandarAsync(CancellationToken.None);
        Assert.Single(api.Push.Para(doDono));
        Assert.Equal(2, api.Push.Para(doGerente).Count);

        // Quem desmarca a preferência para de receber, mesmo com o navegador inscrito
        (await clienteDoGerente.PutAsJsonAsync("/api/v1/conta/preferencias", new { notificacoes = false })).EnsureSuccessStatusCode();
        await new RepositorioNotificacoes(api.Fabrica).GravarAsync(fazenda, [
            new NovaNotificacao(TipoNotificacao.SemVacina, "push-depois", hoje, "Lote Garrotes sem vacina lançada", "Texto.", null)]);
        await Envio().MandarAsync(CancellationToken.None);
        Assert.Equal(2, api.Push.Para(doDono).Count);
        Assert.Equal(2, api.Push.Para(doGerente).Count);
    }

    [FatoComApi]
    public async Task Aviso_velho_que_nao_saiu_fica_so_no_sino()
    {
        var (dono, clienteDoDono) = await PessoaComAvisosAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var endereco = Endereco();
        (await clienteDoDono.PostAsJsonAsync("/api/v1/aparelhos", Inscricao(endereco))).EnsureSuccessStatusCode();
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        await new RepositorioNotificacoes(api.Fabrica).GravarAsync(fazenda, [
            new NovaNotificacao(TipoNotificacao.RepresaBaixa, "push-velho", hoje, "Represa baixa: Grande", "Texto.", null)]);
        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE notificacao SET criada_em = now() - interval '7 hours' WHERE fazenda_id = @fazenda", new { fazenda });

        await Envio().MandarAsync(CancellationToken.None);

        Assert.Empty(api.Push.Para(endereco));
    }
}
