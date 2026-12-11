using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// As regras de acesso aplicadas de verdade, pela rota: fazenda de outro 404, administrador comum só lê (403 ao gravar),
/// suporte grava em nome do dono e vai para a trilha, equipe grava, área de outra fazenda 404.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class FazendaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> DadosAsync(HttpResponseMessage resposta) =>
        (await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json)).GetProperty("data");

    [FatoComApi]
    public async Task Dono_VeAFazendaEOsPastos()
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, pasto, caatinga) = await api.FazendaAsync(dono);
        var cliente = await api.EntrarAsync(login);

        var lista = await DadosAsync(await cliente.GetAsync("/api/v1/fazendas"));
        Assert.Equal(fazenda, lista.EnumerateArray().Single().GetProperty("id").GetGuid());

        var detalhe = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}"));
        Assert.True(detalhe.GetProperty("acesso").GetProperty("dono").GetBoolean());
        Assert.False(detalhe.GetProperty("acesso").GetProperty("soLeitura").GetBoolean());

        var pastos = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}/pastos"));
        var areas = pastos.GetProperty("areas").EnumerateArray().ToList();
        Assert.Equal(new[] { pasto, caatinga }.Order(), areas.Select(a => a.GetProperty("areaId").GetGuid()).Order());
        // Sem leitura do satélite ainda: o selo diz isso em texto, não só em cor
        Assert.All(areas, a => Assert.Equal(Selo.SemDados.Banco(), a.GetProperty("selo").GetProperty("codigo").GetString()));
        Assert.All(areas, a => Assert.False(string.IsNullOrWhiteSpace(a.GetProperty("selo").GetProperty("texto").GetString())));
    }

    [FatoComApi]
    public async Task FazendaDeOutro_404()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (_, estranho) = await api.PessoaAsync();
        var cliente = await api.EntrarAsync(estranho);

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/fazendas/{fazenda}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"/api/v1/fazendas/{fazenda}/pastos")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno", new { resposta = "bate" })).StatusCode);
        Assert.Empty((await DadosAsync(await cliente.GetAsync("/api/v1/fazendas"))).EnumerateArray());
    }

    [FatoComApi]
    public async Task Retorno_DoDono_UmPorDia()
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var cliente = await api.EntrarAsync(login);
        var rota = $"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno";

        var primeiro = await DadosAsync(await cliente.PutAsJsonAsync(rota, new { resposta = "nao_bate" }));
        var segundo = await DadosAsync(await cliente.PutAsJsonAsync(rota, new { resposta = "bate" }));
        Assert.Equal(primeiro.GetProperty("id").GetInt64(), segundo.GetProperty("id").GetInt64());
        Assert.Equal("bate", segundo.GetProperty("resposta").GetString());

        var pastos = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}/pastos"));
        var cartao = pastos.GetProperty("areas").EnumerateArray().Single(a => a.GetProperty("areaId").GetGuid() == pasto);
        Assert.Equal("bate", cartao.GetProperty("ultimoRetorno").GetProperty("resposta").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.PutAsJsonAsync(rota, new { resposta = "talvez" })).StatusCode);
    }

    [FatoComApi]
    public async Task AreaDeOutraFazenda_404_MesmoParaODono()
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, _, _) = await api.FazendaAsync(dono);
        var (outro, _) = await api.PessoaAsync();
        var (_, pastoDoOutro, _) = await api.FazendaAsync(outro);
        var cliente = await api.EntrarAsync(login);

        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pastoDoOutro}/retorno", new { resposta = "bate" })).StatusCode);
    }

    [FatoComApi]
    public async Task AdminComum_Le_MasNaoGrava()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var cliente = await api.EntrarAsync(admin);

        var detalhe = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}"));
        Assert.True(detalhe.GetProperty("acesso").GetProperty("soLeitura").GetBoolean());
        Assert.False(detalhe.GetProperty("acesso").GetProperty("veDadosDoProdutor").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"/api/v1/fazendas/{fazenda}/pastos")).StatusCode);

        var gravar = await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno", new { resposta = "bate" });
        Assert.Equal(HttpStatusCode.Forbidden, gravar.StatusCode);
        Assert.Equal(RegrasDeAcesso.AvisoSoLeitura,
            (await gravar.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json)).GetProperty("message").GetString());
    }

    [FatoComApi]
    public async Task Suporte_GravaEmNomeDoDono_EVaiParaATrilha()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var cliente = await api.EntrarAsync(suporte);

        var detalhe = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}"));
        Assert.Equal("Pessoa de teste", detalhe.GetProperty("acesso").GetProperty("emNomeDe").GetString());
        Assert.Equal(HttpStatusCode.OK,
            (await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno", new { resposta = "bate" })).StatusCode);
        // Gravação recusada não vai para a trilha
        Assert.Equal(HttpStatusCode.BadRequest,
            (await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno", new { resposta = "talvez" })).StatusCode);

        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono })).ToList();
        Assert.Equal("Fazenda Boa Vista, em nome de Pessoa de teste: respondeu se a área bate com o que vê.", Assert.Single(trilha));
    }

    [FatoComApi]
    public async Task Equipe_VeEGrava_ODonoNaoPrecisaEstarJunto()
    {
        var (dono, _) = await api.PessoaAsync();
        var (fazenda, pasto, _) = await api.FazendaAsync(dono);
        var (vaqueiro, login) = await api.PessoaAsync();
        Assert.True(await new RepositorioEquipe(api.Fabrica).AdicionarAsync(fazenda, vaqueiro, PapelEquipe.Vaqueiro, dono));
        var cliente = await api.EntrarAsync(login);

        var lista = (await DadosAsync(await cliente.GetAsync("/api/v1/fazendas"))).EnumerateArray().Single();
        Assert.Equal("vaqueiro", lista.GetProperty("papel").GetString());
        var detalhe = await DadosAsync(await cliente.GetAsync($"/api/v1/fazendas/{fazenda}"));
        Assert.True(detalhe.GetProperty("acesso").GetProperty("semDinheiro").GetBoolean());
        Assert.Equal(HttpStatusCode.OK,
            (await cliente.PutAsJsonAsync($"/api/v1/fazendas/{fazenda}/pastos/{pasto}/retorno", new { resposta = "bate" })).StatusCode);
    }
}
