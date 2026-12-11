using Dapper;
using DbUp;
using Npgsql;

namespace Rebrota.Api.Infrastructure.Database;

/// <summary>
/// Aplica os scripts de db/migrations (embutidos no assembly) que ainda não rodaram neste banco. Cada script roda numa
/// transação; se um falhar, a API não sobe. Nunca edite um script já aplicado: crie o próximo número.
/// </summary>
public static class Migracoes
{
    public const string Prefixo = "Rebrota.Migracoes.";

    /// <summary>Nome com que o protótipo (pasto-satelite) gravou os scripts no diário do DbUp.</summary>
    public const string PrefixoDoPrototipo = "PastoSatelite.Migracoes.";

    public static void Aplicar(string stringConexao, ILogger logger)
    {
        HerdarDiarioDoPrototipo(stringConexao);
        var resultado = DeployChanges.To
            .PostgresqlDatabase(stringConexao)
            .WithScriptsEmbeddedInAssembly(typeof(Migracoes).Assembly, nome => nome.StartsWith(Prefixo, StringComparison.Ordinal))
            .WithTransactionPerScript()
            .LogToNowhere()
            .Build()
            .PerformUpgrade();

        foreach (var script in resultado.Scripts)
            logger.ScriptAplicado(script.Name);

        if (!resultado.Successful)
            throw new InvalidOperationException(
                resultado.ErrorScript is { } script
                    ? $"Falha ao aplicar o script {script.Name}."
                    : "Não foi possível atualizar o banco. Verifique a conexão (ConnectionStrings:Rebrota).",
                resultado.Error);
    }

    /// <summary>
    /// O banco que já rodou o protótipo tem os scripts no diário do DbUp (schemaversions) com o nome antigo. Sem isso, a
    /// API tentaria aplicar tudo de novo. Os scripts são os mesmos (copiados de db/migrations); só o nome muda.
    /// </summary>
    internal static void HerdarDiarioDoPrototipo(string stringConexao)
    {
        using var conexao = new NpgsqlConnection(stringConexao);
        conexao.Open();
        if (!conexao.ExecuteScalar<bool>("SELECT to_regclass('public.schemaversions') IS NOT NULL")) return;
        conexao.Execute(
            "UPDATE schemaversions SET scriptname = @novo || substr(scriptname, length(@antigo) + 1) WHERE starts_with(scriptname, @antigo)",
            new { novo = Prefixo, antigo = PrefixoDoPrototipo });
    }
}
