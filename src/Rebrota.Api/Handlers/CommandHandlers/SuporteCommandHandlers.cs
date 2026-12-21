using MediatR;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Handlers.QueryHandlers;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// As ações de socorro do suporte (porta dos POSTs de <c>Suporte/Index</c> e <c>Suporte/Usuario</c>): criar acesso de
/// qualquer perfil, desbloquear, senha temporária, encerrar sessões, desativar, perfil e a equipe. Cada ação que muda algo
/// vai para a trilha do suporte, com a mesma frase do protótipo. Nas próprias, só desbloquear vale (as outras: 409).
/// </summary>
public sealed class SuporteCommandHandlers(RepositorioUsuarios usuarios, RepositorioSuporte suporte, RepositorioFazendas fazendas, RepositorioEquipe equipe,
    IUsuarioAtual atual) :
    IRequestHandler<CriarAcessoPeloSuporteCommand, BaseResult<SenhaTemporariaDto>>,
    IRequestHandler<DesbloquearAcessoCommand, BaseResult<AvisoDto>>,
    IRequestHandler<GerarSenhaTemporariaCommand, BaseResult<SenhaTemporariaDto>>,
    IRequestHandler<EncerrarSessoesCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AtivarAcessoPeloSuporteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MudarPerfilPeloSuporteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<EntrarNaEquipePeloSuporteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MudarPapelPeloSuporteCommand, BaseResult<AvisoDto>>,
    IRequestHandler<TirarDaEquipePeloSuporteCommand, BaseResult<AvisoDto>>
{
    private const string NaoEncontrado = "Acesso não encontrado.";
    private const string EmSi = "Use a troca de senha da sua conta: as ações de socorro valem só para os outros acessos.";
    private const string NinguemEntrou = "Ninguém entrou na equipe.";

    public async Task<BaseResult<SenhaTemporariaDto>> Handle(CriarAcessoPeloSuporteCommand request, CancellationToken cancellationToken)
    {
        var login = RegrasUsuario.NormalizarLogin(request.Login);
        // Sem perfil é erro, nunca administrador: o acesso novo só tem o poder que alguém escolheu na tela
        var perfil = request.Perfil ?? default;
        var erros = new Erros()
            .Se(string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length < 2, "nome", "Informe o nome.")
            .Se(login is null, "login", "Informe o celular com DDD ou um e-mail.")
            .Se(request.Perfil is null || !Enum.IsDefined(perfil), "perfil", "Escolha o perfil.");
        if (erros.Algum) return erros.Falha<SenhaTemporariaDto>();
        var senha = RegrasUsuario.GerarSenhaTemporaria();
        if (await usuarios.CriarAsync(request.Nome!, login!, perfil, Senhas.GerarHash(senha), trocarSenha: true, cancellationToken) is not { } id)
            return Erros.Campo<SenhaTemporariaDto>("login", "Este celular ou e-mail já tem acesso.");
        var nome = request.Nome!.Trim();
        await suporte.RegistrarAsync(atual.Nome, id, $"Criou o acesso ({perfil.Nome()}) de {nome}.", cancellationToken);
        var aviso = new AvisoDto("Acesso criado.", $"{nome} · {perfil.Nome()}", Id: id.ToString(), Link: new LinkDoAvisoDto(nome, SuporteQueryHandlers.Link(id)));
        return BaseResult<SenhaTemporariaDto>.CreateSuccess(new SenhaTemporariaDto(aviso, senha), aviso.Titulo);
    }

    public Task<BaseResult<AvisoDto>> Handle(DesbloquearAcessoCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: true, async u =>
        {
            await usuarios.DesbloquearAsync(u.Id, cancellationToken);
            return new Feito($"Desbloqueou o acesso de {u.Nome}.", "Acesso desbloqueado.");
        }, cancellationToken);

    public async Task<BaseResult<SenhaTemporariaDto>> Handle(GerarSenhaTemporariaCommand request, CancellationToken cancellationToken)
    {
        var senha = RegrasUsuario.GerarSenhaTemporaria();
        var feito = await AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            await usuarios.TrocarSenhaAsync(u.Id, Senhas.GerarHash(senha), trocarNoProximoAcesso: true, cancellationToken);
            return new Feito($"Gerou senha temporária para {u.Nome}.", "Senha temporária gerada.", "Passe a senha à pessoa: ela troca no próximo acesso.");
        }, cancellationToken);
        return feito.Success
            ? BaseResult<SenhaTemporariaDto>.CreateSuccess(new SenhaTemporariaDto(feito.Data!, senha), feito.Data!.Titulo)
            : feito.Campos is { } campos ? BaseResult<SenhaTemporariaDto>.CreateFailure(campos, feito.Message)
            : BaseResult<SenhaTemporariaDto>.CreateFailure(feito.Message, feito.TipoErro);
    }

    public Task<BaseResult<AvisoDto>> Handle(EncerrarSessoesCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            await usuarios.EncerrarSessoesAsync(u.Id, cancellationToken);
            return new Feito($"Encerrou as sessões abertas de {u.Nome}.", "Sessões encerradas em todos os aparelhos.");
        }, cancellationToken);

    public Task<BaseResult<AvisoDto>> Handle(AtivarAcessoPeloSuporteCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            await usuarios.AlterarAtivoAsync(u.Id, request.Ativo, cancellationToken);
            return request.Ativo
                ? new Feito($"Reativou o acesso de {u.Nome}.", "Acesso reativado.")
                : new Feito($"Desativou o acesso de {u.Nome}.", "Acesso desativado.");
        }, cancellationToken);

    public Task<BaseResult<AvisoDto>> Handle(MudarPerfilPeloSuporteCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            if (request.Perfil is not { } perfil || !Enum.IsDefined(perfil)) return Feito.Campo("perfil", "Escolha o perfil.");
            if (perfil == u.Perfil) return Feito.NadaMudou();
            await usuarios.AlterarPerfilAsync(u.Id, perfil, cancellationToken);
            return new Feito($"Mudou o perfil de {u.Nome} de {u.Perfil.Nome()} para {perfil.Nome()}.", $"Agora é {perfil.Nome().ToLowerInvariant()}.");
        }, cancellationToken);

    public Task<BaseResult<AvisoDto>> Handle(EntrarNaEquipePeloSuporteCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            if (!SuporteQueryHandlers.PodeSerDaEquipe(u)) return Feito.Conflito($"{NinguemEntrou} Só acesso de produtor entra na equipe de uma fazenda.");
            var fazenda = request.FazendaId is { } fazendaId ? await fazendas.ObterAsync(fazendaId, cancellationToken) : null;
            var erros = new Erros()
                .Se(fazenda is null, "fazendaId", "Escolha a fazenda.")
                .Se(fazenda is not null && fazenda.UsuarioId == u.Id, "fazendaId", $"{u.Nome} é o dono de {fazenda?.Nome}.")
                .Se(request.Papel is not { } p || !Enum.IsDefined(p), "papel", "Escolha o papel: gerente ou vaqueiro.");
            if (erros.Algum) return new Feito(null, "", Resultado: erros.Falha<AvisoDto>());
            var papel = request.Papel!.Value;
            try
            {
                if (!await equipe.AdicionarAsync(fazenda!.Id, u.Id, papel, atual.Id, cancellationToken))
                    return new Feito(null, $"{u.Nome} já é da equipe de {fazenda.Nome}.", "Para mudar o papel, use a lista de fazendas.", JaRegistrado: true,
                        Tipo: TipoDoAviso.Aviso);
            }
            catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation)
            {
                return Feito.Conflito($"{NinguemEntrou} {erro.MessageText}");
            }
            return new Feito($"Pôs {u.Nome} na equipe de {fazenda.Nome} como {FazendaDaAdminCommandHandlers.NomeDoPapel(papel)}.",
                $"{u.Nome} está na equipe de {fazenda.Nome} como {FazendaDaAdminCommandHandlers.NomeDoPapel(papel)}.",
                $"Ao entrar com {RegrasUsuario.FormatarLogin(u.Login)}, vê a fazenda.");
        }, cancellationToken);

    public Task<BaseResult<AvisoDto>> Handle(MudarPapelPeloSuporteCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            if (await VinculoAsync(u.Id, request.AcessoId, cancellationToken) is not { Papel: { } antes } vinculo) return Feito.NaoEncontrado();
            if (request.Papel is not { } papel || !Enum.IsDefined(papel)) return Feito.Campo("papel", "Escolha o papel: gerente ou vaqueiro.");
            if (papel == antes) return Feito.NadaMudou();
            if (!await equipe.TrocarPapelAsync(request.AcessoId, papel, atual.Id, cancellationToken))
                return Feito.Conflito("Esse vínculo acabou de mudar. Confira a lista e tente de novo.");
            return new Feito($"Mudou o papel de {u.Nome} em {vinculo.Nome} de {FazendaDaAdminCommandHandlers.NomeDoPapel(antes)} para {FazendaDaAdminCommandHandlers.NomeDoPapel(papel)}.",
                $"Em {vinculo.Nome}, {u.Nome} agora é {FazendaDaAdminCommandHandlers.NomeDoPapel(papel)}.",
                papel == PapelEquipe.Vaqueiro ? "Deixa de abrir as telas de dinheiro." : "Vê e lança tudo, como o dono, menos a equipe.");
        }, cancellationToken);

    public Task<BaseResult<AvisoDto>> Handle(TirarDaEquipePeloSuporteCommand request, CancellationToken cancellationToken) =>
        AgirAsync(request.Id, permitirEmSi: false, async u =>
        {
            if (await VinculoAsync(u.Id, request.AcessoId, cancellationToken) is not { Papel: { } papel } vinculo) return Feito.NaoEncontrado();
            if (!await equipe.RemoverAsync(vinculo.FazendaId, request.AcessoId, atual.Id, cancellationToken))
                return Feito.Conflito("Esse vínculo acabou de mudar. Confira a lista e tente de novo.");
            return new Feito($"Tirou {u.Nome} da equipe de {vinculo.Nome} (era {FazendaDaAdminCommandHandlers.NomeDoPapel(papel)}).",
                $"{u.Nome} saiu da equipe de {vinculo.Nome}.", "Não vê mais a fazenda. O que lançou fica, com ele como autor.");
        }, cancellationToken);

    // O vínculo de equipe tem de ser deste usuário (o id vem da rota)
    private async Task<FazendaDoUsuario?> VinculoAsync(Guid usuarioId, long acesso, CancellationToken cancelamento) =>
        (await equipe.FazendasDoUsuarioAsync(usuarioId, cancelamento)).FirstOrDefault(v => v.AcessoId == acesso);

    /// <summary>
    /// O que a ação fez: a frase da trilha (nula quando nada mudou) e o aviso; ou, em <see cref="Resultado"/>, a recusa.
    /// <see cref="Tipo"/>: a cor do aviso, como no monólito: "Nada mudou." em verde, "já é da equipe" em amarelo.
    /// </summary>
    private sealed record Feito(string? Trilha, string Aviso, string? Detalhe = null, bool JaRegistrado = false, BaseResult<AvisoDto>? Resultado = null,
        string Tipo = TipoDoAviso.Sucesso)
    {
        public static Feito NadaMudou() => new(null, "Nada mudou.", JaRegistrado: true);
        public static Feito Campo(string campo, string mensagem) => new(null, "", Resultado: Erros.Campo<AvisoDto>(campo, mensagem));
        public static Feito Conflito(string mensagem) => new(null, "", Resultado: BaseResult<AvisoDto>.CreateFailure(mensagem, TipoErro.Conflito));
        public static Feito NaoEncontrado() => new(null, "", Resultado: BaseResult<AvisoDto>.NaoEncontrado("Esse vínculo não está mais ativo."));
    }

    // Aplica a ação e registra na trilha (só o que mudou algo)
    private async Task<BaseResult<AvisoDto>> AgirAsync(Guid id, bool permitirEmSi, Func<Usuario, Task<Feito>> acao, CancellationToken cancelamento)
    {
        if (await usuarios.ObterAsync(id, cancelamento) is not { } usuario) return BaseResult<AvisoDto>.NaoEncontrado(NaoEncontrado);
        if (!permitirEmSi && usuario.Id == atual.Id) return BaseResult<AvisoDto>.CreateFailure(EmSi, TipoErro.Conflito);
        var feito = await acao(usuario);
        if (feito.Resultado is { } recusa) return recusa;
        if (feito.Trilha is not null) await suporte.RegistrarAsync(atual.Nome, usuario.Id, feito.Trilha, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(feito.Aviso, feito.Detalhe, JaRegistrado: feito.JaRegistrado) { Tipo = feito.Tipo }, feito.Aviso);
    }
}
