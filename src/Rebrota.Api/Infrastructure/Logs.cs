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

    [LoggerMessage(Level = LogLevel.Information, Message = "Cotações ({Fonte}): {Lidas} lidas, {Novas} novas, a mais nova de {Ultima}.")]
    public static partial void CotacoesBuscadas(this ILogger logger, string fonte, int lidas, int novas, DateOnly? ultima);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cotações ({Fonte}) fora do ar ({Motivo}); {Novas} novas gravadas antes da falha. Tenta de novo mais tarde.")]
    public static partial void CotacoesForaDoAr(this ILogger logger, string fonte, string motivo, int novas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível buscar as cotações ({Fonte}); tenta de novo na próxima rodada.")]
    public static partial void CotacoesFalharam(this ILogger logger, string fonte, Exception erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível gerar as notificações da fazenda {Fazenda}; tenta de novo na próxima rodada.")]
    public static partial void NotificacoesFalharam(this ILogger logger, Guid fazenda, Exception erro);

    [LoggerMessage(Level = LogLevel.Information, Message = "Limpeza: {Acessos} registros do histórico de acessos e {Sessoes} sessões da API, códigos e aparelhos confiáveis antigos apagados.")]
    public static partial void AcessosApagados(this ILogger logger, int acessos, int sessoes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível apagar o histórico de acessos antigo; tenta de novo amanhã.")]
    public static partial void LimpezaFalhou(this ILogger logger, Exception erro);

    [LoggerMessage(Level = LogLevel.Information, Message = "Faixa normal recalculada em {Areas} áreas (leituras novas do satélite ou ano novo).")]
    public static partial void FaixaRecalculada(this ILogger logger, int areas);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível recalcular a faixa normal; tenta de novo na próxima rodada.")]
    public static partial void FaixaFalhou(this ILogger logger, Exception erro);

    [LoggerMessage(Level = LogLevel.Information, Message = "Previsão do tempo gravada para a fazenda {Fazenda}: {Dias} dias.")]
    public static partial void PrevisaoGravada(this ILogger logger, Guid fazenda, int dias);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível buscar a previsão do tempo da fazenda {Fazenda}; tenta de novo na próxima rodada.")]
    public static partial void PrevisaoFalhou(this ILogger logger, Guid fazenda, Exception erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail para {Para} recusado pela Brevo (HTTP {Status}).")]
    public static partial void EmailRecusado(this ILogger logger, string para, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "E-mail para {Para} não saiu (Brevo sem resposta).")]
    public static partial void EmailFalhou(this ILogger logger, string para, Exception erro);

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail desligado (sem Email__BrevoChave): \"{Assunto}\" para {Para} não saiu.")]
    public static partial void EmailDesligado(this ILogger logger, string para, string assunto);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso no celular recusado pelo serviço de push {Servico} (HTTP {Status}): {Motivo}")]
    public static partial void PushRecusado(this ILogger logger, string servico, int status, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso no celular não saiu (serviço de push {Servico}).")]
    public static partial void PushFalhou(this ILogger logger, string servico, Exception erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível mandar os avisos ao celular; tenta de novo na próxima rodada.")]
    public static partial void PushDaRodadaFalhou(this ILogger logger, Exception erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O Tesseract ({Programa}) não está instalado: o \"Ler de prints\" fica desligado.")]
    public static partial void TesseractFaltando(this ILogger logger, string programa);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O Tesseract não leu o print (código {Codigo}): {Erro}")]
    public static partial void TesseractFalhou(this ILogger logger, int codigo, string erro);

    [LoggerMessage(Level = LogLevel.Warning, Message = "O Tesseract passou de {Segundos} s num print e foi encerrado.")]
    public static partial void TesseractDemorou(this ILogger logger, int segundos);
}
