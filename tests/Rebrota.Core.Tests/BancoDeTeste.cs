using Dapper;
using Npgsql;
using Rebrota.Core.Dados;

namespace Rebrota.Core.Tests;

/// <summary>
/// Teste que precisa de um PostgreSQL com PostGIS. Roda quando a variável <c>REBROTA_TESTE_BANCO</c> aponta para um
/// servidor onde o usuário pode criar bancos (ex.: o do docker compose:
/// <c>Host=localhost;Username=rebrota;Password=rebrota_dev;Database=postgres</c>); sem ela, aparece como pulado.
/// </summary>
public sealed class FatoComBancoAttribute : FactAttribute
{
    public FatoComBancoAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BancoDeTeste.Variavel)))
            Skip = $"Defina {BancoDeTeste.Variavel} para rodar os testes com o banco (PostgreSQL + PostGIS).";
    }
}

/// <summary>
/// Um banco novo para a classe de testes, com todas as migrations de db/migrations aplicadas em ordem (como o
/// DbUp faz na aplicação). Apagado no fim.
/// </summary>
public sealed class BancoDeTeste : IAsyncLifetime
{
    public const string Variavel = "REBROTA_TESTE_BANCO";

    private readonly string _nome = $"rebrota_teste_{Guid.NewGuid():N}";
    private NpgsqlDataSource? _fonte;

    public FabricaConexao Fabrica => new(_fonte ?? throw new InvalidOperationException("Banco de teste não iniciado."));

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable(Variavel) is not { Length: > 0 } servidor) return;
        ConfiguracaoDapper.Configurar();
        await using (var admin = new NpgsqlConnection(servidor))
        {
            await admin.OpenAsync();
            await admin.ExecuteAsync($"CREATE DATABASE {_nome}");
        }
        _fonte = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(servidor) { Database = _nome }.ConnectionString);
        await using var conexao = await _fonte.OpenConnectionAsync();
        foreach (var script in Directory.GetFiles(PastaDasMigrations(), "*.sql").Order(StringComparer.Ordinal))
            await conexao.ExecuteAsync(await File.ReadAllTextAsync(script));
        // Cada teste desenha a própria fazenda no mesmo lugar: a trava da fazenda vizinha fica desligada aqui e
        // é testada à parte (VizinhasNoBancoTestes liga no banco dela)
        await conexao.ExecuteAsync("ALTER TABLE fazenda DISABLE TRIGGER tg_fazenda_conferir_vizinhas");
    }

    /// <summary>Liga a trava que impede uma fazenda de ficar por cima de outra (desligada nos outros testes).</summary>
    public async Task LigarTravaDasVizinhasAsync()
    {
        await using var conexao = await Fabrica.AbrirAsync();
        await conexao.ExecuteAsync("ALTER TABLE fazenda ENABLE TRIGGER tg_fazenda_conferir_vizinhas");
    }

    public async Task DisposeAsync()
    {
        if (_fonte is null) return;
        await _fonte.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable(Variavel));
        await admin.OpenAsync();
        await admin.ExecuteAsync($"DROP DATABASE IF EXISTS {_nome} WITH (FORCE)");
    }

    private static string PastaDasMigrations()
    {
        for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta is not null; pasta = pasta.Parent)
        {
            var migrations = Path.Combine(pasta.FullName, "db", "migrations");
            if (Directory.Exists(migrations)) return migrations;
        }
        throw new DirectoryNotFoundException("Pasta db/migrations não encontrada acima da pasta dos testes.");
    }
}
