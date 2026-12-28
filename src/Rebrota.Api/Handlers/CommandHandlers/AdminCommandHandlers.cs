using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Infrastructure.Email;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// Nova fazenda na área técnica (porta dos POSTs do <c>Admin/Index</c>): pelo formulário (o KML vem depois) ou pelo
/// número do CAR (o desenho do imóvel vira o contorno e uma "Área aberta"; já conferida). O aviso leva à fazenda.
/// </summary>
public sealed class FazendaNaAdminCommandHandlers(RepositorioFazendas fazendas, RepositorioUsuarios usuarios, IClienteSicar sicar,
    ServicoConsultaCar consulta, ServicoCadastro cadastro) :
    IRequestHandler<CriarFazendaNaAdminCommand, BaseResult<AvisoDto>>,
    IRequestHandler<CriarFazendaPeloCarNaAdminCommand, BaseResult<AvisoDto>>
{
    private const string EscolhaODono = "Escolha o produtor dono da fazenda.";

    public async Task<BaseResult<AvisoDto>> Handle(CriarFazendaNaAdminCommand request, CancellationToken cancellationToken)
    {
        var erros = ValidarDados(request.Nome, request.Municipio, request.Uf, request.DonoId, request.Tarefas, await DonosAsync(cancellationToken), out var tarefas);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var id = await fazendas.CriarAsync(request.Nome!, request.Municipio!, request.Uf!, request.DonoId!.Value, tarefas, cancellationToken);
        return Aviso("Fazenda criada.", "Agora envie o KML com o desenho da fazenda e das áreas.", id, request.Nome!.Trim());
    }

    public async Task<BaseResult<AvisoDto>> Handle(CriarFazendaPeloCarNaAdminCommand request, CancellationToken cancellationToken)
    {
        var donos = await DonosAsync(cancellationToken);
        var (codigo, erro) = consulta.Normalizar(request.Numero);
        var erroNome = cadastro.ValidarNomeFazenda(request.Nome);
        var erros = new Erros().Se(codigo is null, "numero", erro ?? "").Se(erroNome is not null, "nome", erroNome ?? "")
            .Se(request.DonoId is null || donos.All(d => d.Id != request.DonoId), "donoId", EscolhaODono);
        if (erros.Algum) return erros.Falha<AvisoDto>();

        if (await fazendas.ComOCarAsync(codigo!, cancellationToken) is { } existente)
            return Conflito($"Este CAR já está na fazenda {existente.Nome} ({existente.DonoNome}).");
        var (previa, recusa) = cadastro.Previa(await sicar.BuscarAsync(codigo!, cancellationToken));
        if (previa is null || previa.Cancelado) return Conflito(recusa ?? "O CAR não pôde ser usado.");
        var resultado = await fazendas.CriarPeloCarAsync(request.Nome!.Trim(), previa.Municipio, previa.Uf, request.DonoId!.Value, previa.Codigo,
            previa.GeoJson, peloProdutor: false, cancellationToken);
        return resultado.Desfecho switch
        {
            DesfechoFazendaCar.CarJaCadastrado => Conflito("Este CAR já está numa fazenda do Rebrota."),
            DesfechoFazendaCar.EntraEmOutra => Conflito(resultado.Mensagem ?? "O desenho entra numa fazenda vizinha."),
            _ => Aviso("Fazenda criada pelo CAR.",
                "O desenho do imóvel virou o contorno e uma Área aberta. Confira no mapa; se o produtor tiver o KML, envie para trocar.",
                resultado.FazendaId!.Value, request.Nome.Trim()),
        };
    }

    /// <summary>Os dados da fazenda (o formulário do <c>Admin/Index</c> e do <c>Admin/Fazenda</c>): o dono é um dos acessos da lista.</summary>
    internal static Erros ValidarDados(string? nome, string? municipio, string? uf, Guid? donoId, string? textoTarefas, IEnumerable<Usuario> donos,
        out decimal? tarefas)
    {
        var erroTarefas = Tarefas.Interpretar(textoTarefas, out tarefas);
        return new Erros()
            .Se(string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 2, "nome", "Informe o nome da fazenda.")
            .Se(string.IsNullOrWhiteSpace(municipio) || municipio.Trim().Length < 2, "municipio", "Informe o município.")
            .Se(uf is null || !System.Text.RegularExpressions.Regex.IsMatch(uf.Trim(), "^[A-Za-z]{2}$"), "uf", "Informe a UF com duas letras (ex.: BA).")
            .Se(donoId is null || donos.All(d => d.Id != donoId), "donoId", EscolhaODono)
            .Se(erroTarefas is not null, "tarefas", erroTarefas ?? "");
    }

    private async Task<IReadOnlyList<Usuario>> DonosAsync(CancellationToken cancelamento) =>
        [.. (await usuarios.ListarAsync(cancelamento)).Where(u => u.Ativo)];

    private static BaseResult<AvisoDto> Conflito(string mensagem) => BaseResult<AvisoDto>.CreateFailure(mensagem, TipoErro.Conflito);

    private static BaseResult<AvisoDto> Aviso(string titulo, string detalhe, Guid id, string nome) => BaseResult<AvisoDto>.CreateSuccess(
        new AvisoDto(titulo, detalhe, Id: id.ToString(), Link: new LinkDoAvisoDto(nome, AdminLinks.Fazenda(id))), titulo);
}

