using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Commands;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;

namespace Rebrota.Api.Handlers.CommandHandlers;

/// <summary>Minha conta (porta dos OnPost do <c>Conta/Index</c> e do <c>Conta/Termo</c>): salvar as preferências e aceitar o termo.</summary>
public sealed class ContaCommandHandlers(RepositorioUsuarios usuarios, RepositorioPrivacidade privacidade, IUsuarioAtual atual, IConfiguration configuracao) :
    IRequestHandler<SalvarPreferenciasCommand, BaseResult<AvisoDto>>,
    IRequestHandler<AceitarTermoCommand, BaseResult<AvisoDto>>
{
    public async Task<BaseResult<AvisoDto>> Handle(SalvarPreferenciasCommand request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is null) return BaseResult<AvisoDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        await usuarios.SalvarPreferenciasAsync(atual.Id, request.TemaEscuro, request.Notificacoes, cancellationToken);
        await usuarios.SalvarCriaAsync(atual.Id, PedirAcessoCommandHandler.Criacoes(request.Cria), cancellationToken);
        return BaseResult<AvisoDto>.CreateSuccess(new AvisoDto("Preferências salvas.", "Valem em todos os aparelhos em que você entrar."), "Preferências salvas.");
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
