using System.Collections.Concurrent;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// O SICAR dos testes: devolve os imóveis que o teste guardou (pelo número; no retângulo, todos, e o PostGIS separa os de
/// perto). Um número que não foi guardado "não existe"; <see cref="ForaDoAr"/> faz o cadastro oficial não responder.
/// </summary>
public sealed class SicarDeTeste : IClienteSicar
{
    private readonly ConcurrentDictionary<string, ImovelSicar> _imoveis = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _foraDoAr = new(StringComparer.Ordinal);

    public void Guardar(ImovelSicar imovel) => _imoveis[imovel.Codigo] = imovel;

    /// <summary>Este número, quando buscado, fica sem resposta.</summary>
    public void ForaDoAr(string codigo) => _foraDoAr[codigo] = true;

    public Task<ResultadoFonte<ImovelSicar>> BuscarAsync(string codigo, CancellationToken cancelamento = default) =>
        Task.FromResult(_foraDoAr.ContainsKey(codigo) ? Fonte.ForaDoAr<ImovelSicar>("o SICAR demorou")
            : _imoveis.TryGetValue(codigo, out var imovel) ? Fonte.Certo(imovel) : Fonte.SemDado<ImovelSicar>());

    public Task<ResultadoFonte<IReadOnlyList<ImovelSicar>>> BuscarNoRetanguloAsync(string uf, Retangulo retangulo, CancellationToken cancelamento = default) =>
        Task.FromResult(Fonte.Certo<IReadOnlyList<ImovelSicar>>([.. _imoveis.Values.Where(i => i.Codigo.StartsWith(uf, StringComparison.Ordinal))]));
}
