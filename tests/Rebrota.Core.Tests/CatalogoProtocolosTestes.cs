using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// O catálogo de protocolos da área técnica: o recorte que cada fazenda vê pelo que o dono cria, a validação do
/// formulário (sem semanas é orientação) e o que a pessoa cria lido do banco.
/// </summary>
public class CatalogoProtocolosTestes
{
    private static ModeloProtocolo Modelo(string nome, Criacao[] para, bool orientacao = false, bool publicado = true, int ordem = 10) =>
        new(1, nome, FaseProtocolo.Outra, para, orientacao ? [] : [new SemanaProtocolo(1, 0.1m, 0.1m)], "À vontade no cocho.", null, null,
            "Embrapa", null, false, null, publicado, ordem, null);

    private static FormModeloProtocolo Form(string? nome = "Sal proteinado", string[]? para = null, (string?, string?)[]? semanas = null,
        string? link = null, string? ordem = null, string? cuidados = null) =>
        new(nome, "outra", para ?? ["corte"], "À vontade no cocho.", cuidados, null, "Embrapa Semiárido, 2011", link, true, null, true, ordem,
            semanas ?? [("0,1", null)]);

    [Fact]
    public void Serve_SemResposta_ServeParaTodos()
    {
        var ovelhas = Modelo("Mistura", [Criacao.Ovinos, Criacao.Caprinos]);
        Assert.True(ovelhas.Serve([]));
        Assert.True(ovelhas.Serve([Criacao.Corte, Criacao.Caprinos]));
        Assert.False(ovelhas.Serve([Criacao.Corte, Criacao.Leite]));
    }

    [Fact]
    public void ParaFazenda_SoPublicados_DoQueCria_SemOsQueJaTem_OrientacoesSempre()
    {
        var catalogo = new[]
        {
            Modelo("Semiconfinamento", [Criacao.Corte], ordem: 30),
            Modelo("Recria", [Criacao.Corte], ordem: 20),
            Modelo("Mistura múltipla", [Criacao.Ovinos]),
            Modelo("Rascunho", [Criacao.Corte], publicado: false),
            Modelo("Palma", [Criacao.Corte, Criacao.Ovinos], orientacao: true),
            Modelo("Creep", [Criacao.Ovinos], orientacao: true),
        };

        var corte = ServicoCatalogoProtocolos.ParaFazenda(catalogo, [Criacao.Corte], [" recria "]);

        Assert.Equal(["Semiconfinamento"], corte.Modelos.Select(m => m.Nome));
        Assert.Equal(["Palma"], corte.Orientacoes.Select(m => m.Nome));

        var todos = ServicoCatalogoProtocolos.ParaFazenda(catalogo, [], []);
        Assert.Equal(["Mistura múltipla", "Recria", "Semiconfinamento"], todos.Modelos.Select(m => m.Nome));
        Assert.Equal(2, todos.Orientacoes.Count);
    }

    [Fact]
    public void Validar_ModeloComSemanas()
    {
        var (dados, semanas, erros) = ServicoCatalogoProtocolos.Validar(Form(semanas: [("0,1", null), ("0,3", "0,5")], cuidados: "  "));

        Assert.Empty(erros);
        Assert.NotNull(dados);
        Assert.Equal(FaseProtocolo.Outra, dados.Fase);
        Assert.Equal([Criacao.Corte], dados.Para);
        Assert.Null(dados.Cuidados);
        Assert.Null(dados.FonteLink);
        Assert.Equal(100, dados.Ordem);
        Assert.Equal([new SemanaProtocolo(1, 0.1m, 0.1m), new SemanaProtocolo(2, 0.3m, 0.5m)], semanas);
    }

    [Fact]
    public void Validar_SemSemanas_EhOrientacao()
    {
        var (dados, semanas, erros) = ServicoCatalogoProtocolos.Validar(Form(semanas: [(null, null), ("", "")]));

        Assert.Empty(erros);
        Assert.NotNull(dados);
        Assert.Empty(semanas);
    }

