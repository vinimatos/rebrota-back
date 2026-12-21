using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Configurations;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Database;
using Rebrota.Api.Infrastructure.Http;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

// Um par novo de chaves do aviso com o app fechado (Web Push): mostra e sai, sem subir a API nem abrir o banco.
// As duas vão para os segredos do servidor (WebPush__ChavePublica e WebPush__ChavePrivada), nunca para o appsettings.
if (args is ["gerar-chaves-push"])
{
    var (publica, privada) = ConfiguracaoWebPush.GerarChaves();
    Console.WriteLine($"WebPush__ChavePublica={publica}");
    Console.WriteLine($"WebPush__ChavePrivada={privada}");
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Hospedagens como o Render informam a porta na variável PORT
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } porta)
    builder.WebHost.UseUrls($"http://0.0.0.0:{porta}");

// Neon: cole a URL do painel (postgresql://…?sslmode=require) em ConnectionStrings__Rebrota. Nunca no appsettings.
var stringConexao = StringConexao.Normalizar(builder.Configuration.GetConnectionString("Rebrota")
    ?? throw new InvalidOperationException(
        "Configure a conexão 'ConnectionStrings:Rebrota' (user-secrets, appsettings.Development.json ou a variável ConnectionStrings__Rebrota)."));

// ======================================================
// SERVIÇOS
// ======================================================
builder.Services
    .AddBanco(stringConexao)
    .AddRepositorios()
    .AddRegrasDoCore(builder.Configuration)
    .AddAplicacao()
    .AddEmail(builder.Configuration)
    .AddWebPush(builder.Configuration)
    .AddMercado(builder.Configuration)
    .AddRotinas(builder.Configuration)
    .AddConsultaCar()
    .AddAutenticacao(builder.Configuration)
    .AddRateLimitConfig(builder.Configuration)
    .AddSwaggerConfig();

// MediatR: a licença vem do ambiente (MediatR__LicenseKey), nunca do repositório. Sem ela, funciona e avisa no log.
builder.Services.AddMediatR(cfg =>
{
    cfg.LicenseKey = builder.Configuration["MediatR:LicenseKey"];
    cfg.RegisterServicesFromAssembly(typeof(Program).Assembly);
    cfg.AddOpenBehavior(typeof(TipoErroBehavior<,>));
});

builder.Services.AddControllers(opcoes =>
{
    opcoes.Filters.Add<TipoErroResultFilter>();
    opcoes.Filters.Add<SenhaTemporariaFilter>();
    opcoes.Filters.Add<TermoDeUsoFilter>();
    opcoes.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
    opcoes.ModelBinderProviders.Insert(0, new EnumSoPeloNomeNaRota());
})
.ConfigureApiBehaviorOptions(opcoes =>
{
    // Erro de leitura do JSON no mesmo envelope das outras respostas, sem nome de tipo .NET
    opcoes.InvalidModelStateResponseFactory = contexto =>
    {
        var campos = contexto.ModelState
            .Where(e => e.Value is { Errors.Count: > 0 })
            .ToDictionary(e => e.Key.StartsWith("$.", StringComparison.Ordinal) ? e.Key[2..] : e.Key, _ => "Formato inválido.");
        return new BadRequestObjectResult(BaseResult<object>.CreateFailure(campos, "Confira os campos."));
    };
})
.AddJsonOptions(o =>
{
    // Enum só pelo nome (papel, perfil, tudo): número e vírgula recusados. O segundo fica só para o Swagger descrever
    // os enums como texto; o primeiro já responde por todos
    o.JsonSerializerOptions.Converters.Add(new EnumSoPeloNome());
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
});

