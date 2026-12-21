using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Teste que sobe a API inteira contra um PostgreSQL com PostGIS. Roda quando <c>REBROTA_TESTE_BANCO</c> aponta para
/// um servidor onde o usuário pode criar bancos (o do docker compose:
/// <c>Host=localhost;Username=rebrota;Password=rebrota_dev;Database=postgres</c>); sem ela, aparece como pulado.
/// </summary>
public sealed class FatoComApiAttribute : FactAttribute
{
    public const string Variavel = "REBROTA_TESTE_BANCO";

    public FatoComApiAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variavel)))
            Skip = $"Defina {Variavel} para rodar os testes da API com o banco (PostgreSQL + PostGIS).";
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoApi : ICollectionFixture<ApiDeTeste>
{
    public const string Nome = "api";
}

/// <summary>
/// Um banco novo, a API de verdade em memória (as migrations são aplicadas pela própria API ao subir, como em
/// produção) e ajudas para criar pessoas, fazendas e áreas. Apagado no fim.
/// </summary>
public sealed class ApiDeTeste : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Senha = "Senha-de-teste-1";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _nome = $"rebrota_api_teste_{Guid.NewGuid():N}";
    private string? _conexao;
    private int _fazendas;

    public FabricaConexao Fabrica { get; private set; } = null!;

    /// <summary>O SICAR dos testes: nenhum teste pergunta ao cadastro oficial de verdade.</summary>
    public SicarDeTeste Sicar { get; } = new();

    /// <summary>O e-mail dos testes: nada sai de verdade, e o código da segunda etapa fica à mão.</summary>
    public EmailDeTeste Email { get; } = new();

    public PushDeTeste Push { get; } = new();

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable(FatoComApiAttribute.Variavel) is not { Length: > 0 } servidor) return;
        await using (var admin = new NpgsqlConnection(servidor))
        {
            await admin.OpenAsync();
            await admin.ExecuteAsync($"CREATE DATABASE {_nome}");
        }
        _conexao = new NpgsqlConnectionStringBuilder(servidor) { Database = _nome }.ConnectionString;
        // Sobe a API (e aplica as migrations) antes do primeiro teste
        _ = Services;
        Fabrica = new FabricaConexao(NpgsqlDataSource.Create(_conexao));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testes");
        builder.UseSetting("ConnectionStrings:Rebrota", _conexao);
        builder.UseSetting("Tokens:Chave", "chave-dos-testes-com-mais-de-trinta-e-dois-caracteres");
        builder.UseSetting("RateLimit:PublicoPorMinuto", "1000");
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IClienteSicar>(Sicar);
            s.AddSingleton<IEnvioDeEmail>(Email);
            s.AddSingleton<IEnvioDePush>(Push);
            s.AddSingleton<Rebrota.Api.Infrastructure.Prints.ILeitorDeImagem, LeitorDeTeste>();
        });
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (_conexao is null) return;
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable(FatoComApiAttribute.Variavel));
        await admin.OpenAsync();
        await admin.ExecuteAsync($"DROP DATABASE IF EXISTS {_nome} WITH (FORCE)");
    }

    /// <summary>Uma pessoa com a senha <see cref="Senha"/> (login novo a cada chamada).</summary>
    public async Task<(Guid Id, string Login)> PessoaAsync(Perfil perfil = Perfil.Produtor, bool suporte = false, bool trocarSenha = false)
    {
        var login = $"71{Random.Shared.Next(100_000_000, 999_999_999)}";
        var id = (await new RepositorioUsuarios(Fabrica).CriarAsync("Pessoa de teste", login, perfil, Senhas.GerarHash(Senha), trocarSenha))!.Value;
        if (suporte)
        {
            // Como no console do banco (migração 0118): a marca só muda com a liberação na mesma transação
            await using var conexao = await Fabrica.AbrirAsync();
            await using var transacao = await conexao.BeginTransactionAsync();
            await conexao.ExecuteAsync("SET LOCAL rebrota.mudar_suporte = 'sim'", transaction: transacao);
            await conexao.ExecuteAsync("UPDATE usuario SET suporte = true WHERE id = @id", new { id }, transacao);
            await transacao.CommitAsync();
        }
        return (id, login);
    }

    /// <summary>
    /// Um código de convite do "Criar meu acesso", gerado por um suporte de teste (como o painel faz), já no formato de
    /// mostrar. <paramref name="vence"/>: quanto tempo vale a partir de agora (padrão, 30 dias).
    /// </summary>
    public async Task<string> ConviteAsync(string? email = null, int usos = 1, TimeSpan? vence = null)
    {
        var (suporte, _) = await PessoaAsync(Perfil.Admin, suporte: true);
        var codigo = RegrasConvite.Gerar();
        var normalizado = RegrasConvite.Normalizar(codigo)!;
        var agora = DateTimeOffset.UtcNow;
        await using var conexao = await Fabrica.AbrirAsync();
        // Gravado direto para poder nascer já vencido (o criado_em fica antes do vencimento)
        await conexao.ExecuteAsync("""
            INSERT INTO convite (codigo_hash, final, email, usos_maximos, expira_em, criado_em, criado_por)
            VALUES (@hash, @final, @email, @usos, @expira, @criado, @suporte)
            """, new
        {
            hash = RegrasConvite.Hash(normalizado), final = RegrasConvite.Final(normalizado), email, usos,
            expira = agora + (vence ?? TimeSpan.FromDays(30)), criado = agora.AddDays(-60), suporte,
        });
        return codigo;
    }

    /// <summary>
    /// Cliente sem login vindo de um IP só dele (pelo X-Forwarded-For, que a API respeita atrás do proxy): os freios por IP
    /// do cadastro não se misturam entre os testes.
    /// </summary>
    public HttpClient ClienteDeFora()
    {
        var cliente = CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}");
        return cliente;
    }

    /// <summary>Uma fazenda com duas áreas (pasto e caatinga), cada fazenda num lugar diferente do mapa.</summary>
    public async Task<(Guid Fazenda, Guid Pasto, Guid Caatinga)> FazendaAsync(Guid dono)
    {
        var deslocamento = Interlocked.Increment(ref _fazendas) * 0.1;
        var x = -41.71 + deslocamento;
        await using var conexao = await Fabrica.AbrirAsync();
        var fazenda = await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom) VALUES ('Fazenda Boa Vista', 'Jacobina', 'BA', @dono, ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { dono, geom = Retangulo(x, -12.51, x + 0.02, -12.49) });
        async Task<Guid> Area(string nome, string tipo, string geom) => await conexao.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom) VALUES (@fazenda, @nome, @nome, @tipo, ST_GeomFromText(@geom, 4674))
            RETURNING id
            """, new { fazenda, nome, tipo, geom });
        var pasto = await Area("Manga de baixo", "pasto", Retangulo(x, -12.51, x + 0.015, -12.49));
        var caatinga = await Area("Caatinga", "caatinga", Retangulo(x + 0.015, -12.51, x + 0.02, -12.49));
        return (fazenda, pasto, caatinga);
    }

    private static string Retangulo(double x1, double y1, double x2, double y2) => FormattableString.Invariant(
        $"MULTIPOLYGON((({x1} {y1},{x2} {y1},{x2} {y2},{x1} {y2},{x1} {y1})))");

    /// <summary>
    /// Cliente já com o token de acesso de quem entrou. Quem tem e-mail passa pela etapa do código (pego no
    /// <see cref="Email"/> dos testes, para o e-mail da conta).
    /// </summary>
    public async Task<HttpClient> EntrarAsync(string login)
    {
        var cliente = CreateClient();
        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/entrar", new { login, senha = Senha });
        resposta.EnsureSuccessStatusCode();
        var dados = (await resposta.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("data");
        if (dados.GetProperty("verificacao") is { ValueKind: JsonValueKind.Object } etapa)
        {
            var email = (await new RepositorioUsuarios(Fabrica).ObterPorLoginAsync(login))!.Email!;
            var verificada = await cliente.PostAsJsonAsync("/api/v1/auth/verificar",
                new { tokenVerificacao = etapa.GetProperty("tokenVerificacao").GetString(), codigo = Email.UltimoCodigo(email) });
            verificada.EnsureSuccessStatusCode();
            dados = (await verificada.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("data");
        }
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            dados.GetProperty("sessao").GetProperty("tokenAcesso").GetString());
        return cliente;
    }
}