/// <summary>
/// Os acessos (porta dos POSTs do <c>Admin/Usuarios</c>): criar com senha temporária, redefinir a senha, trocar o perfil,
/// aprovar ou recusar o pedido de acesso e desativar ou reativar. O acesso de suporte não muda daqui (404); ninguém muda
/// o próprio perfil nem se desativa (409). Trocar a senha, o perfil ou desativar encerra as sessões abertas.
/// </summary>
public sealed class AcessosNaAdminCommandHandlers(RepositorioUsuarios usuarios, IUsuarioAtual atual, AvisosPorEmail avisos) :
    IRequestHandler<CriarAcessoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<RedefinirSenhaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TrocarPerfilCommand, BaseResult<AvisoDto>>,
    IRequestHandler<DecidirAcessoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AtivarAcessoCommand, BaseResult<AvisoDto>>
{
    private const string Lista = "/admin/usuarios";
    private const string FaltaFazenda =
        "Falta ligar a uma fazenda: em Fazendas e áreas, abra a fazenda e escolha o acesso como dono ou ponha na equipe.";

    public async Task<BaseResult<AvisoDto>> Handle(CriarAcessoCommand request, CancellationToken cancellationToken)
    {
        var login = RegrasUsuario.NormalizarLogin(request.Login);
        var problema = RegrasUsuario.ValidarSenha(request.Senha);
        var perfil = request.Perfil ?? Perfil.Produtor;
        var erros = new Erros()
            .Se(string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length < 2, "nome", "Informe o nome.")
            .Se(login is null, "login", "Informe o celular com DDD ou um e-mail.")
            .Se(problema is not null, "senha", problema ?? "")
            .Se(!Enum.IsDefined(perfil), "perfil", "Escolha o perfil.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (await usuarios.CriarAsync(request.Nome!, login!, perfil, Senhas.GerarHash(request.Senha!), trocarSenha: true, cancellationToken) is null)
            return Erros.Campo<AvisoDto>("login", "Este celular ou e-mail já tem acesso.");
        return Aviso($"Acesso de {request.Nome!.Trim()} criado.",
            $"Entra com {RegrasUsuario.FormatarLogin(login!)} e a senha informada; vai trocar a senha no primeiro acesso." +
            (perfil == Perfil.Produtor ? " " + FaltaFazenda : ""));
    }

    public async Task<BaseResult<AvisoDto>> Handle(RedefinirSenhaCommand request, CancellationToken cancellationToken)
    {
        if (await AlteravelAsync(request.UsuarioId, cancellationToken) is not { } usuario) return NaoEncontrado();
        if (RegrasUsuario.ValidarSenha(request.Senha) is { } problema) return Erros.Campo<AvisoDto>("senha", problema);
        await usuarios.TrocarSenhaAsync(usuario.Id, Senhas.GerarHash(request.Senha!), trocarNoProximoAcesso: true, cancellationToken);
        return Aviso($"Senha de {usuario.Nome} redefinida.", "Vai trocar no próximo acesso. As sessões abertas foram encerradas.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(TrocarPerfilCommand request, CancellationToken cancellationToken)
    {
        if (await AlteravelAsync(request.UsuarioId, cancellationToken) is not { } usuario) return NaoEncontrado();
        if (request.Perfil is not { } perfil || !Enum.IsDefined(perfil)) return Erros.Campo<AvisoDto>("perfil", "Escolha o perfil.");
        if (usuario.Id == atual.Id) return Conflito("Você não pode mudar o próprio perfil.");
        if (perfil == usuario.Perfil) return Aviso($"{usuario.Nome} já é {perfil.Nome().ToLowerInvariant()}.", null, jaRegistrado: true);
        await usuarios.AlterarPerfilAsync(usuario.Id, perfil, cancellationToken);
        return Aviso($"Perfil de {usuario.Nome}: {perfil.Nome().ToLowerInvariant()}.",
            perfil == Perfil.Produtor ? FaltaFazenda : perfil.Profissional() ? "Entra direto na consulta por CAR." : null);
    }

    public async Task<BaseResult<AvisoDto>> Handle(DecidirAcessoCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(request.UsuarioId, cancellationToken) is not { Suporte: false } usuario) return NaoEncontrado();
        // Toque duplo ou outra pessoa decidiu antes
        if (!await usuarios.DecidirAcessoAsync(usuario.Id, request.Aprovar, atual.Id, cancellationToken))
            return Aviso($"O pedido de {usuario.Nome} já foi decidido.", null, jaRegistrado: true);
        if (!request.Aprovar) return Aviso($"Pedido de {usuario.Nome} recusado.", "Não entra. O pedido fica na lista, se quiser aprovar depois.");
        var avisou = await avisos.AcessoAprovadoAsync(usuario, cancellationToken);
        return Aviso($"Acesso de {usuario.Nome} aprovado.",
            $"Já entra com {RegrasUsuario.FormatarLogin(usuario.Login)} e a senha que escolheu, e cadastra a fazenda pelo CAR. "
            + (avisou ? "Mandamos um e-mail avisando a pessoa." : "O e-mail não saiu: avise a pessoa."));
    }

    public async Task<BaseResult<AvisoDto>> Handle(AtivarAcessoCommand request, CancellationToken cancellationToken)
    {
        if (await AlteravelAsync(request.UsuarioId, cancellationToken) is not { } usuario) return NaoEncontrado();
        if (usuario.Id == atual.Id) return Conflito("Você não pode desativar o próprio acesso.");
        await usuarios.AlterarAtivoAsync(usuario.Id, request.Ativo, cancellationToken);
        return Aviso(request.Ativo ? $"Acesso de {usuario.Nome} reativado." : $"Acesso de {usuario.Nome} desativado.", null);
    }

    /// <summary>O acesso de suporte não aparece na lista e não pode ser alterado daqui.</summary>
    private async Task<Usuario?> AlteravelAsync(Guid id, CancellationToken cancelamento) =>
        await usuarios.ObterAsync(id, cancelamento) is { Suporte: false } u ? u : null;

    private static BaseResult<AvisoDto> NaoEncontrado() => BaseResult<AvisoDto>.NaoEncontrado("Acesso não encontrado.");

    private static BaseResult<AvisoDto> Conflito(string mensagem) => BaseResult<AvisoDto>.CreateFailure(mensagem, TipoErro.Conflito);

    private static BaseResult<AvisoDto> Aviso(string titulo, string? detalhe, bool jaRegistrado = false) => BaseResult<AvisoDto>.CreateSuccess(
        new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado, Link: new LinkDoAvisoDto("Acessos", Lista)), titulo);
}

/// <summary>
/// "Processar agora" (porta do OnPost do <c>Admin/Processamentos</c>): só grava um pedido pendente; o job olha a fila de
/// hora em hora. Enquanto o job roda na máquina do responsável (<c>Processamento:JobLeFila</c> desligado): 409.
/// </summary>
public sealed class PedirProcessamentoCommandHandler(RepositorioProcessamentos processamentos, IConfiguration configuracao, IUsuarioAtual usuario)
    : IRequestHandler<PedirProcessamentoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(PedirProcessamentoCommand request, CancellationToken cancellationToken)
    {
        if (!configuracao.GetValue<bool>("Processamento:JobLeFila"))
            return BaseResult<AvisoDto>.CreateFailure("O job ainda roda na máquina do responsável: o resultado vem por arquivo.", TipoErro.Conflito);
        var link = new LinkDoAvisoDto("Processamentos", "/admin/processamentos");
        return await processamentos.PedirAsync(usuario.Id, cancellationToken)
            ? BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Pedido registrado.", "O job começa na próxima hora cheia (aos 17 minutos); acompanhe aqui.",
                Link: link), "Pedido registrado.")
            : BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Já existe um pedido na fila.", "Ele vai atender todas as áreas ativas.", JaRegistrado: true,
                Link: link), "Já existe um pedido na fila.");
    }
}

