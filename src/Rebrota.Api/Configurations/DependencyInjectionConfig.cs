using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Handlers.CommandHandlers;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Infrastructure.Push;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Jobs;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Configurations;

/// <summary>
/// Registro do Core e da API. Repositórios por requisição (cada operação abre e fecha a sua conexão do pool); regras
/// do Core como singletons (são puras). Os números ajustáveis vêm das seções do appsettings, com os padrões do Core.
/// </summary>
public static class DependencyInjectionConfig
{
    public static IServiceCollection AddBanco(this IServiceCollection services, string stringConexao)
    {
        ConfiguracaoDapper.Configurar();
        services.AddSingleton(NpgsqlDataSource.Create(stringConexao));
        services.AddSingleton<FabricaConexao>();
        return services;
    }

    public static IServiceCollection AddRepositorios(this IServiceCollection services)
    {
        services.AddScoped<RepositorioAgua>();
        services.AddScoped<RepositorioAlteracoes>();
        services.AddScoped<RepositorioAnimais>();
        services.AddScoped<RepositorioAreas>();
        services.AddScoped<RepositorioAutonomia>();
        services.AddScoped<RepositorioAutorizacaoDados>();
        services.AddScoped<RepositorioAvisosDoMercado>();
        services.AddScoped<RepositorioAvisosDoEstoque>();
        services.AddScoped<RepositorioCapim>();
        services.AddScoped<RepositorioCenarios>();
        services.AddScoped<RepositorioChuva>();
        services.AddScoped<RepositorioCiclos>();
        services.AddScoped<RepositorioClima>();
        services.AddScoped<RepositorioConsultaCar>();
        services.AddScoped<RepositorioConsultaLocal>();
        services.AddScoped<RepositorioContaDoLote>();
        services.AddScoped<RepositorioCotacoes>();
        services.AddScoped<RepositorioCredito>();
        services.AddScoped<RepositorioCurrais>();
        services.AddScoped<RepositorioCustos>();
        services.AddScoped<RepositorioDeslocamento>();
        services.AddScoped<RepositorioDespesas>();
        services.AddScoped<RepositorioDivisao>();
        services.AddScoped<RepositorioEnvioCar>();
        services.AddScoped<RepositorioEquipe>();
        services.AddScoped<RepositorioEscore>();
        services.AddScoped<RepositorioEstoque>();
        services.AddScoped<RepositorioFaixaNormal>();
        services.AddScoped<RepositorioFazendas>();
        services.AddScoped<RepositorioGado>();
        services.AddScoped<RepositorioComidaDoLote>();
        services.AddScoped<RepositorioHoraDeMudar>();
        services.AddScoped<RepositorioImportacao>();
        services.AddScoped<RepositorioIngredientes>();
        services.AddScoped<RepositorioLeite>();
        services.AddScoped<RepositorioLeituras>();
        services.AddScoped<RepositorioLotacao>();
        services.AddScoped<RepositorioManutencao>();
        services.AddScoped<RepositorioMelhorias>();
        services.AddScoped<RepositorioModelos>();
        services.AddScoped<RepositorioModelosProtocolo>();
        services.AddScoped<RepositorioNotasVisita>();
        services.AddScoped<RepositorioNotificacoes>();
        services.AddScoped<RepositorioAvisosEmAberto>();
        services.AddScoped<RepositorioParametros>();
        services.AddScoped<RepositorioParametrosPasto>();
        services.AddScoped<RepositorioPrecoFuturo>();
        services.AddScoped<RepositorioPrimeirosPassos>();
        services.AddScoped<RepositorioPrivacidade>();
        services.AddScoped<RepositorioProcessamentos>();
        services.AddScoped<RepositorioProtocolo>();
        services.AddScoped<RepositorioQualidadeAgua>();
        services.AddScoped<RepositorioReproducao>();
        services.AddScoped<RepositorioRetornos>();
        services.AddScoped<RepositorioSaude>();
        services.AddScoped<RepositorioSessoesApi>();
        services.AddScoped<RepositorioVerificacao>();
        services.AddScoped<RepositorioSuporte>();
        services.AddScoped<RepositorioConvites>();
        services.AddScoped<ConvitesDaPessoa>();
        services.AddScoped<RepositorioUsuarios>();
        services.AddScoped<RepositorioVedacao>();
        services.AddScoped<RepositorioSolo>();
        services.AddScoped<RepositorioVendaEComida>();
        return services;
    }

