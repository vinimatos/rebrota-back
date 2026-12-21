using MediatR;
using Npgsql;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure.Seguranca;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>
/// A equipe (porta do <c>Fazenda/Equipe</c>): pôr uma pessoa (criando o acesso com senha temporária, se ela não tem) e
/// tirar. O administrador, o suporte e o próprio dono não entram na equipe (o banco também recusa).
/// </summary>
public sealed class EquipeCommandHandlers(ContextoDaFazenda contexto, RepositorioEquipe equipe, RepositorioUsuarios usuarios, IUsuarioAtual usuario) :
    IRequestHandler<AdicionarNaEquipeCommand, BaseResult<MembroNovoDto>>,
    IRequestHandler<RemoverDaEquipeCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<MembroNovoDto>> Handle(AdicionarNaEquipeCommand request, CancellationToken cancelamento)
    {
        var login = RegrasUsuario.NormalizarLogin(request.Login);
        var existente = login is null ? null : await usuarios.ObterPorLoginAsync(login, cancelamento);
        var erros = new Erros()
            .Se(login is null, "login", "Informe o celular com DDD ou um e-mail.")
            .Se(request.Papel is not { } papel || !Enum.IsDefined(papel), "papel", "Escolha o papel.")
            .Se(existente is null && (string.IsNullOrWhiteSpace(request.Nome) || request.Nome.Trim().Length < 2), "nome", "Informe o nome.")
            .Se(existente is { } e && (e.Perfil == Perfil.Admin || e.Suporte || e.Id == contexto.Fazenda.UsuarioId), "login", "Esse acesso já vê a fazenda.");
        if (erros.Algum) return erros.Falha<MembroNovoDto>();

        string? senha = null;
        var membroId = existente?.Id;
        if (membroId is null)
        {
            senha = RegrasUsuario.GerarSenhaTemporaria();
            membroId = await usuarios.CriarAsync(request.Nome!.Trim(), login!, Perfil.Produtor, Senhas.GerarHash(senha), trocarSenha: true, cancelamento);
            if (membroId is null) return Erros.Campo<MembroNovoDto>("login", "Esse celular ou e-mail acabou de ganhar acesso. Tente de novo.");
        }
        try
        {
            if (!await equipe.AdicionarAsync(contexto.Id, membroId.Value, request.Papel!.Value, usuario.Id, cancelamento))
                return Erros.Campo<MembroNovoDto>("login", "Essa pessoa já é da equipe.");
        }
        catch (PostgresException erro) when (erro.SqlState == PostgresErrorCodes.CheckViolation)
        {
            return Erros.Campo<MembroNovoDto>("login", "Esse acesso já vê a fazenda.");
        }
        var aviso = new AvisoDto("Pessoa na equipe.", senha is null
            ? "Ela já tinha acesso ao Rebrota: agora vê esta fazenda."
            : "Passe a ela o celular ou e-mail e a senha temporária abaixo. Ela troca a senha no primeiro acesso.", Destaque: "Pessoa na equipe",
            Id: membroId.Value.ToString());
        return BaseResult<MembroNovoDto>.CreateSuccess(new MembroNovoDto(aviso, senha), aviso.Titulo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(RemoverDaEquipeCommand request, CancellationToken cancelamento) =>
        await equipe.RemoverAsync(contexto.Id, request.MembroId, usuario.Id, cancelamento)
            ? BaseResult<AvisoDto>.CreateSuccess(new("Tirado da equipe.", "Ele não vê mais a fazenda. O que lançou fica, com ele como autor."), "Tirado da equipe.")
            : BaseResult<AvisoDto>.NaoEncontrado("Essa pessoa não está na equipe.");
}

/// <summary>Primeiros passos (porta dos <c>OnPost*</c> do <c>Fazenda/PrimeirosPassos</c>).</summary>
public sealed class PrimeirosPassosCommandHandlers(ContextoDaFazenda contexto, PrimeirosPassosDaFazenda passos, RepositorioPrimeirosPassos repositorio,
    IUsuarioAtual usuario, Frases frases) :
    IRequestHandler<ConfirmarPastosCommand, BaseResult<AvisoDto>>,
    IRequestHandler<MarcarPassoCommand, BaseResult<AvisoDto>>
{
    private FrasesPrimeirosPassos Textos => frases.PrimeirosPassos;

    public async Task<BaseResult<AvisoDto>> Handle(ConfirmarPastosCommand request, CancellationToken cancelamento)
    {
        await repositorio.ConfirmarPastosAsync(contexto.Id, usuario.Id, cancelamento);
        return BaseResult<AvisoDto>.CreateSuccess(new(Textos.ConfirmadoSalvo), Textos.ConfirmadoSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(MarcarPassoCommand request, CancellationToken cancelamento)
    {
        // "pesagem" → Pesagem; o que não é passo responde 404
        if (Enum.GetValues<PassoInicial>().Cast<PassoInicial?>().FirstOrDefault(p => p!.Value.Banco() == request.Passo) is not { } tipo)
            return BaseResult<AvisoDto>.NaoEncontrado("Passo não encontrado.");
        string titulo;
        switch (request.Marca)
        {
            case MarcaDoPasso.NaoUso:
                // Só no passo que a regra deixa (pastos, rebanho, pesagem e água do lote, não)
                if ((await passos.MontarAsync(contexto.Fazenda, contexto.Acesso, cancelamento)).Passos.FirstOrDefault(p => p.Tipo == tipo) is not { PodeNaoUsar: true })
                    return BaseResult<AvisoDto>.NaoEncontrado("Este passo não pode ser deixado de lado.");
                await repositorio.NaoUsoAsync(contexto.Id, tipo, usuario.Id, cancelamento);
                titulo = Textos.NaoUsoSalvo;
                break;
            case MarcaDoPasso.Depois:
                if ((await passos.MontarAsync(contexto.Fazenda, contexto.Acesso, cancelamento)).Passos.FirstOrDefault(p => p.Tipo == tipo) is not { Situacao: SituacaoPasso.Falta })
                    return BaseResult<AvisoDto>.NaoEncontrado("Este passo não está faltando.");
                await repositorio.AdiarAsync(contexto.Id, tipo, usuario.Id, cancelamento);
                titulo = Textos.FazerDepoisSalvo;
                break;
            default:
                await repositorio.DesmarcarAsync(contexto.Id, tipo, cancelamento);
                titulo = Textos.VoltouSalvo;
                break;
        }
        return BaseResult<AvisoDto>.CreateSuccess(new(titulo, Textos.DoPasso(tipo).Titulo), titulo);
    }
}