/// <summary>
/// A fazenda na área técnica (porta dos POSTs do <c>Admin/Fazenda</c>, menos o resultado do script): os dados, o KML com o
/// desenho, cada área, conferir o cadastro pelo CAR, aprovar a divisão feita pelo produtor e a equipe. Fazenda, área,
/// divisão ou membro que não é desta fazenda: 404. A trava do banco (área por cima de outra, o dono na equipe): 409.
/// </summary>
public sealed class FazendaDaAdminCommandHandlers(RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioUsuarios usuarios,
    RepositorioEquipe equipe, RepositorioDivisao divisao, IUsuarioAtual atual) :
    IRequestHandler<AlterarFazendaNaAdminCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ImportarKmlCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AlterarAreaNaAdminCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ConferirFazendaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AprovarDivisaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<PorNaEquipeCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarDaEquipeNaAdminCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Fazenda não encontrada.";

    public async Task<BaseResult<AvisoDto>> Handle(AlterarFazendaNaAdminCommand request, CancellationToken cancellationToken)
    {
        if (await fazendas.ObterAsync(request.Id, cancellationToken) is not { } f) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var donos = (await usuarios.ListarAsync(cancellationToken)).Where(u => u.Ativo || u.Id == f.UsuarioId);
        var erros = FazendaNaAdminCommandHandlers.ValidarDados(request.Nome, request.Municipio, request.Uf, request.DonoId, request.Tarefas, donos,
            out var tarefas);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await fazendas.AlterarAsync(f.Id, request.Nome!, request.Municipio!, request.Uf!, request.DonoId!.Value, tarefas, cancellationToken);
        return Aviso("Dados da fazenda salvos.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ImportarKmlCommand request, CancellationToken cancellationToken)
    {
        if (await fazendas.ObterAsync(request.Id, cancellationToken) is not { } f) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        if (request.Kml is not { Length: > 0 } kml) return Erros.Campo<AvisoDto>("arquivo", "Escolha o arquivo KML.");
        DesenhoKml desenho;
        try
        {
            using var conteudo = new MemoryStream(kml);
            desenho = KmlImportService.Ler(conteudo);
        }
        catch (KmlInvalidoException erro)
        {
            return Erros.Campo<AvisoDto>("arquivo", erro.Message);
        }

        ResultadoImportacao resultado;
        try
        {
            resultado = await fazendas.ImportarDesenhoAsync(f.Id, desenho, cancellationToken);
        }
        catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
        {
            // A trava do banco: área fora da fazenda ou por cima de outra (por exemplo, de uma divisão feita pelo produtor)
            return Erros.Campo<AvisoDto>("arquivo", $"O KML não foi importado. {erro.MessageText} Confira o desenho ou desative a área que ficou por cima.");
        }
        var resumo = string.Join("; ", resultado.Areas.Select(a => $"{a.Nome}: {Formatos.Tarefas(a.Tarefas)}{(a.Nova ? "" : " (desenho atualizado)")}"));
        // Com alerta do KML, amarelo como no monólito
        return Aviso($"KML importado: fazenda com {Formatos.Tarefas(resultado.TarefasFazenda)}.",
            resultado.Aviso is null ? resumo : $"{resultado.Aviso} {resumo}", tipo: resultado.Aviso is null ? TipoDoAviso.Sucesso : TipoDoAviso.Aviso);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AlterarAreaNaAdminCommand request, CancellationToken cancellationToken)
    {
        var lista = await areas.ListarDaFazendaAsync(request.Id, soAtivas: false, cancellationToken);
        if (lista.FirstOrDefault(a => a.Id == request.AreaId) is null) return BaseResult<AvisoDto>.NaoEncontrado("Área não encontrada.");
        var nome = request.Nome?.Trim();
        var erroTarefas = Tarefas.Interpretar(request.Tarefas, out var tarefas);
        var erros = new Erros()
            .Se(string.IsNullOrEmpty(nome) || nome.Length < 2, "nome", "Informe um nome com pelo menos 2 letras.")
            .Se(request.Tipo is not { } tipo || !Enum.IsDefined(tipo), "tipo", "Escolha o tipo da área.")
            .Se(erroTarefas is not null, "tarefas", erroTarefas ?? "");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (await areas.NomeEmUsoAsync(request.Id, nome!, request.AreaId, cancellationToken))
            return Erros.Campo<AvisoDto>("nome", $"Já existe outra área chamada \"{nome}\" nesta fazenda.");
        try
        {
            await areas.AlterarAsync(request.AreaId, nome!, request.Tipo!.Value, request.Ativa, tarefas, request.ReservaLegal, cancellationToken);
        }
        catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
        {
            // Reativar a área que foi dividida, por exemplo: ela fica por cima das partes
            return BaseResult<AvisoDto>.CreateFailure($"A área não foi salva. {erro.MessageText}", TipoErro.Conflito);
        }
        return Aviso($"Área \"{nome}\" salva.", request.Ativa ? null : "Desativada: não aparece para o produtor nem é processada.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ConferirFazendaCommand request, CancellationToken cancellationToken)
    {
        if (await fazendas.ObterAsync(request.Id, cancellationToken) is not { } f) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        // Toque duplo ou já conferida antes
        if (!await fazendas.ConferirAsync(f.Id, atual.Id, cancellationToken)) return Aviso("Não há o que conferir: o cadastro já está conferido.", null, jaRegistrado: true);
        return Aviso("Cadastro conferido.", "O KML das áreas para o script já pode ser baixado (passo 2).");
    }

    public async Task<BaseResult<AvisoDto>> Handle(AprovarDivisaoCommand request, CancellationToken cancellationToken)
    {
        var divisoes = await divisao.DaFazendaAsync(request.Id, cancellationToken);
        if (divisoes.FirstOrDefault(d => d.Id == request.DivisaoId) is not { } escolhida
            || await divisao.AprovarAsync(escolhida.Id, atual.Id, cancellationToken) is not { } resultado)
            return BaseResult<AvisoDto>.NaoEncontrado("Divisão não encontrada.");
        return Aviso($"Divisão de {escolhida.OriginalNome} aprovada.",
            resultado.JaEstavaAprovada ? "Ela já estava aprovada; nada mudou."
            : $"{escolhida.NomeA} e {escolhida.NomeB} já estão no KML das áreas para o script (passo 2): baixe de novo e rode o script desde 2018.",
            jaRegistrado: resultado.JaEstavaAprovada);
    }

    public async Task<BaseResult<AvisoDto>> Handle(PorNaEquipeCommand request, CancellationToken cancellationToken)
    {
        if (await fazendas.ObterAsync(request.Id, cancellationToken) is not { } f) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var membros = await equipe.ListarAsync(f.Id, cancellationToken);
        var pessoa = (await usuarios.ListarAsync(cancellationToken)).FirstOrDefault(u => u.Id == request.UsuarioId);
        // Quem já está na equipe é tratado como reenvio, antes da lista de quem pode entrar
        if (pessoa is not null && membros.Any(m => m.UsuarioId == pessoa.Id)) return Aviso($"{pessoa.Nome} já é da equipe.", null, jaRegistrado: true);
        var erros = new Erros()
            .Se(pessoa is not { Ativo: true, Perfil: Perfil.Produtor } || pessoa.Id == f.UsuarioId, "usuarioId", "Escolha o acesso.")
            .Se(request.Papel is not { } papel || !Enum.IsDefined(papel), "papel", "Escolha o papel: gerente ou vaqueiro.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        try
        {
            if (!await equipe.AdicionarAsync(f.Id, pessoa!.Id, request.Papel!.Value, atual.Id, cancellationToken))
                return Aviso($"{pessoa.Nome} já é da equipe.", null, jaRegistrado: true);
        }
        catch (Npgsql.PostgresException erro) when (erro.SqlState == Npgsql.PostgresErrorCodes.CheckViolation)
        {
            return BaseResult<AvisoDto>.CreateFailure($"Ninguém entrou na equipe. {erro.MessageText}", TipoErro.Conflito);
        }
        return Aviso($"{pessoa.Nome} está na equipe como {NomeDoPapel(request.Papel.Value)}.",
            $"Ao entrar com {RegrasUsuario.FormatarLogin(pessoa.Login)}, vê {f.Nome}.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(TirarDaEquipeNaAdminCommand request, CancellationToken cancellationToken)
    {
        var membros = await equipe.ListarAsync(request.Id, cancellationToken);
        if (membros.FirstOrDefault(m => m.Id == request.MembroId) is not { } quem) return BaseResult<AvisoDto>.NaoEncontrado("Não está na equipe.");
        if (!await equipe.RemoverAsync(request.Id, quem.Id, atual.Id, cancellationToken)) return Aviso($"{quem.Nome} já tinha saído da equipe.", null, jaRegistrado: true);
        return Aviso($"{quem.Nome} saiu da equipe.", "Não vê mais a fazenda. O que lançou fica, com ele como autor.");
    }

    /// <summary>O papel na frase do aviso.</summary>
    public static string NomeDoPapel(PapelEquipe papel) => papel == PapelEquipe.Gerente ? "gerente" : "vaqueiro";

    private static BaseResult<AvisoDto> Aviso(string titulo, string? detalhe = null, bool jaRegistrado = false, string? tipo = null) =>
        BaseResult<AvisoDto>.CreateSuccess(tipo is null ? new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado)
            : new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado) { Tipo = tipo }, titulo);
}

/// <summary>
/// O resultado do script (porta do <c>OnPostResultadoAsync</c> do <c>Admin/Fazenda</c>): grava imagens e leituras das áreas
/// ativas e liberadas, a chuva, a água das represas e os modelos, e já avisa o produtor da foto nova. Mandar o mesmo arquivo
/// de novo não duplica nada. Arquivo que não é do script ou nenhuma zona com área: erro no campo <c>arquivos</c>.
/// </summary>
public sealed class ImportarResultadoCommandHandler(RepositorioFazendas fazendas, RepositorioAreas areas, RepositorioImportacao importacao,
    RepositorioChuva chuva, RepositorioAgua agua, RepositorioModelos modelos, ComparacaoDaFazenda comparacao, RepositorioNotificacoes notificacoes,
    IUsuarioAtual atual, Relogio relogio, ILogger<ImportarResultadoCommandHandler> logger) :
    IRequestHandler<ImportarResultadoCommand, BaseResult<AvisoDto>>
{
    private const string Campo = "arquivos";

    public async Task<BaseResult<AvisoDto>> Handle(ImportarResultadoCommand request, CancellationToken cancellationToken)
    {
        var id = request.Id;
        if (await fazendas.ObterAsync(id, cancellationToken) is null) return BaseResult<AvisoDto>.NaoEncontrado("Fazenda não encontrada.");
        var lista = await areas.ListarDaFazendaAsync(id, soAtivas: false, cancellationToken);

        IReadOnlyList<LinhaCena>? cenas = null;
        IReadOnlyList<LinhaMensal>? mensal = null;
        string? nomeCenas = null;
        (IReadOnlyList<ChuvaDia> Dias, string Fonte)? serieChuva = null;
        IReadOnlyList<RepresaDoScript>? represas = null;
        IReadOnlyList<LinhaAgua>? serieAgua = null;
        IReadOnlyList<LinhaPrevisao>? previsoes = null;
        IReadOnlyList<LinhaAvaliacao>? avaliacoes = null;
        PlanoImportacao plano;
        try
        {
            // Cada arquivo é reconhecido pelo cabeçalho, não pelo nome: o script pode ter sido renomeado
            foreach (var arquivo in request.Arquivos.Where(a => a.Conteudo.Length > 0))
            {
                var nome = Path.GetFileName(arquivo.Nome);
                // Mesmo cabeçalho do serie_cenas.csv, mas com o Landsat sem o ajuste: entraria no lugar dele
                if (ResultadoDoScript.EhCenasBrutas(arquivo.Nome))
                    throw new ArquivoInvalidoException(
                        $"\"{nome}\" não se envia: são as cenas antes do ajuste entre satélites, que ficam na pasta para a próxima rodada. Tire ele da seleção e envie de novo.");
                string? cabecalho;
                using (var leitor = new StreamReader(new MemoryStream(arquivo.Conteudo)))
                    cabecalho = await leitor.ReadLineAsync(cancellationToken);
                using var conteudo = new MemoryStream(arquivo.Conteudo);
                if (ServicoChuva.EhSerieChuva(cabecalho))
                {
                    serieChuva = ServicoChuva.LerSerieChuva(conteudo);
                    continue;
                }
                // Água das represas (agua_represas.py): o desenho das represas e o espelho d'água em cada cena
                switch (ArquivosDeAgua.Identificar(cabecalho))
                {
                    case ArquivoDeAgua.Represas:
                        represas = ArquivosDeAgua.LerRepresas(conteudo);
                        continue;
                    case ArquivoDeAgua.SerieAgua:
                        serieAgua = ArquivosDeAgua.LerSerie(conteudo);
                        continue;
                }
                // Modelos de previsão do pipeline (base de ML): as previsões e o teste no passado
                switch (ArquivosDeModelo.Identificar(cabecalho))
                {
                    case ArquivoDeModelo.Previsoes:
                        previsoes = ArquivosDeModelo.LerPrevisoes(conteudo);
                        continue;
                    case ArquivoDeModelo.Avaliacao:
                        avaliacoes = ArquivosDeModelo.LerAvaliacoes(conteudo);
                        continue;
                }
                switch (ResultadoDoScript.Identificar(cabecalho))
                {
                    case ArquivoDoScript.SerieCenas:
                        if (nomeCenas is not null)
                            throw new ArquivoInvalidoException(
                                $"Vieram dois arquivos de cenas (\"{nomeCenas}\" e \"{nome}\"). Envie só o serie_cenas.csv.");
                        cenas = ResultadoDoScript.Ler(conteudo);
                        nomeCenas = nome;
                        break;
                    case ArquivoDoScript.SerieMensal:
                        mensal = ResultadoDoScript.LerMensal(conteudo);
                        break;
                    default:
                        throw new ArquivoInvalidoException(
                            $"\"{nome}\" não é um arquivo do script. Envie o serie_cenas.csv (e, se quiser, o serie_mensal.csv, o serie_chuva.csv e os arquivos dos modelos).");
                }
            }
            // Sem as cenas do pasto: só a chuva, a água das represas e/ou os modelos
            if (cenas is null && mensal is null
                && (serieChuva is not null || represas is not null || serieAgua is not null || previsoes is not null || avaliacoes is not null))
            {
                var partes = new List<string>();
                if (serieChuva is { } soChuva)
                {
                    await chuva.GravarChuvaAsync(id, soChuva.Fonte, soChuva.Dias, cancellationToken);
                    partes.Add("Chuva: " + ResumoChuva(soChuva.Dias));
                }
                var (textoAgua, atualizadas) = await ImportarAguaAsync(id, lista, represas, serieAgua, cancellationToken);
                if (textoAgua is not null) partes.Add(textoAgua);
                if (await ImportarModelosAsync(atualizadas, previsoes, avaliacoes, cancellationToken) is { } textoModelos) partes.Add(textoModelos);
                return Aviso("Arquivos importados.", string.Join(" ", partes));
            }
            if (cenas is null)
                throw new ArquivoInvalidoException(mensal is null
                    ? "Escolha o arquivo serie_cenas.csv da pasta resultado/."
                    : "Falta o serie_cenas.csv: as leituras vêm dele. O serie_mensal.csv sozinho só serve para conferir.");
            // Pelo nome original: a área renomeada para o produtor ("Manga de baixo") segue recebendo a zona area_aberta.
            // A parte de divisão que espera a aprovação ainda não recebe leitura.
            plano = ResultadoDoScript.Planejar(cenas, lista.Where(a => a.Ativa && a.LeituraLiberada).Select(a => (a.Id, a.NomeOriginal)));
        }
        catch (ArquivoInvalidoException erro)
        {
            return Erros.Campo<AvisoDto>(Campo, erro.Message);
        }
        if (plano.Leituras.Count == 0)
            return Erros.Campo<AvisoDto>(Campo, "Nenhuma linha do arquivo corresponde a uma área ativa desta fazenda. As zonas do script precisam ter o " +
                $"mesmo nome das áreas (ex.: \"area_aberta\" → \"Área aberta\"). Zonas no arquivo: {string.Join(", ", plano.ZonasIgnoradas.Keys)}.");

        // Com o serie_mensal.csv junto, confere se o sistema chega nas mesmas medianas mensais que o script
        string? conferencia = null;
        var divergiu = false;
        if (mensal is not null)
        {
            var c = ResultadoDoScript.Conferir(cenas, mensal);
            divergiu = !c.Confere;
            conferencia = c.Confere
                ? $"Conferido com o serie_mensal.csv: as {c.MesesConferidos} medianas mensais batem" +
                  (c.MesesComEmpate > 0 ? $" ({c.MesesComEmpate} delas com outra escolha entre versões da mesma cena no mesmo dia, que o script antigo fazia ao acaso)." : ".")
                : $"Atenção: {c.Divergencias.Count} medianas mensais não batem com o serie_mensal.csv (arquivos de rodadas diferentes?): " +
                  string.Join("; ", c.Divergencias.Take(5)) + (c.Divergencias.Count > 5 ? "…" : ".");
        }

        var resultado = await importacao.GravarAsync(id, nomeCenas!, plano, atual.Id, relogio.Hoje.Year, conferencia, cancellationToken);
        if (serieChuva is { } comChuva)
            await chuva.GravarChuvaAsync(id, comChuva.Fonte, comChuva.Dias, cancellationToken);
        var (textoDaAgua, depois) = await ImportarAguaAsync(id, lista, represas, serieAgua, cancellationToken);
        if (await ImportarModelosAsync(depois, previsoes, avaliacoes, cancellationToken) is { } textoDosModelos)
            textoDaAgua = textoDaAgua is null ? textoDosModelos : $"{textoDaAgua} {textoDosModelos}";
        // A foto nova já avisa o produtor (sino do topo), sem esperar a rodada de hora em hora
        try { await comparacao.NotificarAsync(id, notificacoes, relogio.Hoje, cancellationToken); }
        catch (Exception erro) when (erro is not OperationCanceledException) { logger.NotificacoesFalharam(id, erro); }
        // Imagens recusadas pela trava ou medianas que não batem com o serie_mensal.csv: amarelo, como no monólito
        var atencao = plano.CenasRecusadas.Count > 0 || divergiu;
        return Aviso("Resultado do script importado.",
            RepositorioImportacao.Resumo(resultado, plano) + (conferencia is null ? "" : " " + conferencia)
            + (serieChuva is { } enviada ? " Chuva: " + ResumoChuva(enviada.Dias) : "") + (textoDaAgua is null ? "" : " " + textoDaAgua),
            atencao ? TipoDoAviso.Aviso : TipoDoAviso.Sucesso);
    }

    /// <summary>
    /// Represas do <c>represas.csv</c> viram áreas do tipo represa (pelo nome original) e o <c>serie_agua.csv</c> vira as
    /// medições do espelho d'água. Devolve o resumo para o aviso (nulo sem arquivo de água) e as áreas como ficaram.
    /// </summary>
    private async Task<(string? Texto, IReadOnlyList<Area> Areas)> ImportarAguaAsync(Guid id, IReadOnlyList<Area> lista, IReadOnlyList<RepresaDoScript>? represas,
        IReadOnlyList<LinhaAgua>? serie, CancellationToken cancelamento)
    {
        if (represas is null && serie is null) return (null, lista);
        var partes = new List<string>();
        if (represas is { Count: > 0 })
        {
            var (novas, atualizadas, fora) = await agua.ImportarRepresasAsync(id, represas, cancelamento);
            partes.Add($"Represas: {novas} novas e {atualizadas} já cadastradas (confira o nome e o desenho no mapa).");
            if (fora.Count > 0)
                partes.Add($"Fora do desenho da fazenda, entraram desativadas: {string.Join(", ", fora)}. Ative na lista de áreas só se o gado bebe lá.");
            lista = await areas.ListarDaFazendaAsync(id, soAtivas: false, cancelamento);
        }
        if (serie is not null)
        {
            var plano = ArquivosDeAgua.Planejar(serie, lista.Where(a => a.Ativa && a.Tipo == TipoArea.Represa).Select(a => (a.Id, a.NomeOriginal)));
            if (plano.Leituras.Count > 0)
            {
                var (novas, atualizadas) = await agua.GravarAsync(id, "serie_agua.csv", plano, atual.Id, cancelamento);
                partes.Add($"Água: {novas} medições novas e {atualizadas} atualizadas.");
            }
            // Represa desativada (a de fora da fazenda, por exemplo) não recebe medição; a que não existe pede o represas.csv
            var desativadas = lista.Where(a => !a.Ativa && a.Tipo == TipoArea.Represa).Select(a => a.NomeOriginal).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var deDesativadas = plano.RepresasIgnoradas.Keys.Where(desativadas.Contains).ToList();
            var semCadastro = plano.RepresasIgnoradas.Keys.Except(deDesativadas).ToList();
            if (deDesativadas.Count > 0)
                partes.Add($"Água das represas desativadas não gravada: {string.Join(", ", deDesativadas)}.");
            if (semCadastro.Count > 0)
                partes.Add($"Sem represa com o mesmo nome, ignoradas: {string.Join(", ", semCadastro)} (envie o represas.csv junto).");
        }
        return (string.Join(" ", partes), lista);
    }

    /// <summary>Previsões e testes dos modelos, ligados às áreas ativas pelo nome original (como as zonas do pasto).</summary>
    private async Task<string?> ImportarModelosAsync(IReadOnlyList<Area> lista, IReadOnlyList<LinhaPrevisao>? previsoes, IReadOnlyList<LinhaAvaliacao>? avaliacoes,
        CancellationToken cancelamento)
    {
        if (previsoes is null && avaliacoes is null) return null;
        var plano = ArquivosDeModelo.Planejar(previsoes ?? [], avaliacoes ?? [], lista.Where(a => a.Ativa).Select(a => (a.Id, a.NomeOriginal)));
        var (p, a) = await modelos.GravarAsync(plano, cancelamento);
        var aprovados = plano.Avaliacoes.Count(x => PortaoDoModelo.Avaliar(x.Linha).Aprovado);
        var texto = $"Modelos: {p} previsões e {a} testes gravados" +
            (plano.Avaliacoes.Count > 0 ? $"; {aprovados} de {plano.Avaliacoes.Count} testes passam no portão" : "") + ".";
        return plano.ZonasIgnoradas.Count == 0 ? texto
            : $"{texto} Zonas sem área ativa, ignoradas: {string.Join(", ", plano.ZonasIgnoradas.Select(z => $"{z.Key} ({z.Value})"))}.";
    }

    private static string ResumoChuva(IReadOnlyList<ChuvaDia> dias) =>
        $"{dias.Count} dias de chuva, de {dias[0].Data:dd/MM/yyyy} a {dias[^1].Data:dd/MM/yyyy}, " +
        $"{dias.Sum(d => d.Mm).ToString("#,##0", Formatos.PtBr)} mm no total.";

    private static BaseResult<AvisoDto> Aviso(string titulo, string detalhe, string tipo = TipoDoAviso.Sucesso) =>
        BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe) { Tipo = tipo }, titulo);
}

/// <summary>
/// Corrigir um alimento do catálogo (porta do OnPost do <c>Admin/Alimentos</c>). Vale para as cópias novas; as que as
/// fazendas já têm não mudam (cada fazenda corrige a sua pelo laudo). Código que não está no catálogo: 404.
/// </summary>
public sealed class CorrigirAlimentoCommandHandler(RepositorioIngredientes ingredientes, IUsuarioAtual usuario) :
    IRequestHandler<CorrigirAlimentoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(CorrigirAlimentoCommand request, CancellationToken cancellationToken)
    {
        var catalogo = await ingredientes.CatalogoAsync(cancellationToken);
        if (catalogo.FirstOrDefault(c => c.Codigo == request.Codigo) is not { } item) return BaseResult<AvisoDto>.NaoEncontrado("Alimento não encontrado.");
        var (ms, pb, ndt, fdn, ee) = (Numeros.Ler(request.Ms), Numeros.Ler(request.Pb), Numeros.Ler(request.Ndt), Numeros.Ler(request.Fdn), Numeros.Ler(request.Ee));
        var fonte = request.Fonte?.Trim() ?? "";
        var erros = new Erros().Juntar(ServicoDieta.ValidarIngrediente(request.Nome, request.Classe, ms, pb, ndt, fdn, ee, null))
            .Se(fonte.Length is < 3 or > 300, "fonte", "Diga de onde vêm os números (de 3 a 300 letras).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var dados = new DadosIngrediente(request.Nome!.Trim(), request.Classe!.Value, request.NaoUsual,
            new ComposicaoIngrediente(ms!.Value, pb!.Value, ndt!.Value, fdn!.Value, ee!.Value), null, null);
        if (!await ingredientes.CorrigirCatalogoAsync(item.Codigo, dados, fonte, request.AValidar, usuario.Id, cancellationToken))
            return BaseResult<AvisoDto>.NaoEncontrado("Alimento não encontrado.");
        var titulo = $"{dados.Nome} corrigido no catálogo.";
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, "Vale para quem adicionar daqui em diante. Os alimentos que as fazendas já têm não mudam."), titulo);
    }
}

