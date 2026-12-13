using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Email;

/// <summary>
/// Os avisos por e-mail da conta: pedido de acesso recebido, acesso aprovado, bloqueio por tentativas erradas e troca
/// do e-mail. Só para quem tem e-mail; se não sai, fica no log e a operação segue (o aviso não desfaz nada).
/// </summary>
public sealed class AvisosPorEmail(IEnvioDeEmail email, ModelosDeEmail modelos)
{
    public Task<bool> PedidoRecebidoAsync(string? para, string nome, CancellationToken cancelamento) =>
        Enviar(para, p => modelos.PedidoRecebido(p, nome), cancelamento);

    /// <summary>Devolve se o e-mail saiu (a área técnica fica sabendo se precisa avisar a pessoa).</summary>
    public Task<bool> AcessoAprovadoAsync(Usuario usuario, CancellationToken cancelamento) =>
        Enviar(usuario.Email, p => modelos.AcessoAprovado(p, usuario.Nome), cancelamento);

    public Task<bool> BloqueioAsync(Usuario usuario, CancellationToken cancelamento) =>
        Enviar(usuario.Email, p => modelos.Bloqueio(p, usuario.Nome, RegrasUsuario.FalhasParaBloquear, (int)RegrasUsuario.TempoBloqueio.TotalMinutes),
            cancelamento);

    /// <summary>Para o e-mail antigo, quando a conta troca de e-mail ou fica sem.</summary>
    public Task<bool> EmailTrocadoAsync(string? antigo, string nome, string? novo, CancellationToken cancelamento) =>
        Enviar(antigo, p => modelos.EmailTrocado(p, nome, novo is null ? null : ModelosDeEmail.Mascarar(novo)), cancelamento);

    private async Task<bool> Enviar(string? para, Func<string, MensagemDeEmail> montar, CancellationToken cancelamento) =>
        !string.IsNullOrWhiteSpace(para) && await email.EnviarAsync(montar(para), cancelamento);
}
