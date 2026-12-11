namespace Rebrota.Api.Infrastructure;

/// <summary>Mensagens de log geradas em tempo de compilação (sem custo quando o nível está desligado).</summary>
public static partial class Logs
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Script do banco aplicado: {Script}")]
    public static partial void ScriptAplicado(this ILogger logger, string script);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sistema:FusoHorario com valor inválido ({Valor}); usando {Padrao}.")]
    public static partial void FusoInvalido(this ILogger logger, string valor, string padrao);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nenhum usuário cadastrado. Defina Sistema__AdministradorInicial__Login e Sistema__AdministradorInicial__Senha para criar o primeiro administrador.")]
    public static partial void SemAdministradorInicial(this ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Administrador inicial criado: {Login}. A senha deve ser trocada no primeiro acesso.")]
    public static partial void AdministradorInicialCriado(this ILogger logger, string login);

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro não tratado em {Metodo} {Caminho}")]
    public static partial void ErroNaoTratado(this ILogger logger, Exception? erro, string metodo, string caminho);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Token de renovação reusado (usuário {Usuario}): todas as sessões daquela entrada foram encerradas.")]
    public static partial void RenovacaoReusada(this ILogger logger, Guid? usuario);
}
