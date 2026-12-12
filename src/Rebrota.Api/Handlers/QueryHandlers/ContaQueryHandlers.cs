using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>Minha conta (porta dos OnGet do <c>Conta/Index</c> e do <c>Conta/Termo</c>): as preferências e o termo de uso.</summary>
public sealed class ContaQueryHandlers(RepositorioUsuarios usuarios, RepositorioPrivacidade privacidade, IUsuarioAtual atual, IConfiguration configuracao) :
    IRequestHandler<PreferenciasQuery, BaseResult<PreferenciasDto>>,
    IRequestHandler<TermoQuery, BaseResult<TermoDto>>
{
    public async Task<BaseResult<PreferenciasDto>> Handle(PreferenciasQuery request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is not { } u) return BaseResult<PreferenciasDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        return BaseResult<PreferenciasDto>.CreateSuccess(new PreferenciasDto(u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.TemaEscuro, u.Notificacoes,
            [.. u.Criacoes.Select(c => c.Banco())], [.. Enum.GetValues<Criacao>().Select(c => new CriacaoParaMarcarDto(c.Banco(), c.Nome()))]));
    }

    /// <summary>Sem termo configurado: 404 (não há o que aceitar).</summary>
    public async Task<BaseResult<TermoDto>> Handle(TermoQuery request, CancellationToken cancellationToken)
    {
        if (TermoDeUsoFilter.Versao(configuracao) is not { } versao) return BaseResult<TermoDto>.NaoEncontrado("Não há termo de uso em vigor.");
        return BaseResult<TermoDto>.CreateSuccess(new TermoDto(versao, configuracao["Sistema:Termo:Url"]?.Trim() is { Length: > 0 } link ? link : null,
            await privacidade.AceitouAsync(atual.Id, versao, cancellationToken)));
    }
}
