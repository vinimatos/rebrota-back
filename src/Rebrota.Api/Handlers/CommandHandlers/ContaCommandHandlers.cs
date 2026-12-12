using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Minha conta (porta dos OnPost do <c>Conta/Index</c>, do <c>Conta/Criacao</c> e do <c>Conta/Termo</c>): salvar as preferências, responder o que cria e aceitar o termo.</summary>
public sealed class ContaCommandHandlers(RepositorioUsuarios usuarios, RepositorioPrivacidade privacidade, IUsuarioAtual atual, IConfiguration configuracao,
    Rebrota.Core.Servicos.Frases frases) :
    IRequestHandler<SalvarPreferenciasCommand, BaseResult<AvisoDto>>,
    IRequestHandler<ResponderCriaCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AceitarTermoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(SalvarPreferenciasCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is null) return BaseResult<AvisoDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        await usuarios.SalvarPreferenciasAsync(atual.Id, request.TemaEscuro, request.Notificacoes, cancellationToken);
        await usuarios.SalvarCriaAsync(atual.Id, PedirAcessoCommandHandler.Criacoes(request.Cria), cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Preferências salvas.", "Valem em todos os aparelhos em que você entrar."), "Preferências salvas.");
    }

    /// <summary>"O que você cria?": pelo menos uma criação; respondido, o login não pergunta mais.</summary>
    public async Task<BaseResult<AvisoDto>> Handle(ResponderCriaCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is null) return BaseResult<AvisoDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        var cria = PedirAcessoCommandHandler.Criacoes(request.Cria);
        if (cria.Count == 0) return Erros.Campo<AvisoDto>("cria", frases.Cadastro.CriaErro);
        await usuarios.SalvarCriaAsync(atual.Id, cria, cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto(frases.Cadastro.PerguntaCriaSalvo), frases.Cadastro.PerguntaCriaSalvo);
    }

    public async Task<BaseResult<AvisoDto>> Handle(AceitarTermoCommand request, CancellationToken cancellationToken)
    {
        if (TermoDeUsoFilter.Versao(configuracao) is not { } versao) return BaseResult<AvisoDto>.NaoEncontrado("Não há termo de uso em vigor.");
        // Aceitar o que a pessoa leu: se o termo mudou enquanto ela lia, mostra o novo
        if (request.Versao?.Trim() != versao)
            return BaseResult<AvisoDto>.CreateFailure("O termo mudou enquanto você lia. Leia a versão nova e aceite de novo.", TipoErro.Conflito);
        await privacidade.AceitarAsync(atual.Id, versao, cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Termo aceito.", $"Versão {versao}."), "Termo aceito.");
    }
}
