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
public sealed class ContaQueryHandlers(RepositorioUsuarios usuarios, RepositorioPrivacidade privacidade, IUsuarioAtual atual, IConfiguration configuracao,
    Rebrota.Core.Servicos.Frases frases) :
    IRequestHandler<PreferenciasQuery, BaseResult<PreferenciasDto>>,
    IRequestHandler<PerguntaCriaQuery, BaseResult<PerguntaCriaDto>>,
    IRequestHandler<TermoQuery, BaseResult<TermoDto>>
{
    public async Task<BaseResult<PreferenciasDto>> Handle(PreferenciasQuery request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is not { } u) return BaseResult<PreferenciasDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        return BaseResult<PreferenciasDto>.CreateSuccess(new PreferenciasDto(u.Nome, RegrasUsuario.FormatarLogin(u.Login), u.Notificacoes,
            [.. u.Criacoes.Select(c => c.Banco())], ParaMarcar(), u.Email, u.EmailConfirmadoEm is not null));
    }

    public async Task<BaseResult<PerguntaCriaDto>> Handle(PerguntaCriaQuery request, CancellationToken cancellationToken)
    {
        if (await usuarios.ObterAsync(atual.Id, cancellationToken) is not { } u) return BaseResult<PerguntaCriaDto>.CreateFailure("Entre de novo.", TipoErro.NaoAutenticado);
        var t = frases.Cadastro;
        return BaseResult<PerguntaCriaDto>.CreateSuccess(new PerguntaCriaDto(t.PerguntaCriaTitulo, t.PerguntaCriaTexto, t.PerguntaCriaSalvar,
            t.PerguntaCriaDepois, t.CriaRotulo, t.CriaAjuda, ParaMarcar(), [.. u.Criacoes.Select(c => c.Banco())]));
    }

    /// <summary>As criações na ordem e com os nomes do protótipo (os mesmos em Minha conta, "O que você cria?" e no cadastro).</summary>
    internal static IReadOnlyList<CriacaoParaMarcarDto> ParaMarcar() =>
        [.. Enum.GetValues<Criacao>().Select(c => new CriacaoParaMarcarDto(c.Banco(), c.Nome()))];

    /// <summary>Sem termo configurado: 404 (não há o que aceitar).</summary>
    public async Task<BaseResult<TermoDto>> Handle(TermoQuery request, CancellationToken cancellationToken)
    {
        if (TermoDeUsoFilter.Versao(configuracao) is not { } versao) return BaseResult<TermoDto>.NaoEncontrado("Não há termo de uso em vigor.");
        return BaseResult<TermoDto>.CreateSuccess(new TermoDto(versao, configuracao["Sistema:Termo:Url"]?.Trim() is { Length: > 0 } link ? link : null,
            await privacidade.AceitouAsync(atual.Id, versao, cancellationToken)));
    }
}

/// <summary>As criações para marcar em "Criar meu acesso": abre sem login, e não lê nada da pessoa.</summary>
public sealed class CriacoesDoCadastroQueryHandler : IRequestHandler<CriacoesDoCadastroQuery, BaseResult<IReadOnlyList<CriacaoParaMarcarDto>>>
{
    public Task<BaseResult<IReadOnlyList<CriacaoParaMarcarDto>>> Handle(CriacoesDoCadastroQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(BaseResult<IReadOnlyList<CriacaoParaMarcarDto>>.CreateSuccess(ContaQueryHandlers.ParaMarcar()));
}
