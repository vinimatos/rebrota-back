using MediatR;
using Rebrota.Api.Application;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// A tela de cadastrar a fazenda pelo CAR (porta do OnGet do <c>Cadastro/Fazenda</c>): só o produtor (os outros perfis
/// recebem 404); conta as fazendas dele à espera da conferência (no limite, a busca nem aparece).
/// </summary>
public sealed class CadastroDaFazendaQueryHandler(RepositorioFazendas fazendas, IUsuarioAtual usuario, Frases frases, IConfiguration configuracao)
    : IRequestHandler<CadastroDaFazendaQuery, BaseResult<CadastroDaFazendaDto>>
{
    public async Task<BaseResult<CadastroDaFazendaDto>> Handle(CadastroDaFazendaQuery request, CancellationToken cancellationToken)
    {
        if (!usuario.Produtor) return BaseResult<CadastroDaFazendaDto>.NaoEncontrado("Só o produtor cadastra a fazenda pelo CAR.");
        var textos = frases.Cadastro;
        var aConferir = await fazendas.AConferirDoProdutorAsync(usuario.Id, cancellationToken);
        var temFazenda = (await fazendas.ListarAsync(usuario.Id, cancellationToken)).Count > 0;
        var numero = new string((configuracao["Sistema:WhatsApp"] ?? "").Where(char.IsAsciiDigit).ToArray());
        var suporte = numero.Length > 0 ? $"https://wa.me/{numero}?text={Uri.EscapeDataString(textos.MensagemSuporte)}" : null;
        return BaseResult<CadastroDaFazendaDto>.CreateSuccess(new CadastroDaFazendaDto(aConferir, aConferir >= ServicoCadastro.MaximoAConferir,
            Frases.Preencher(textos.Limite, ("n", ServicoCadastro.MaximoAConferir)), temFazenda, suporte));
    }
}