/// <summary>
/// Mudar os parâmetros das contas (porta dos OnPost do <c>Admin/Confinamento</c> e do <c>Admin/Pasto</c>). Cada mudança
/// fica no histórico, com quem mudou e por quê; nada se apaga. Chave que não está no catálogo: 404.
/// </summary>
public sealed class ParametrosNaAdminCommandHandlers(RepositorioParametros parametros, RepositorioParametrosPasto parametrosPasto, IUsuarioAtual usuario) :
    IRequestHandler<MudarParametroConfinamentoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MudarParametroPastoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(MudarParametroConfinamentoCommand request, CancellationToken cancellationToken)
    {
        if (CatalogoParametros.Obter(request.Chave) is not { } parametro) return BaseResult<AvisoDto>.NaoEncontrado("Parâmetro não encontrado.");
        var valor = Numeros.Ler(request.Valor);
        var erros = new Erros().Se(CatalogoParametros.ValidarValor(parametro, valor) is not null, "valor", CatalogoParametros.ValidarValor(parametro, valor) ?? "");
        Motivo(erros, request.Motivo, "Diga por que mudou (ex.: boletim da Embrapa de 2027, conferido pelo zootecnista).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await parametros.GravarAsync(parametro.Chave, null, valor!.Value, request.Motivo, usuario.Id, cancellationToken);
        return Aviso($"{parametro.Nome}: agora {CatalogoParametros.Formatar(valor.Value)} {parametro.Unidade}.",
            "Vale para as contas novas das fazendas que não têm número próprio. A mudança fica no histórico.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(MudarParametroPastoCommand request, CancellationToken cancellationToken)
    {
        if (CatalogoParametrosPasto.Achar(request.Chave) is not { } parametro) return BaseResult<AvisoDto>.NaoEncontrado("Parâmetro não encontrado.");
        var valor = Numeros.Ler(request.Valor);
        var erroValor = valor is not { } v ? "Informe o valor." : CatalogoParametrosPasto.ValidarValor(parametro, v);
        var fonte = request.Fonte?.Trim() ?? "";
        var erros = new Erros().Se(erroValor is not null, "valor", erroValor ?? "")
            .Se(fonte.Length is > 0 and < 3, "fonte", "Use pelo menos 3 letras (ou deixe em branco).")
            .Se(fonte.Length > 300, "fonte", "Use até 300 letras.");
        Motivo(erros, request.Motivo, "Diga por que mudou (ex.: conferido pelo zootecnista).");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        await parametrosPasto.GravarAsync(parametro.Chave, valor!.Value, request.Motivo, request.Fonte, request.Provisorio, usuario.Id, cancellationToken);
        return Aviso($"{parametro.Nome}: agora {CatalogoParametros.Formatar(valor.Value)} {parametro.Unidade}.",
            "Vale para as contas de todas as fazendas. A mudança fica no histórico.");
    }

    private static void Motivo(Erros erros, string? texto, string exemplo)
    {
        var motivo = texto?.Trim() ?? "";
        erros.Se(motivo.Length < 3, "motivo", exemplo).Se(motivo.Length > 300, "motivo", "Use até 300 letras.");
    }

    private static BaseResult<AvisoDto> Aviso(string titulo, string detalhe) => BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe), titulo);
}

