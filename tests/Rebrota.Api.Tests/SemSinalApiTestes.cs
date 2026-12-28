using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// As telas que o celular guarda de antemão (sem sinal): cada uma vem com a rota da API, e toda rota da lista responde 200
/// a quem a recebeu. O vaqueiro não recebe as telas de dinheiro, nem o suporte as do pasto; quem não é da fazenda
/// recebe 404.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SemSinalApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static async Task<List<(string Tela, string Api)>> TelasAsync(HttpClient cliente, Guid fazenda)
    {
        var corpo = await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}/sem-sinal"));
        Assert.True(corpo.GetProperty("success").GetBoolean(), corpo.ToString());
        return [.. corpo.GetProperty("data").GetProperty("telas").EnumerateArray()
            .Select(t => (t.GetProperty("tela").GetString()!, t.GetProperty("api").GetString()!))];
    }

    private static async Task TodasRespondemAsync(HttpClient cliente, IEnumerable<(string Tela, string Api)> telas)
    {
        foreach (var (tela, rota) in telas)
        {
            var resposta = await cliente.GetAsync(rota);
            Assert.True(resposta.StatusCode == HttpStatusCode.OK, $"{tela} → {rota}: {(int)resposta.StatusCode} {await resposta.Content.ReadAsStringAsync()}");
        }
    }

    [FatoComApi]
    public async Task Dono_e_vaqueiro_recebem_as_telas_e_cada_rota_responde()
    {
        var c = await Cenario.MontarAsync(api);
        // A engorda do cenário começa hoje, para o trato do dia entrar na lista
        var (resultado, _) = await new RepositorioCiclos(api.Fabrica).ComecarAsync(c.Fazenda, c.Engorda,
            new(c.Lote, c.Curral, c.Hoje, 280, []), c.Dono);
        Assert.Equal(ResultadoComeco.Gravado, resultado);
        var dono = await api.EntrarAsync(c.LoginDono);

        var doDono = await TelasAsync(dono, c.Fazenda);
        var f = $"/fazenda/{c.Fazenda}";
        var a = $"/api/v1/fazendas/{c.Fazenda}";
        Assert.Contains((f, $"{a}/inicio"), doDono);
        Assert.Contains(($"/lote/{c.Lote}/pesagem", $"{a}/lotes/{c.Lote}/pesagem"), doDono);
        Assert.Contains(($"/lote/{c.Lote}/venda", $"{a}/lotes/{c.Lote}/venda"), doDono);
        Assert.Contains(($"{f}/manutencao/{c.Estrutura}", $"{a}/manutencao/{c.Estrutura}"), doDono);
        Assert.Contains(($"{f}/confinamento/hoje/{c.Engorda}", $"{a}/confinamento/engordas/{c.Engorda}/hoje"), doDono);
        Assert.Contains(($"/area/{c.Pasto}/saidas", $"{a}/areas/{c.Pasto}/saidas"), doDono);
        Assert.Contains(($"/area/{c.Caatinga}", $"{a}/areas/{c.Caatinga}"), doDono);
        Assert.Contains(($"/fazenda/{c.Fazenda}/solo/exame", $"{a}/solo"), doDono);
        Assert.DoesNotContain(doDono, t => t.Tela == $"/area/{c.Caatinga}/saidas" || t.Tela == $"/area/{c.Represa}");
        Assert.Equal(doDono.Count, doDono.Select(t => t.Tela).Distinct().Count());
        await TodasRespondemAsync(dono, doDono);

        var (_, loginVaqueiro) = await api.PessoaAsync();
        var posto = await dono.PostAsJsonAsync($"{a}/equipe", new { login = loginVaqueiro, papel = "Vaqueiro" });
        Assert.True(posto.IsSuccessStatusCode, await posto.Content.ReadAsStringAsync());
        var vaqueiro = await api.EntrarAsync(loginVaqueiro);
        var doVaqueiro = await TelasAsync(vaqueiro, c.Fazenda);
        Assert.Contains(($"/lote/{c.Lote}/pesagem", $"{a}/lotes/{c.Lote}/pesagem"), doVaqueiro);
        Assert.Contains(($"{f}/manutencao", $"{a}/manutencao"), doVaqueiro);
        Assert.DoesNotContain(doVaqueiro, t => t.Tela == $"{f}/custos" || t.Tela == $"{f}/mercado" || t.Tela == $"/lote/{c.Lote}/venda");
        Assert.Contains(($"/area/{c.Pasto}", $"{a}/areas/{c.Pasto}"), doVaqueiro);
        await TodasRespondemAsync(vaqueiro, doVaqueiro);

        // O suporte não é da fazenda: as telas do pasto não entram (ele recebe 404 nelas)
        var (_, loginSuporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var suporte = await api.EntrarAsync(loginSuporte);
        var doSuporte = await TelasAsync(suporte, c.Fazenda);
        Assert.Contains(($"/lote/{c.Lote}/pesagem", $"{a}/lotes/{c.Lote}/pesagem"), doSuporte);
        Assert.DoesNotContain(doSuporte, t => t.Tela.StartsWith("/area/", StringComparison.Ordinal));
        await TodasRespondemAsync(suporte, doSuporte);

        var (_, outro) = await api.PessoaAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await (await api.EntrarAsync(outro)).GetAsync($"{a}/sem-sinal")).StatusCode);
    }
}
