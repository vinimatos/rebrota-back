using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>
/// A área: quem abre (só quem é da fazenda), o detalhe com o que o dono vê, as fotos, a altura do capim (sem sinal não
/// duplica), a vedação e as saídas.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AreaApiTestes(ApiDeTeste api)
{
    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(ApiDeTeste.Json);

    private static MultipartFormDataContent Formulario(params (string Campo, string Valor)[] campos)
    {
        var formulario = new MultipartFormDataContent();
        foreach (var (campo, valor) in campos) formulario.Add(new StringContent(valor), campo);
        return formulario;
    }

    [FatoComApi]
    public async Task SoQuemEDaFazenda_AbreOPasto_AdministradorESuporteNao()
    {
        var c = await Cenario.MontarAsync(api);
        var equipe = new RepositorioEquipe(api.Fabrica);
        var (gerente, loginGerente) = await api.PessoaAsync();
        await equipe.AdicionarAsync(c.Fazenda, gerente, PapelEquipe.Gerente, c.Dono);
        var (vaqueiro, loginVaqueiro) = await api.PessoaAsync();
        await equipe.AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var (_, admin) = await api.PessoaAsync(Perfil.Admin);
        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        var pasto = $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}";

        foreach (var login in new[] { c.LoginDono, loginGerente, loginVaqueiro })
        {
            var cliente = await api.EntrarAsync(login);
            Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync(pasto)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"{pasto}/saidas")).StatusCode);
        }
        foreach (var login in new[] { admin, suporte })
        {
            var cliente = await api.EntrarAsync(login);
            Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(pasto)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{pasto}/saidas")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsJsonAsync($"{pasto}/vedacao", new { dias = "30" })).StatusCode);
        }
        // O suporte não chega: nada vai para a trilha
        await using var conexao = await api.Fabrica.AbrirAsync();
        Assert.Equal(0, await conexao.ExecuteScalarAsync<int>("SELECT count(*)::int FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono }));
    }

    [FatoComApi]
    public async Task Detalhe_TemOGadoOCapimEAFotoDoRetorno()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}/areas";

        var detalhe = (await CorpoAsync(await cliente.GetAsync($"{raiz}/{c.Pasto}"))).GetProperty("data");
        Assert.Equal("Manga de baixo", detalhe.GetProperty("nome").GetString());
        Assert.True(detalhe.GetProperty("veGado").GetBoolean());
        Assert.Equal(1, detalhe.GetProperty("capim").GetProperty("medidas").GetArrayLength());
        Assert.Equal(JsonValueKind.Array, detalhe.GetProperty("vedacao").GetProperty("frases").ValueKind);
        var foto = detalhe.GetProperty("retornos")[0].GetProperty("foto").GetString()!;
        var arquivo = await cliente.GetAsync(foto);
        Assert.Equal(HttpStatusCode.OK, arquivo.StatusCode);
        Assert.Equal("image/jpeg", arquivo.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Cenario.FotoDeTeste, await arquivo.Content.ReadAsByteArrayAsync());

        // A represa fica na tela Água; área de outra fazenda não existe aqui
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{raiz}/{c.Represa}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync($"{raiz}/{outro.Pasto}")).StatusCode);
        Assert.Equal("Área não encontrada.", (await CorpoAsync(await cliente.GetAsync($"{raiz}/{outro.Pasto}"))).GetProperty("message").GetString());
    }

    [FatoComApi]
    public async Task AreaQueSaiuDaLista_404ComAListaDeAgora()
    {
        var c = await Cenario.MontarAsync(api);
        var outro = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var raiz = $"/api/v1/fazendas/{c.Fazenda}/areas";
        // O pasto dividido (ou juntado, ou com a cerca mudada) sai da lista; o de outra fazenda também
        await using (var conexao = await api.Fabrica.AbrirAsync())
            await conexao.ExecuteAsync("UPDATE area SET ativa = false WHERE id = ANY(@ids)", new { ids = new[] { c.Pasto, outro.Pasto } });

        foreach (var rota in new[] { $"{raiz}/{c.Pasto}", $"{raiz}/{c.Pasto}/saidas" })
        {
            var resposta = await cliente.GetAsync(rota);
            Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
            Assert.Equal($"Este pasto mudou: /fazenda/{c.Fazenda}/pastos", (await CorpoAsync(resposta)).GetProperty("message").GetString());
        }
        // O de outra fazenda continua só "não encontrada": a resposta não diz que ele existe
        var deOutra = await cliente.GetAsync($"{raiz}/{outro.Pasto}");
        Assert.Equal(HttpStatusCode.NotFound, deOutra.StatusCode);
        Assert.Equal("Área não encontrada.", (await CorpoAsync(deOutra)).GetProperty("message").GetString());
    }

    [FatoComApi]
    public async Task Capim_ReenvioNaoDuplica_ErrosPorCampo()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}/capim";
        var envio = Guid.NewGuid().ToString();
        var hoje = c.Hoje.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // A escala única: rente ao chão (a seca do sertão), cobrindo pouco do chão, seco
        MultipartFormDataContent Medida() => Formulario(("data", hoje), ("altura", "rente_ao_chao"), ("cobertura", "pouca"), ("estado", "seco"), ("envio", envio));
        var primeira = await CorpoAsync(await cliente.PostAsync($"{rota}/medidas", Medida()));
        Assert.True(primeira.GetProperty("success").GetBoolean(), primeira.ToString());
        var segunda = await CorpoAsync(await cliente.PostAsync($"{rota}/medidas", Medida()));
        Assert.True(segunda.GetProperty("data").GetProperty("jaRegistrado").GetBoolean());
        // A mesma medida já entra na conta da lotação, uma vez só
        var naLotacao = (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/lotacao"))).GetProperty("data").GetProperty("pastos")
            .EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == c.Pasto).GetProperty("medida").GetString()!;
        foreach (var trecho in new[] { "rente ao chão", "cobre pouco do chão", "seco" })
            Assert.Contains(trecho, naLotacao, StringComparison.Ordinal);

        // Da fila antiga do celular ("Joelho", sem cobertura nem estado): a altura vale, pede o resto
        var antiga = await cliente.PostAsync($"{rota}/medidas", Formulario(("data", hoje), ("altura", "Joelho"), ("envio", Guid.NewGuid().ToString())));
        Assert.Equal(HttpStatusCode.BadRequest, antiga.StatusCode);
        var camposAntiga = (await CorpoAsync(antiga)).GetProperty("campos");
        Assert.False(camposAntiga.TryGetProperty("altura", out _), camposAntiga.ToString());
        Assert.True(camposAntiga.TryGetProperty("cobertura", out _) && camposAntiga.TryGetProperty("estado", out _), camposAntiga.ToString());

        var semAltura = Formulario(("data", hoje));
        var arquivo = new ByteArrayContent([1, 2, 3]);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        semAltura.Add(arquivo, "foto", "nota.pdf");
        var erro = await cliente.PostAsync($"{rota}/medidas", semAltura);
        Assert.Equal(HttpStatusCode.BadRequest, erro.StatusCode);
        var campos = (await CorpoAsync(erro)).GetProperty("campos");
        Assert.True(campos.TryGetProperty("altura", out _), campos.ToString());
        Assert.True(campos.TryGetProperty("foto", out _), campos.ToString());

        var corte = await cliente.PostAsync($"{rota}/cortes", Formulario(("data", hoje), ("peso", "muito")));
        Assert.Equal(HttpStatusCode.BadRequest, corte.StatusCode);
        Assert.True((await CorpoAsync(corte)).GetProperty("campos").TryGetProperty("peso", out _));
        var bom = await CorpoAsync(await cliente.PostAsync($"{rota}/cortes", Formulario(("data", hoje), ("peso", "1,25"))));
        Assert.True(bom.GetProperty("success").GetBoolean(), bom.ToString());
    }

    [FatoComApi]
    public async Task Vedacao_ComGadoNoPastoNaoVeda_VedacaoQueNaoExiste404()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}/vedacao";

        var comGado = await cliente.PostAsJsonAsync(rota, new { desde = c.Hoje, dias = "60" });
        Assert.Equal(HttpStatusCode.BadRequest, comGado.StatusCode);
        Assert.NotEmpty((await CorpoAsync(comGado)).GetProperty("campos").EnumerateObject());
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync($"{rota}/999999/liberar", null)).StatusCode);
    }

    [FatoComApi]
    public async Task Saidas_ErroNaResposta_EDepoisVoltaPreenchido()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/areas/{c.Pasto}/saidas";
        var mesPassado = c.Hoje.AddMonths(-2);

        var errada = await cliente.PutAsJsonAsync(rota, new { respostas = new object[] { new { mes = 13, ano = mesPassado.Year, parte = "Meio" } } });
        Assert.Equal(HttpStatusCode.BadRequest, errada.StatusCode);
        Assert.True((await CorpoAsync(errada)).GetProperty("campos").TryGetProperty("respostas.0", out _));

        var certa = await cliente.PutAsJsonAsync(rota, new
        {
            respostas = new object[] { new { mes = mesPassado.Month, ano = mesPassado.Year, parte = "Meio" }, new { naoLembro = true } },
        });
        Assert.Equal(HttpStatusCode.OK, certa.StatusCode);
        var saidas = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("respostas");
        Assert.Equal(3, saidas.GetArrayLength());
        Assert.Equal(mesPassado.Month, saidas[0].GetProperty("mes").GetInt32());
    }
}