    public static IServiceCollection AddRegrasDoCore(this IServiceCollection services, IConfiguration configuracao)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Frases.Padrao);
        services.AddSingleton(configuracao.GetSection("Gado").Get<ConfiguracaoGado>() ?? new ConfiguracaoGado());
        services.AddSingleton(configuracao.GetSection("Leite").Get<ConfiguracaoLeite>() ?? new ConfiguracaoLeite());
        services.AddSingleton(configuracao.GetSection("Represa").Get<ConfiguracaoRepresa>() ?? new ConfiguracaoRepresa());
        services.AddSingleton(configuracao.GetSection("Divisao").Get<ConfiguracaoDivisao>() ?? new ConfiguracaoDivisao());
        services.AddSingleton(configuracao.GetSection("ConsultaCar").Get<ConfiguracaoConsultaCar>() ?? new ConfiguracaoConsultaCar());
        services.AddSingleton(configuracao.GetSection("Cotacoes").Get<ConfiguracaoCotacoes>() ?? new ConfiguracaoCotacoes());
        services.AddSingleton<ContextoClimatico>();
        services.AddSingleton<LeituraDoPastoService>();
        services.AddSingleton<LinhaDoTempo>();
        services.AddSingleton<PrevisaoTrimestre>();
        services.AddSingleton<ServicoAguaDoLote>();
        services.AddSingleton<ServicoAtencao>();
        services.AddSingleton<ServicoAutonomia>();
        services.AddSingleton<ServicoComidaDoLote>();
        services.AddSingleton<ServicoAutorizacaoDados>();
        services.AddSingleton<ServicoCadastro>();
        services.AddSingleton<ServicoCalendario>();
        services.AddSingleton<ServicoCalor>();
        services.AddSingleton<ServicoCapim>();
        services.AddSingleton<ServicoCapimPeloSatelite>();
        services.AddSingleton<ServicoCarNaFazenda>();
        services.AddSingleton<ServicoCenariosDeChuva>();
        services.AddSingleton<ServicoChanceDeFaltar>();
        services.AddSingleton<ServicoChuva>();
        services.AddSingleton<ServicoComidaParaASeca>();
        services.AddSingleton<ServicoConsultaCar>();
        services.AddSingleton<ServicoConsultaLocal>();
        services.AddSingleton<ServicoCredito>();
        services.AddSingleton<ServicoCustos>();
        services.AddSingleton<ServicoDetalheLote>();
        services.AddSingleton<ServicoDivisao>();
        services.AddSingleton<ServicoEscore>();
        services.AddSingleton<ServicoEstoque>();
        services.AddSingleton<ServicoGado>();
        services.AddSingleton<ServicoGanho>();
        services.AddSingleton<ServicoGuiaDeTransito>();
        services.AddSingleton<ServicoHoraDeMudar>();
        services.AddSingleton<ServicoInverno>();
        services.AddSingleton<ServicoLeite>();
        services.AddSingleton<ServicoManutencao>();
        services.AddSingleton<ServicoMudancaDoPasto>();
        services.AddSingleton<ServicoNotaVisita>();
        services.AddSingleton<ServicoPainelGerencial>();
        services.AddSingleton<ServicoPalma>();
        services.AddSingleton<ServicoPrevisaoDoTempo>();
        services.AddSingleton<ServicoPrevisaoPasto>();
        services.AddSingleton<ServicoPrimeirosPassos>();
        services.AddSingleton<ServicoProtocolo>();
        services.AddSingleton<ServicoRelatorioSeca>();
        services.AddSingleton<ServicoRepresa>();
        services.AddSingleton<ServicoReproducao>();
        services.AddSingleton<ServicoResultadoDoLote>();
        services.AddSingleton<ServicoRetratoCredito>();
        services.AddSingleton<ServicoSaude>();
        services.AddSingleton<ServicoSecaLonga>();
        services.AddSingleton<ServicoSimulador>();
        services.AddSingleton<ServicoSuplementoQuePaga>();
        services.AddSingleton<ServicoTelaLotacao>();
        services.AddSingleton<ServicoVedacao>();
        services.AddSingleton<ServicoSolo>();
        services.AddSingleton<ServicoCapimPorTerra>();
        services.AddSingleton<ServicoSemente>();
        services.AddSingleton<ServicoVerminose>();
        services.AddSingleton<ServicoUreiaNaChuva>();
        services.AddSingleton<ServicoAvisosDoSino>();
        services.AddScoped<ServicoPainel>();
        return services;
    }

    public static IServiceCollection AddAplicacao(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<Relogio>();
        services.AddScoped<IUsuarioAtual, UsuarioAtual>();
        services.AddScoped<ContextoDaFazenda>();
        services.AddScoped<ItensDaFazenda>();
        services.AddSingleton<ServicoTokens>();
        services.AddScoped<SessoesDaConta>();
        services.AddScoped<VerificacaoEmDuasEtapas>();
        // As montagens das telas (juntam repositórios e regras do Core): uma por requisição
        foreach (var tipo in typeof(DependencyInjectionConfig).Assembly.GetTypes().Where(t =>
                     t.Namespace == "Rebrota.Api.Application.Servicos" && t is { IsClass: true, IsAbstract: false, IsPublic: true }
                     && !t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false)
                     && t.GetMethod("<Clone>$") is null && t.GetConstructors().Any(c => c.GetParameters().Length > 0)))
            services.AddScoped(tipo);
        services.AddScoped<ComparacaoDaFazenda>();
        services.AddScoped<UreiaNaChuvaDaFazenda>();
        services.AddScoped<AvisosDoSino>();
        return services;
    }

    /// <summary>
    /// E-mail pela Brevo (<see cref="ConfiguracaoEmail"/>) e a verificação em duas etapas (<see cref="ConfiguracaoVerificacao"/>).
    /// Sem <c>Email__BrevoChave</c>, nada sai (só o log) e a verificação fica desligada.
    /// </summary>
    public static IServiceCollection AddEmail(this IServiceCollection services, IConfiguration configuracao)
    {
        services.Configure<ConfiguracaoEmail>(configuracao.GetSection(ConfiguracaoEmail.Secao));
        services.Configure<ConfiguracaoVerificacao>(configuracao.GetSection(ConfiguracaoVerificacao.Secao));
        var email = configuracao.GetSection(ConfiguracaoEmail.Secao).Get<ConfiguracaoEmail>() ?? new ConfiguracaoEmail();
        if (email.Ligado)
            services.AddHttpClient<IEnvioDeEmail, EmailBrevo>(http => http.DefaultRequestHeaders.UserAgent.ParseAdd("Rebrota/1.0"));
        else
            services.AddSingleton<IEnvioDeEmail, EmailDesligado>();
        services.AddSingleton<ModelosDeEmail>();
        services.AddScoped<AvisosPorEmail>();
        return services;
    }

    /// <summary>
    /// O aviso com o app fechado na web (<see cref="ConfiguracaoWebPush"/>). Sem <c>WebPush__ChavePublica</c> e
    /// <c>WebPush__ChavePrivada</c> (esta só nos segredos do servidor), nada sai e a chave pública vai nula para o front.
    /// O envio (<see cref="EnvioDePush"/>) só liga com <c>Rotinas:Ligadas</c>.
    /// </summary>
    public static IServiceCollection AddWebPush(this IServiceCollection services, IConfiguration configuracao)
    {
        services.Configure<ConfiguracaoWebPush>(configuracao.GetSection(ConfiguracaoWebPush.Secao));
        var push = configuracao.GetSection(ConfiguracaoWebPush.Secao).Get<ConfiguracaoWebPush>() ?? new ConfiguracaoWebPush();
        if (push.Ligado)
        {
            ConfiguracaoWebPush.Validar(push);
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<AssinaturaVapid>();
            services.AddHttpClient<IEnvioDePush, PushPelaWeb>(http => http.DefaultRequestHeaders.UserAgent.ParseAdd("Rebrota/1.0"));
        }
        else
            services.AddSingleton<IEnvioDePush, PushDesligado>();
        services.AddScoped<RepositorioAparelhos>();
        if (configuracao.GetValue("Rotinas:Ligadas", false))
            services.AddHostedService<EnvioDePush>();
        return services;
    }

    /// <summary>
    /// O mercado do boi: os clientes das fontes públicas (SEAGRI-BA, Boletim Diário da B3 e AgroDoc AI) e as buscas que
    /// gravam as cotações. A rotina do dia (<see cref="RotinaDeCotacoes"/>) só liga com <c>Rotinas:Ligadas</c>: até a
    /// virada, quem busca é o protótipo, e as duas aplicações não podem buscar e gravar em dobro.
    /// </summary>
    public static IServiceCollection AddMercado(this IServiceCollection services, IConfiguration configuracao)
    {
        services.AddHttpClient<IClienteSeagri, ClienteSeagri>(ClienteDasFontes);
        services.AddHttpClient<IClienteB3, ClienteB3>(ClienteDasFontes);
        services.AddHttpClient<IClienteAgroDoc, ClienteAgroDoc>(ClienteDasFontes);
        services.AddScoped<BuscaDeCotacoes>();
        services.AddScoped<BuscaDoBoiNaBolsa>();
        services.AddScoped<BuscaDaAgroDoc>();
        services.AddSingleton<BuscaDeCotacoesAgora>();
        if (configuracao.GetValue("Rotinas:Ligadas", false))
            services.AddHostedService<RotinaDeCotacoes>();
        return services;
    }

    /// <summary>
    /// As rotinas em segundo plano que vieram do protótipo (previsão do tempo, notificações do sino, limpeza do histórico
    /// de acessos e das sessões da API, faixa normal). Os clientes da previsão ficam sempre registrados (a área técnica usa
    /// a mesma configuração); as rotinas só ligam com <c>Rotinas:Ligadas</c>, pela mesma razão da de cotações: até a
    /// virada, quem roda é o protótipo, e as duas aplicações não podem buscar e gravar em dobro.
    /// </summary>
    public static IServiceCollection AddRotinas(this IServiceCollection services, IConfiguration configuracao)
    {
        // Previsão do tempo (Open-Meteo), buscada uma vez por dia por fazenda
        services.AddHttpClient(BuscaPrevisao.Cliente, cliente =>
        {
            cliente.Timeout = TimeSpan.FromSeconds(30);
            cliente.DefaultRequestHeaders.UserAgent.ParseAdd("Rebrota/1.0");
        });
        // Segunda previsão: MET Norway (a do Yr), só com a identificação do app (Previsao:Contato), como os termos dele pedem
        services.AddHttpClient(BuscaPrevisao.ClienteMet, cliente =>
        {
            cliente.Timeout = TimeSpan.FromSeconds(30);
            if (BuscaPrevisao.IdentificacaoMet(configuracao) is { } identificacao)
                cliente.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", identificacao);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
        if (!configuracao.GetValue("Rotinas:Ligadas", false)) return services;
        services.AddHostedService<BuscaPrevisao>();
        services.AddHostedService<GeradorDeNotificacoes>();
        services.AddHostedService<LimpezaDeAcessos>();
        services.AddHostedService<RecalculoDaFaixaNormal>();
        return services;
    }

    /// <summary>O tempo limite de verdade é o de cada pedido (na configuração da fonte); este é só o teto.</summary>
    /// <summary>
    /// As fontes públicas da consulta por CAR (SICAR, INPE, IBAMA, queimadas, MapBiomas Alerta, camadas do CAR, INCRA e
    /// recortes), a consulta por CAR e pela localização, e o freio do cadastro aberto. O servidor do CAR só fala TLS 1.2
    /// com troca de chave RSA: o manipulador dele aceita essa cifra (ver <see cref="ClienteSicar.Manipulador"/>).
    /// </summary>
    public static IServiceCollection AddConsultaCar(this IServiceCollection services)
    {
        // O SICAR com o plano B: a cópia por município no bucket, só quando o serviço de mapas do CAR não responde
        services.AddHttpClient<ClienteSicar>(ClienteDasFontes).ConfigurePrimaryHttpMessageHandler(ClienteSicar.Manipulador);
        services.AddHttpClient<CopiaCar>(ClienteDasFontes);
        services.AddScoped<IClienteSicar, SicarComCopia>();
        // "Ler de prints" das cotações: o Tesseract instalado no servidor (Dockerfile)
        services.AddSingleton<Rebrota.Api.Infrastructure.Prints.ILeitorDeImagem, Rebrota.Api.Infrastructure.Prints.LeitorTesseract>();
        services.AddHttpClient<IClienteInpe, ClienteInpe>(ClienteDasFontes);
        services.AddHttpClient<IClienteIbama, ClienteIbama>(ClienteDasFontes);
        services.AddHttpClient<IClienteQueimadas, ClienteQueimadas>(ClienteDasFontes);
        services.AddHttpClient<IClienteAlerta, ClienteAlerta>(ClienteDasFontes);
        services.AddHttpClient<IClienteCarTemas, ClienteCarTemas>(ClienteDasFontes).ConfigurePrimaryHttpMessageHandler(ClienteSicar.Manipulador);
        services.AddHttpClient<IClienteIncra, ClienteIncra>(ClienteDasFontes);
        services.AddHttpClient<IClienteRecortes, ClienteRecortes>(ClienteDasFontes);
        services.AddScoped<ConsultaPorCar>();
        services.AddScoped<ConsultaPorLocal>();
        services.AddSingleton<LimiteCadastro>();
        services.AddScoped<ImovelDoCadastro>();
        return services;
    }

    private static void ClienteDasFontes(HttpClient http)
    {
        http.Timeout = TimeSpan.FromSeconds(60);
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Rebrota/1.0");
    }
}