// CORS: os endereços do front (web) vêm de Cors:Origens ("https://app.rebrota.com.br,https://..."). O app nativo
// (Capacitor) chama de "capacitor://localhost" e "https://localhost", que entram na lista quando configurados.
var origens = (builder.Configuration["Cors:Origens"] ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
if (builder.Environment.IsDevelopment())
    origens = [.. origens, "http://localhost:5173", "https://localhost:5173"];
// Com credenciais: o cookie de renovação do front web (CookieRenovacao) vai e volta só para essas origens. O nome do
// arquivo baixado (Content-Disposition) fica visível para o front, que está em outra origem
builder.Services.AddCors(opcoes => opcoes.AddDefaultPolicy(p => p.WithOrigins(origens).AllowAnyHeader().AllowAnyMethod().AllowCredentials()
    .WithExposedHeaders("Content-Disposition")));

// Atrás do proxy da hospedagem, que recebe o HTTPS e repassa HTTP
builder.Services.Configure<ForwardedHeadersOptions>(opcoes =>
{
    opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    opcoes.KnownIPNetworks.Clear();
    opcoes.KnownProxies.Clear();
});

// No 3G da roça a resposta comprimida faz diferença (JSON comprime bem)
builder.Services.AddResponseCompression(opcoes =>
{
    opcoes.EnableForHttps = true;
    opcoes.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    opcoes.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

var app = builder.Build();

if (app.Configuration.GetValue("Banco:AplicarMigracoes", true))
    Migracoes.Aplicar(stringConexao, app.Logger);
await AdministradorInicial.CriarAsync(app.Services, app.Configuration, app.Logger);

// ======================================================
// PIPELINE
// ======================================================
app.UseForwardedHeaders();

// Exceção não tratada: 500 no envelope padrão, sem detalhe interno (o detalhe vai só para o log)
app.UseExceptionHandler(erro => erro.Run(async contexto =>
{
    var excecao = contexto.Features.Get<IExceptionHandlerFeature>()?.Error;
    app.Logger.ErroNaoTratado(excecao, contexto.Request.Method, contexto.Request.Path);
    contexto.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await contexto.Response.WriteAsJsonAsync(BaseResult<object>.CreateFailure("Erro interno. Tente de novo em instantes."));
}));

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseResponseCompression();
app.Use(async (contexto, proximo) =>
{
    var cabecalhos = contexto.Response.Headers;
    cabecalhos.XContentTypeOptions = "nosniff";
    cabecalhos.XFrameOptions = "DENY";
    cabecalhos["Referrer-Policy"] = "no-referrer";
    cabecalhos["X-Robots-Tag"] = "noindex, nofollow";
    // Dado da fazenda não fica em cache de proxy; o app guarda o que precisa para usar sem sinal
    if (contexto.Request.Path.StartsWithSegments("/api")) cabecalhos.CacheControl = "no-store";
    await proximo();
});

// Datas e números sempre em pt-BR
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("pt-BR"),
    SupportedCultures = [new CultureInfo("pt-BR")],
    SupportedUICultures = [new CultureInfo("pt-BR")],
    RequestCultureProviders = [],
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v1/swagger.json", "Rebrota API v1"));
}
else
{
    // O contrato fica público para o build do front e do app gerarem os clientes (sem a tela do Swagger)
    app.UseSwagger();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

// Saúde para a hospedagem: só a aplicação, sem tocar no banco (o Neon desliga o banco parado e cobra pelo tempo ligado)
app.MapGet("/saude", () => Results.Text("ok")).AllowAnonymous().ExcludeFromDescription();
// Para conferir a conexão com o banco depois do deploy
app.MapGet("/saude/banco", async (NpgsqlDataSource fonte) =>
{
    await using var comando = fonte.CreateCommand("SELECT 1");
    await comando.ExecuteScalarAsync();
    return Results.Text("ok");
}).AllowAnonymous().ExcludeFromDescription();
// Versão em execução (o deploy confere o commit)
app.MapGet("/versao", (HttpContext contexto) =>
{
    contexto.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new { versao = VersaoAplicacao.Atual.Versao, commit = VersaoAplicacao.Atual.Commit });
}).AllowAnonymous().ExcludeFromDescription();

app.Run();

/// <summary>Visível para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