    [Fact]
    public void Validar_Erros()
    {
        var (dados, _, erros) = ServicoCatalogoProtocolos.Validar(
            Form(nome: "", para: ["boi"], link: "http://www.embrapa.br", ordem: "-1") with { Fase = "nada", Fonte = " ", ComoDar = null });

        Assert.Null(dados);
        Assert.Contains("Nome", erros.Keys);
        Assert.Contains("Fase", erros.Keys);
        Assert.Contains("Para", erros.Keys);
        Assert.Contains("ComoDar", erros.Keys);
        Assert.Contains("Fonte", erros.Keys);
        Assert.Contains("FonteLink", erros.Keys);
        Assert.Contains("Ordem", erros.Keys);
    }

    [Fact]
    public void CriaDoRebanho_PelaFinalidadeEPelaCategoria()
    {
        Assert.Equal([Criacao.Corte], ServicoCatalogoProtocolos.CriaDoRebanho(
            [(CategoriaLote.Garrote, FinalidadeLote.Corte), (CategoriaLote.Boi, FinalidadeLote.Corte), (CategoriaLote.Misto, FinalidadeLote.Corte)]));
        Assert.Equal([Criacao.Leite, Criacao.Ovinos, Criacao.Caprinos], ServicoCatalogoProtocolos.CriaDoRebanho(
            [(CategoriaLote.Cabra, FinalidadeLote.Corte), (CategoriaLote.Vaca, FinalidadeLote.Leite), (CategoriaLote.Ovelha, FinalidadeLote.Corte)]));
        Assert.Empty(ServicoCatalogoProtocolos.CriaDoRebanho([(CategoriaLote.Outro, FinalidadeLote.Corte)]));
    }

    [Fact]
    public void Usuario_Criacoes_IgnoraDesconhecidos()
    {
        var usuario = new Usuario { Cria = ["ovinos", "boi", "corte"] };
        Assert.Equal([Criacao.Ovinos, Criacao.Corte], usuario.Criacoes);
    }
}