/// <summary>
/// Cadastrar ou corrigir um modelo do catálogo de protocolos (porta do OnPost do <c>Admin/Protocolos</c>). A cópia que a
/// fazenda já fez é dela: corrigir aqui não muda. Nada se apaga: o que sai do ar fica não publicado. Nome repetido:
/// campo <c>nome</c>; modelo que não existe: 404.
/// </summary>
public sealed class GravarModeloProtocoloCommandHandler(RepositorioModelosProtocolo catalogo, IUsuarioAtual usuario) :
    IRequestHandler<GravarModeloProtocoloCommand, BaseResult<AvisoDto>>
{
    private const string NomeRepetido = "Já existe um modelo com esse nome.";

    public async Task<BaseResult<AvisoDto>> Handle(GravarModeloProtocoloCommand request, CancellationToken cancellationToken)
    {
        var modelos = await catalogo.ListarAsync(soPublicados: false, cancellationToken);
        if (request.Id is { } id && modelos.All(m => m.Id != id)) return BaseResult<AvisoDto>.NaoEncontrado("Modelo não encontrado.");
        var digitadas = request.Semanas ?? [];
        var linhas = Enumerable.Range(0, ServicoProtocolo.MaximoDeSemanas)
            .Select(i => (digitadas.ElementAtOrDefault(i)?.Min, digitadas.ElementAtOrDefault(i)?.Max)).ToList();
        var (dados, semanas, problemas) = ServicoCatalogoProtocolos.Validar(new FormModeloProtocolo(request.Nome, request.Fase, request.Para ?? [], request.ComoDar,
            request.Cuidados, request.AvisoRegiao, request.Fonte, request.FonteLink, request.AValidar, request.Nota, request.Publicado, request.Ordem, linhas));
        var erros = new Erros().Juntar(problemas)
            .Se(dados is not null && modelos.Any(m => m.Id != request.Id && string.Equals(m.Nome.Trim(), dados.Nome, StringComparison.OrdinalIgnoreCase)),
                "nome", NomeRepetido);
        if (erros.Algum || dados is null) return erros.Falha<AvisoDto>();

        var gravou = request.Id is { } corrigir
            ? await catalogo.CorrigirAsync(corrigir, dados, semanas, usuario.Id, cancellationToken)
            : await catalogo.CriarAsync(dados, semanas, usuario.Id, cancellationToken) is not null;
        if (!gravou) return Erros.Campo<AvisoDto>("nome", NomeRepetido);
        var titulo = $"{(semanas.Count == 0 ? "Orientação" : "Modelo")} {(request.Id is null ? "cadastrado" : "corrigido")}: {dados.Nome}.";
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo,
            !dados.Publicado ? "Não publicado: o produtor ainda não vê."
            : semanas.Count == 0 ? "O produtor vê em Orientações para a seca."
            : "Vale para quem usar daqui em diante. O que as fazendas já copiaram não muda."), titulo);
    }
}

