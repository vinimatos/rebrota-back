using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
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
public sealed class AcessosNaAdminCommandHandlers(RepositorioUsuarios usuarios, IUsuarioAtual atual) :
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
        return request.Aprovar
            ? Aviso($"Acesso de {usuario.Nome} aprovado.",
                $"Já entra com {RegrasUsuario.FormatarLogin(usuario.Login)} e a senha que escolheu, e cadastra a fazenda pelo CAR. O Rebrota ainda não manda e-mail: avise a pessoa.")
            : Aviso($"Pedido de {usuario.Nome} recusado.", "Não entra. O pedido fica na lista, se quiser aprovar depois.");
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
        return Aviso($"KML importado: fazenda com {Formatos.Tarefas(resultado.TarefasFazenda)}.",
            resultado.Aviso is null ? resumo : $"{resultado.Aviso} {resumo}");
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

    private static BaseResult<AvisoDto> Aviso(string titulo, string? detalhe = null, bool jaRegistrado = false) =>
        BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(titulo, detalhe, JaRegistrado: jaRegistrado), titulo);
}