/// <summary>
/// No banco: o catálogo semeado pela migração (com as fontes), as regras da tabela, a correção e o acesso por convite
/// (o pedido entra em análise, não abre sessão e só o admin aprova ou recusa).
/// </summary>
public sealed class CatalogoProtocolosNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioModelosProtocolo Catalogo => new(banco.Fabrica);
    private RepositorioUsuarios Usuarios => new(banco.Fabrica);

    private async Task<Guid> AdminAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        return await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Admin', @login, 'x', 'admin') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
    }

    [FatoComBanco]
    public async Task Semente_TemOsNoveComFonte_ESemanasValidas()
    {
        var catalogo = await Catalogo.ListarAsync(soPublicados: true);
        var semente = catalogo.Where(m => m.Ordem <= 90).ToList();

        Assert.True(semente.Count >= 9);
        Assert.All(semente, m => Assert.False(string.IsNullOrWhiteSpace(m.Fonte)));
        Assert.All(semente.Where(m => m.FonteLink is not null), m => Assert.StartsWith("https://", m.FonteLink));
        Assert.Equal(4, semente.Count(m => !m.Orientacao));
        Assert.All(semente.Where(m => !m.Orientacao), m => Assert.Empty(ServicoProtocolo.Validar(m.Nome, [.. m.Semanas.Select(s => ((string?)s.PctMin.ToString(Numeros.PtBr), (string?)s.PctMax.ToString(Numeros.PtBr)))], []).Erros));

        var sal = Assert.Single(semente, m => m.Nome == "Sal proteinado na seca");
        Assert.Equal(Enum.GetValues<Criacao>(), sal.Para.Order());
        var semi = Assert.Single(semente, m => m.Nome.StartsWith("Ração de semiconfinamento", StringComparison.Ordinal));
        Assert.True(semi.AValidar);
        Assert.NotNull(semi.AvisoRegiao);
        Assert.Contains(semente, m => m.Nome == "Sistema Santa Luzia" && m.Orientacao && m.AvisoRegiao is not null);
    }

    [FatoComBanco]
    public async Task Criar_Corrigir_NomeRepetido_ERegrasDoBanco()
    {
        var admin = await AdminAsync();
        var nome = $"Teste {Guid.NewGuid():N}"[..30];
        var dados = new DadosModeloProtocolo(nome, FaseProtocolo.Recria, [Criacao.Leite], "No cocho.", null, null, "Embrapa Gado de Leite", null,
            true, "conferir", false, 500);

        var id = await Catalogo.CriarAsync(dados, [new SemanaProtocolo(1, 0.2m, 0.2m)], admin);
        Assert.NotNull(id);
        Assert.Null(await Catalogo.CriarAsync(dados with { Nome = nome.ToUpperInvariant() }, [], admin));
        Assert.DoesNotContain(await Catalogo.ListarAsync(soPublicados: true), m => m.Id == id);

        Assert.True(await Catalogo.CorrigirAsync(id.Value, dados with { Publicado = true }, [], admin));
        var corrigido = await Catalogo.ObterAsync(id.Value);
        Assert.NotNull(corrigido);
        Assert.True(corrigido.Orientacao);
        Assert.NotNull(corrigido.AtualizadoEm);
        Assert.Contains(await Catalogo.ListarAsync(soPublicados: true), m => m.Id == id);

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE protocolo_modelo SET para = '{boi}' WHERE id = @id", new { id }));
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("INSERT INTO protocolo_modelo_semana (modelo_id, semana, pct_min, pct_max) VALUES (@id, 1, 0.5, 0.3)", new { id }));
        await Assert.ThrowsAsync<PostgresException>(() =>
            c.ExecuteAsync("UPDATE protocolo_modelo SET fonte_link = 'http://x.com' WHERE id = @id", new { id }));
    }

    [FatoComBanco]
    public async Task Pedido_EmAnalise_NaoAbreSessao_AdminDecide()
    {
        var admin = await AdminAsync();
        var login = $"{Guid.NewGuid():N}@teste.com";
        var id = await Usuarios.CriarPedidoAsync("Maria", login, null, "x", [Criacao.Caprinos, Criacao.Caprinos]);
        Assert.NotNull(id);

        var pedido = await Usuarios.ObterAsync(id.Value);
        Assert.NotNull(pedido);
        Assert.Equal(AcessoConta.EmAnalise, pedido.Acesso);
        Assert.Equal([Criacao.Caprinos], pedido.Criacoes);
        Assert.Null(await Usuarios.ValidarSessaoAsync(id.Value, pedido.Carimbo));
        Assert.Contains(await Usuarios.PedidosDeAcessoAsync(), u => u.Id == id);
        Assert.DoesNotContain(await Usuarios.ListarAsync(), u => u.Id == id);

        Assert.True(await Usuarios.DecidirAcessoAsync(id.Value, aprovar: false, admin));
        Assert.False(await Usuarios.DecidirAcessoAsync(id.Value, aprovar: false, admin));
        Assert.Equal(AcessoConta.Recusado, (await Usuarios.ObterAsync(id.Value))!.Acesso);

        Assert.True(await Usuarios.DecidirAcessoAsync(id.Value, aprovar: true, admin));
        var aprovado = await Usuarios.ObterAsync(id.Value);
        Assert.NotNull(aprovado);
        Assert.Equal(AcessoConta.Aprovado, aprovado.Acesso);
        Assert.NotNull(aprovado.AcessoDecididoEm);
        Assert.NotNull(await Usuarios.ValidarSessaoAsync(id.Value, aprovado.Carimbo));
        Assert.False(await Usuarios.DecidirAcessoAsync(id.Value, aprovar: false, admin));

        await Usuarios.SalvarCriaAsync(id.Value, [Criacao.Leite, Criacao.Corte]);
        Assert.Equal([Criacao.Leite, Criacao.Corte], (await Usuarios.ObterAsync(id.Value))!.Criacoes);
    }

    [FatoComBanco]
    public async Task Banco_RecusaEmAnaliseComDecisao_ERecusadoSemDecisao()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO usuario (nome, login, senha_hash, perfil, acesso) VALUES ('X', @login, 'x', 'produtor', 'recusado')",
            new { login = Guid.NewGuid().ToString("N") }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO usuario (nome, login, senha_hash, perfil, acesso, acesso_decidido_em) VALUES ('X', @login, 'x', 'produtor', 'em_analise', now())",
            new { login = Guid.NewGuid().ToString("N") }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(
            "INSERT INTO usuario (nome, login, senha_hash, perfil, cria) VALUES ('X', @login, 'x', 'produtor', '{boi}')",
            new { login = Guid.NewGuid().ToString("N") }));
    }
}