/// <summary>
/// As notas do clima na região (porta dos OnPost do <c>Admin/Clima</c>): criar, alterar, encerrar hoje (sai do painel e
/// fica no histórico do período em que valeu) e apagar. Nota que não existe: 404.
/// </summary>
public sealed class NotasDoClimaCommandHandlers(RepositorioClima clima, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<GravarNotaClimaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EncerrarNotaClimaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ApagarNotaClimaCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrada = "Nota não encontrada.";

    public async Task<BaseResult<AvisoDto>> Handle(GravarNotaClimaCommand request, CancellationToken cancellationToken)
    {
        var texto = request.Texto?.Trim() ?? "";
        var fonte = request.Fonte?.Trim() ?? "";
        var ufs = ContextoClimatico.LerUfs(request.Ufs);
        var erros = new Erros()
            .Se(texto.Length < 10, "texto", "Escreva a nota para o produtor (pelo menos 10 letras).")
            .Se(texto.Length > ContextoClimatico.TamanhoMaximoTexto, "texto", $"A nota pode ter até {ContextoClimatico.TamanhoMaximoTexto} letras: ela é discreta.")
            .Se(fonte.Length < 3, "fonte", "Informe a fonte (ex.: NOAA, boletim de 12 de novembro de 2026).")
            .Se(fonte.Length > ContextoClimatico.TamanhoMaximoFonte, "fonte", $"A fonte pode ter até {ContextoClimatico.TamanhoMaximoFonte} letras.")
            .Se(request.Inicio is null, "inicio", "Informe desde quando a nota vale.")
            .Se(request.Fim is { } fim && request.Inicio is { } inicio && fim < inicio, "fim", "O fim não pode ser antes do começo.")
            .Se(request.Fenomeno is not { } fenomeno || !Enum.IsDefined(fenomeno), "fenomeno", "Escolha o fenômeno.")
            .Se(ufs is null, "ufs", "Use as siglas das UFs separadas por vírgula (ex.: BA, PE, CE), ou deixe vazio para todas.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        if (await clima.GravarAsync(request.Id, request.Fenomeno!.Value, request.Texto!, request.Fonte!, request.Inicio!.Value, request.Fim, ufs!, usuario.Id,
                cancellationToken) == 0)
            return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        return Aviso(request.Id is null ? "Nota do clima criada." : "Nota do clima atualizada.", "O produtor vê a nota no painel e no histórico enquanto ela vale.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(EncerrarNotaClimaCommand request, CancellationToken cancellationToken)
    {
        if (await clima.ObterAsync(request.Id, cancellationToken) is not { } nota) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);
        var hoje = relogio.Hoje;
        var fim = hoje < nota.Inicio ? nota.Inicio : hoje;
        await clima.GravarAsync(nota.Id, nota.Fenomeno, nota.Texto, nota.Fonte, nota.Inicio, fim, nota.Ufs, usuario.Id, cancellationToken);
        return Aviso("Nota encerrada.", "Ela sai do painel e continua no histórico do período em que valeu.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ApagarNotaClimaCommand request, CancellationToken cancellationToken) =>
        await clima.ApagarAsync(request.Id, cancellationToken) ? Aviso("Nota apagada.", null) : BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrada);

    private static BaseResult<AvisoDto> Aviso(string titulo, string? detalhe) => BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe), titulo);
}

