using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Infrastructure.Seguranca;

/// <summary>Instalação nova: cria o administrador de <c>Sistema:AdministradorInicial</c>, com troca de senha obrigatória.</summary>
public static class AdministradorInicial
{
    public static async Task CriarAsync(IServiceProvider servicos, IConfiguration configuracao, ILogger logger)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var usuarios = escopo.ServiceProvider.GetRequiredService<RepositorioUsuarios>();
        if (await usuarios.ExisteAlgumAsync()) return;

        var secao = configuracao.GetSection("Sistema:AdministradorInicial");
        var login = RegrasUsuario.NormalizarLogin(secao["Login"]);
        var senha = secao["Senha"];
        if (login is null || RegrasUsuario.ValidarSenha(senha) is not null)
        {
            logger.SemAdministradorInicial();
            return;
        }
        await usuarios.CriarAsync(secao["Nome"] is { Length: >= 2 } nome ? nome : "Administrador", login, Perfil.Admin, Senhas.GerarHash(senha!),
            trocarSenha: true);
        logger.AdministradorInicialCriado(login);
    }
}
