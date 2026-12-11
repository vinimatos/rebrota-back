using System.Collections.Concurrent;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Se o usuário já aceitou a versão do termo em vigor. O "sim" fica guardado na memória (não muda: aceite não se desfaz),
/// para não consultar o banco a cada página; o "não" sempre consulta (a pessoa pode ter aceitado em outro aparelho).
/// </summary>
public static class AceiteDoTermo
{
    private static readonly ConcurrentDictionary<(Guid, string), bool> Aceitos = new();

    public static async Task<bool> AceitouAsync(RepositorioPrivacidade privacidade, Guid usuarioId, string versao, CancellationToken cancelamento)
    {
        if (Aceitos.ContainsKey((usuarioId, versao))) return true;
        if (!await privacidade.AceitouAsync(usuarioId, versao, cancelamento)) return false;
        Aceitos[(usuarioId, versao)] = true;
        return true;
    }
}