/// <summary>
/// As cotações na área técnica (porta dos OnPost do <c>Admin/Cotacoes</c> e do <c>Admin/CotacoesDoDia</c>): lançar de outra
/// fonte, o ponto da praça, excluir a lançada por engano (sai das contas, fica no histórico), "Buscar agora" e "Lançar o dia".
/// </summary>
public sealed class CotacoesNaAdminCommandHandlers(RepositorioCotacoes cotacoes, BuscaDeCotacoesAgora buscaAgora, IUsuarioAtual usuario, Relogio relogio) :
    IRequestHandler<LancarCotacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GravarPontoDaPracaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ExcluirCotacaoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<BuscarCotacoesAgoraCommand, BaseResult<AvisoDto>>,
    IRequestHandler<LancarDiaCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(LancarCotacaoCommand request, CancellationToken cancellationToken)
    {
        var (peso, preco) = (Numeros.Ler(request.PesoReferenciaKg), Numeros.Ler(request.Preco));
        var erros = new Erros().Juntar(ServicoCotacao.ValidarManual(request.Categoria is { } c && Enum.IsDefined(c) ? c : null,
                request.Unidade is { } u && Enum.IsDefined(u) ? u : null, peso, request.Praca, request.Uf, request.Data, preco, request.Fonte, request.Url,
                relogio.Hoje, naFazenda: false))
            .Se(!string.IsNullOrWhiteSpace(request.PesoReferenciaKg) && peso is null, "pesoReferenciaKg", "Informe o peso em kg, ex.: 375.")
            .Se(!string.IsNullOrWhiteSpace(request.Preco) && preco is null, "preco", "Informe o preço em reais, ex.: 410.");
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var gravou = await cotacoes.LancarAsync(null, request.Categoria!.Value, request.Unidade!.Value, peso, request.Praca!, request.Uf!, request.Data!.Value,
            preco!.Value, request.Fonte!, request.Url, usuario.Id, request.Envio, cancellationToken);
        return Aviso(gravou ? "Cotação lançada." : "Essa cotação já estava lançada.", "Ela entra nas contas a partir de agora, se for a mais nova da categoria.",
            jaRegistrado: !gravou);
    }

    public async Task<BaseResult<AvisoDto>> Handle(GravarPontoDaPracaCommand request, CancellationToken cancellationToken)
    {
        var escolhida = (await cotacoes.PracasAsync(cancellationToken)).FirstOrDefault(p => $"{p.Uf}|{p.PracaChave}" == request.Praca);
        if (escolhida is null) return Erros.Campo<AvisoDto>("praca", "Escolha a praça.");
        if (ServicoCotacao.LerPonto(request.Ponto, out var erro) is not var (latitude, longitude)) return Erros.Campo<AvisoDto>("ponto", erro ?? "");
        await cotacoes.GravarPontoDaPracaAsync(escolhida.Uf, escolhida.PracaChave, latitude, longitude, usuario.Id, cancellationToken);
        return Aviso($"Ponto de {escolhida.Praca} gravado.", "O produtor passa a ver a distância dessa praça até a fazenda.");
    }

    public async Task<BaseResult<AvisoDto>> Handle(ExcluirCotacaoCommand request, CancellationToken cancellationToken) =>
        await cotacoes.ExcluirAsync(request.Id, null, usuario.Id, cancellationToken)
            ? Aviso("Cotação excluída.", "Ela saiu das contas e continua no histórico.")
            : BaseResult<AvisoDto>.NaoEncontrado("Cotação não encontrada.");

    public Task<BaseResult<AvisoDto>> Handle(BuscarCotacoesAgoraCommand request, CancellationToken cancellationToken)
    {
        if (!buscaAgora.Iniciar(request.Fonte, usuario.Id)) return Task.FromResult(BaseResult<AvisoDto>.NaoEncontrado("Fonte não encontrada."));
        var titulo = request.Fonte switch { "seagri" => "Busca na SEAGRI-BA iniciada.", "bolsa" => "Busca na bolsa iniciada.", _ => "Busca na AgroDoc iniciada." };
        return Task.FromResult(Aviso(titulo, "Consulte as cotações daqui a pouco para ver o que veio."));
    }

    public async Task<BaseResult<AvisoDto>> Handle(LancarDiaCommand request, CancellationToken cancellationToken)
    {
        var categoria = request.Categoria ?? CategoriaCotacao.BoiGordo;
        if (!Enum.IsDefined(categoria)) return Erros.Campo<AvisoDto>("categoria", "Escolha a categoria.");
        if (request.Envio is not { } envio) return Erros.Campo<AvisoDto>("envio", "Falta o código do envio: abra o \"Lançar o dia\" de novo.");
        var linhas = request.Linhas is { Count: > 0 } l ? l : [new LinhaDoDiaDigitada(null, "BA", null, true)];
        var (lancar, problemas) = ServicoCotacao.ValidarDia(categoria, [.. linhas.Select(x => new LinhaDoDia(x.Praca, x.Uf, x.Preco, x.Lancar))],
            request.Data, request.Fonte, request.Endereco, envio, relogio.Hoje);
        if (problemas.Remove("Url", out var erroUrl)) problemas["Endereco"] = erroUrl;
        var erros = new Erros().Juntar(problemas);
        if (erros.Algum) return erros.Falha<AvisoDto>();
        var gravadas = await cotacoes.LancarDiaAsync(categoria, request.Data!.Value, request.Fonte!.Trim(),
            string.IsNullOrWhiteSpace(request.Endereco) ? null : request.Endereco.Trim(), lancar, usuario.Id, cancellationToken);
        var dia = request.Data.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        // Verde e com o dia, como no monólito (não o azul do reenvio)
        if (gravadas == 0) return Aviso("Essas cotações já estavam lançadas.", $"{categoria.Nome()}, {dia}.", jaRegistrado: true, tipo: TipoDoAviso.Sucesso);
        var titulo = gravadas == 1 ? "1 cotação lançada." : $"{gravadas} cotações lançadas.";
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, $"{categoria.Nome()}, {dia}. {(request.Data > relogio.Hoje ? "Elas entram nas contas à meia-noite." : "Elas entram nas contas a partir de agora.")}",
            Destaque: gravadas == 1 ? "Cotação lançada" : $"{gravadas} cotações lançadas"), titulo);
    }

    private static BaseResult<AvisoDto> Aviso(string titulo, string detalhe, bool jaRegistrado = false, string? tipo = null) =>
        BaseResult<AvisoDto>.CreateSuccess(tipo is null ? new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado)
            : new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado) { Tipo = tipo }, titulo);
}
