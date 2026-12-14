using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Os avisos do estoque de uma fazenda (<see cref="ServicoAvisosDoEstoque"/>): grava no sino da fazenda toda e manda por
/// e-mail só os que acabaram de entrar, para quem pediu. O e-mail que não sai fica no log; o aviso continua no sino.
/// </summary>
public sealed class AvisosDoEstoque(EstoqueDaFazenda estoqueDaFazenda, RepositorioNotificacoes notificacoes, RepositorioAvisosDoEstoque avisos,
    IEnvioDeEmail email, ModelosDeEmail modelos, Frases frases, Relogio relogio)
{
    /// <summary>Devolve os avisos que entraram agora no sino.</summary>
    public async Task<IReadOnlyList<NovaNotificacao>> NotificarAsync(Fazenda fazenda, CancellationToken cancelamento)
    {
        ArgumentNullException.ThrowIfNull(fazenda);
        var hoje = relogio.Hoje;
        var situacao = await estoqueDaFazenda.SituacaoAsync(fazenda.Id, hoje, cancelamento);
        if (situacao.Count == 0) return [];
        var novas = await notificacoes.GravarNovasAsync(fazenda.Id, ServicoAvisosDoEstoque.Avisos(situacao, fazenda.Id, hoje, frases.Estoque),
            cancelamento);
        if (novas.Count == 0 || !email.Ligado) return novas;
        foreach (var pessoa in await avisos.DestinatariosAsync(fazenda.Id, cancelamento))
            await email.EnviarAsync(modelos.AvisosDoEstoque(pessoa.Email, pessoa.Nome, fazenda.Nome, novas), cancelamento);
        return novas;
    }
}
