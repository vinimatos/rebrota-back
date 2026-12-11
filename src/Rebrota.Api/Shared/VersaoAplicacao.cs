using System.Reflection;

namespace Rebrota.Api.Shared;

/// <summary>Versão em execução ("1.0.0+abc1234"), lida do assembly (ver Rebrota.Api.csproj).</summary>
public sealed record VersaoAplicacao(string Versao, string Commit)
{
    public static VersaoAplicacao Atual { get; } = Ler();

    private static VersaoAplicacao Ler()
    {
        var informada = typeof(VersaoAplicacao).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var partes = informada.Split('+', 2);
        return new VersaoAplicacao(partes[0], partes.Length > 1 ? partes[1] : "local");
    }
}
