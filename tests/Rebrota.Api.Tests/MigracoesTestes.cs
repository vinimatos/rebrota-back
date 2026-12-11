using Dapper;
using Npgsql;
using Rebrota.Api.Infrastructure.Database;

namespace Rebrota.Api.Tests;

/// <summary>O banco que rodou o protótipo não reaplica as migrations: o diário do DbUp herda os nomes antigos.</summary>
public sealed class MigracoesTestes
{
    [FatoComApi]
    public async Task DiarioDoPrototipo_GanhaONomeNovo_EODeOutroNaoMuda()
    {
        var servidor = Environment.GetEnvironmentVariable(FatoComApiAttribute.Variavel)!;
        var nome = $"rebrota_diario_{Guid.NewGuid():N}";
        await using (var admin = new NpgsqlConnection(servidor))
        {
            await admin.OpenAsync();
            await admin.ExecuteAsync($"CREATE DATABASE {nome}");
        }
        var conexao = new NpgsqlConnectionStringBuilder(servidor) { Database = nome }.ConnectionString;
        try
        {
            // Banco novo, sem diário: não faz nada
            Migracoes.HerdarDiarioDoPrototipo(conexao);

            await using (var banco = new NpgsqlConnection(conexao))
            {
                await banco.ExecuteAsync("""
                    CREATE TABLE schemaversions (schemaversionsid serial PRIMARY KEY, scriptname varchar(255) NOT NULL, applied timestamp NOT NULL);
                    INSERT INTO schemaversions (scriptname, applied) VALUES
                      ('PastoSatelite.Migracoes.0001_estrutura_inicial.sql', now()),
                      ('Rebrota.Migracoes.0096_sessao_da_api.sql', now()),
                      ('Outro.0001.sql', now());
                    """);
            }
            Migracoes.HerdarDiarioDoPrototipo(conexao);

            await using var leitura = new NpgsqlConnection(conexao);
            var nomes = (await leitura.QueryAsync<string>("SELECT scriptname FROM schemaversions ORDER BY schemaversionsid")).ToList();
            Assert.Equal(["Rebrota.Migracoes.0001_estrutura_inicial.sql", "Rebrota.Migracoes.0096_sessao_da_api.sql", "Outro.0001.sql"], nomes);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var admin = new NpgsqlConnection(servidor);
            await admin.OpenAsync();
            await admin.ExecuteAsync($"DROP DATABASE IF EXISTS {nome} WITH (FORCE)");
        }
    }
}
