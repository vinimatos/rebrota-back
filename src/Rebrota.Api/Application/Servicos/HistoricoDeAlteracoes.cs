using Rebrota.Api.Application.Dto;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>O rastro das correções e exclusões pronto para a tela (porta do partial <c>_HistoricoAlteracoes</c> do protótipo).</summary>
public static class HistoricoDeAlteracoes
{
    /// <param name="comRegistro">Diz qual lançamento foi ("Corrigiu a compra: Ração, 100 kg..."), para a lista da tela inteira.</param>
    public static IReadOnlyList<AlteracaoDto> Montar(IEnumerable<Alteracao> alteracoes, bool comRegistro, TimeZoneInfo fuso, DateOnly hoje) =>
        [.. alteracoes.Select(a => new AlteracaoDto(a.Id, $"{a.Operacao.Nome()} {a.Registro.ComArtigo()}",
            comRegistro ? ServicoAlteracoes.Resumo(a.Registro, a.Antes, hoje) : null, a.Usuario, Formatos.Quando(a.Em, fuso, hoje), a.Em,
            ServicoAlteracoes.Mudancas(a, hoje)))];
}
