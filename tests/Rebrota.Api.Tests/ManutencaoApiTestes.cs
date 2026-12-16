using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Tests;

/// <summary>A manutenção: cadastrar (com a compra), a ficha (problema, reparo, medidas, levar, foto), o vaqueiro sem valores e os equipamentos.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class ManutencaoApiTestes(ApiDeTeste api)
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
    public async Task Cadastrar_ComACompraParecidaLigaADespesa()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/manutencao";
        await new RepositorioDespesas(api.Fabrica).LancarAsync(c.Fazenda, CategoriaDespesa.Compras, "Bebedouro", 500, c.Hoje, null, c.Dono);

        var form = (await CorpoAsync(await cliente.GetAsync($"{rota}/nova"))).GetProperty("data");
        Assert.True(form.GetProperty("veDinheiro").GetBoolean());
        // Os dois pastos e a represa, como no protótipo
        Assert.Equal(3, form.GetProperty("pastos").GetArrayLength());

        var errado = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { nome = "" }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("tipo", out _), errado.ToString());
        Assert.True(errado.GetProperty("campos").TryGetProperty("nome", out _), errado.ToString());

        var nova = new { tipo = "Bebedouro", nome = "Bebedouro da sede", area = c.Pasto, litros = "1000", compra = "500", compraDia = c.Hoje, envio = Guid.NewGuid() };
        var pergunta = await CorpoAsync(await cliente.PostAsJsonAsync(rota, nova));
        var parecida = long.Parse(pergunta.GetProperty("campos").GetProperty("parecida").GetString()!, CultureInfo.InvariantCulture);
        Assert.True(pergunta.GetProperty("campos").TryGetProperty("escolhaCompra", out _), pergunta.ToString());

        var cadastrou = (await CorpoAsync(await cliente.PostAsJsonAsync(rota,
            new { nova.tipo, nova.nome, nova.area, nova.litros, nova.compra, nova.compraDia, nova.envio, escolhaCompra = "ligar", parecida }))).GetProperty("data");
        var estrutura = cadastrou.GetProperty("id").GetString();
        Assert.EndsWith("?nova=true", cadastrou.GetProperty("link").GetProperty("endereco").GetString());
        var ficha = (await CorpoAsync(await cliente.GetAsync($"{rota}/{estrutura}"))).GetProperty("data");
        Assert.Equal(parecida, Assert.Single(ficha.GetProperty("compras").EnumerateArray()).GetProperty("id").GetInt64());
        Assert.Equal(JsonValueKind.Null, ficha.GetProperty("agua").ValueKind);
        Assert.Contains("estrutura=", ficha.GetProperty("linkCompra").GetString(), StringComparison.Ordinal);
    }

    [FatoComApi]
    public async Task Ficha_ProblemaReparoMedidasLevarETirar_VaqueiroSemValores()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/manutencao/{c.Estrutura}";

        var ficha = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data");
        var situacao = ficha.GetProperty("situacao");
        Assert.Equal(2, situacao.GetProperty("afetados").GetInt32());
        Assert.Equal(8, situacao.GetProperty("emUso").GetInt32());
        Assert.Contains(ficha.GetProperty("levar").GetProperty("pastos").EnumerateArray(), p => p.GetProperty("valor").GetString() == $"p{c.Caatinga}");
        var foto = await cliente.GetAsync(ficha.GetProperty("historico")[0].GetProperty("linkFoto").GetString());
        Assert.Equal("image/jpeg", foto.Content.Headers.ContentType?.MediaType);

        // O custo igual a uma despesa já lançada (o vermífugo de R$ 80) avisa antes de contar duas vezes
        var aviso = await CorpoAsync(await cliente.PostAsync($"{rota}/ocorrencias", Formulario(("tipo", "Reparo"), ("descricao", "Troquei as tábuas"),
            ("custo", "80"), ("data", c.Hoje.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))));
        Assert.True(aviso.GetProperty("campos").TryGetProperty("outroGasto", out _), aviso.ToString());
        var reparo = await CorpoAsync(await cliente.PostAsync($"{rota}/ocorrencias", Formulario(("tipo", "Reparo"), ("descricao", "Troquei as tábuas"),
            ("data", c.Hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("envio", Guid.NewGuid().ToString()))));
        Assert.Contains("resolvidos", reparo.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        Assert.True((await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("situacao").GetProperty("emOrdem").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/medidas", new { quantidade = "12", comprimento = "1" })).StatusCode);
        var levou = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/mudancas",
            new { quantos = "4", destino = $"p{c.Caatinga}", nomeNovo = "Cochos da caatinga", dia = c.Hoje, envio = Guid.NewGuid() }));
        Assert.True(levou.GetProperty("success").GetBoolean(), levou.ToString());
        Assert.Equal("8", (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("quantidade").GetString());

        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = (await CorpoAsync(await (await api.EntrarAsync(login)).GetAsync(rota))).GetProperty("data");
        Assert.False(doVaqueiro.GetProperty("veDinheiro").GetBoolean());
        Assert.Equal(JsonValueKind.Null, doVaqueiro.GetProperty("linkCompra").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/ocorrencias/{c.Ocorrencia}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/ocorrencias/{c.Ocorrencia}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.PostAsync($"{rota}/tirar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync(rota)).StatusCode);
    }

    [FatoComApi]
    public async Task CarroPipa_NaCisterna_EntraNosGastos_NivelViraMedicao_VaqueiroSemValor()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var manutencao = new RepositorioManutencao(api.Fabrica);
        var cisterna = await manutencao.CriarEstruturaAsync(c.Fazenda, TipoEstrutura.Cisterna, "Cisterna da casa", null, null, null, c.Dono);
        await manutencao.SalvarAguaAsync(c.Fazenda, cisterna, 16000, null, []);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/manutencao/{cisterna}";
        var relatorio = $"/api/v1/fazendas/{c.Fazenda}/custos/relatorio?ano={c.Hoje.Year}";
        var antes = (await CorpoAsync(await cliente.GetAsync(relatorio))).GetProperty("data").GetProperty("despesas").GetDecimal();

        // Mais do que cabe na cisterna, e o nível fora da escala
        var errado = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/carros-pipa", new { data = c.Hoje, litros = "20000", nivel = 33 }));
        Assert.True(errado.GetProperty("campos").TryGetProperty("litros", out _), errado.ToString());
        Assert.True(errado.GetProperty("campos").TryGetProperty("nivel", out _), errado.ToString());
        // O valor igual a uma despesa já lançada (o vermífugo de R$ 80) avisa antes de contar duas vezes
        var aviso = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/carros-pipa", new { data = c.Hoje.AddDays(-3), litros = "8000", valor = "80" }));
        Assert.True(aviso.GetProperty("campos").TryGetProperty("outroGasto", out _), aviso.ToString());

        var envio = Guid.NewGuid();
        var pipa = new { data = c.Hoje, litros = "16.000", valor = "350", nivel = 100, envio };
        var salvo = await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/carros-pipa", pipa));
        Assert.True(salvo.GetProperty("success").GetBoolean(), salvo.ToString());
        Assert.Contains("16.000 litros", salvo.GetProperty("data").GetProperty("detalhe").GetString(), StringComparison.Ordinal);
        // O celular reenviou: não lança de novo
        Assert.True((await CorpoAsync(await cliente.PostAsJsonAsync($"{rota}/carros-pipa", pipa))).GetProperty("data").GetProperty("jaRegistrado").GetBoolean());

        var agua = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("agua");
        var lancado = Assert.Single(agua.GetProperty("carrosPipa").EnumerateArray());
        Assert.Equal((16000, 350m), (lancado.GetProperty("litros").GetInt32(), lancado.GetProperty("valor").GetDecimal()));
        Assert.Contains("R$ 350,00", agua.GetProperty("resumoDosCarrosPipa").GetString(), StringComparison.Ordinal);
        Assert.Equal(100, Assert.Single(agua.GetProperty("medicoes").EnumerateArray()).GetProperty("nivelPct").GetInt32());
        Assert.Equal(antes + 350, (await CorpoAsync(await cliente.GetAsync(relatorio))).GetProperty("data").GetProperty("despesas").GetDecimal());

        // O vaqueiro lança os litros (o valor que mandar é ignorado) e não vê valor
        var (vaqueiro, login) = await api.PessoaAsync();
        await new RepositorioEquipe(api.Fabrica).AdicionarAsync(c.Fazenda, vaqueiro, PapelEquipe.Vaqueiro, c.Dono);
        var doVaqueiro = await api.EntrarAsync(login);
        Assert.True((await CorpoAsync(await doVaqueiro.PostAsJsonAsync($"{rota}/carros-pipa", new { data = c.Hoje, litros = "8000", valor = "200" })))
            .GetProperty("success").GetBoolean());
        var vista = (await CorpoAsync(await doVaqueiro.GetAsync(rota))).GetProperty("data").GetProperty("agua");
        Assert.All(vista.GetProperty("carrosPipa").EnumerateArray(), p => Assert.Equal(JsonValueKind.Null, p.GetProperty("valor").ValueKind));
        Assert.DoesNotContain("R$", vista.GetProperty("resumoDosCarrosPipa").GetString(), StringComparison.Ordinal);
        Assert.Equal(antes + 350, (await CorpoAsync(await cliente.GetAsync(relatorio))).GetProperty("data").GetProperty("despesas").GetDecimal());

        // Cocho não recebe carro-pipa; excluir tira das contas
        Assert.Equal(HttpStatusCode.NotFound,
            (await cliente.PostAsJsonAsync($"/api/v1/fazendas/{c.Fazenda}/manutencao/{c.Estrutura}/carros-pipa", new { data = c.Hoje, litros = "8000" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.DeleteAsync($"{rota}/carros-pipa/{lancado.GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.DeleteAsync($"{rota}/carros-pipa/{lancado.GetProperty("id").GetInt64()}")).StatusCode);
        Assert.Equal(antes, (await CorpoAsync(await cliente.GetAsync(relatorio))).GetProperty("data").GetProperty("despesas").GetDecimal());
    }

    [FatoComApi]
    public async Task Equipamentos_CadastrarRepetidoTirar_SuporteNaTrilha()
    {
        var c = await Cenario.MontarAsync(api);
        var cliente = await api.EntrarAsync(c.LoginDono);
        var rota = $"/api/v1/fazendas/{c.Fazenda}/manutencao/equipamentos";

        var repetido = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { nome = "Trator", tipo = "Trator" }));
        Assert.True(repetido.GetProperty("campos").TryGetProperty("nome", out _), repetido.ToString());
        var moto = await CorpoAsync(await cliente.PostAsJsonAsync(rota, new { nome = "Moto do vaqueiro", tipo = "Moto", combustivel = "Gasolina", consumo = "35" }));
        Assert.True(moto.GetProperty("success").GetBoolean(), moto.ToString());
        var lista = (await CorpoAsync(await cliente.GetAsync(rota))).GetProperty("data").GetProperty("equipamentos");
        Assert.Contains(lista.EnumerateArray(), e => e.GetProperty("detalhe").GetString() == "Trator · diesel · 8 km com 1 litro");
        Assert.Equal(HttpStatusCode.OK, (await cliente.PutAsJsonAsync($"{rota}/{c.Equipamento}/lista", new { ativo = false })).StatusCode);
        Assert.Equal(1, (await CorpoAsync(await cliente.GetAsync($"/api/v1/fazendas/{c.Fazenda}/manutencao"))).GetProperty("data").GetProperty("equipamentos")
            .GetInt32());

        var (_, suporte) = await api.PessoaAsync(Perfil.Admin, suporte: true);
        Assert.Equal(HttpStatusCode.OK, (await (await api.EntrarAsync(suporte)).PutAsJsonAsync($"{rota}/{c.Equipamento}/lista", new { ativo = true })).StatusCode);
        await using var conexao = await api.Fabrica.AbrirAsync();
        var trilha = (await conexao.QueryAsync<string>("SELECT descricao FROM evento_suporte WHERE usuario_id = @dono", new { dono = c.Dono })).ToList();
        Assert.Contains(trilha, t => t.Contains("tirou ou voltou um equipamento da fazenda", StringComparison.Ordinal));
    }
}
