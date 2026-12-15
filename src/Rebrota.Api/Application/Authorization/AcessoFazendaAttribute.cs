using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Authorization;

/// <summary>
/// Toda rota com <c>{fazendaId}</c> leva este atributo (o teste de arquitetura confere). Ele lê a fazenda, aplica
/// <see cref="RegrasDeAcesso"/> do Core e responde 404 (fazenda de outro, vaqueiro no dinheiro) ou 403 (só leitura)
/// antes do handler rodar. Quando o suporte grava em nome do dono e dá certo, a ação vai para a trilha
/// (<see cref="Trilha"/>, obrigatória em gravação).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, Inherited = true)]
public sealed class AcessoFazendaAttribute : TypeFilterAttribute
{
    public const string ParametroDaRota = "fazendaId";

    public AcessoFazendaAttribute(UsoDaFazenda uso) : base(typeof(AcessoFazendaFilter))
    {
        Uso = uso;
        Arguments = [this];
        // Roda antes dos outros filtros de ação: nada da fazenda é lido sem a conferência
        Order = -1000;
    }

    public UsoDaFazenda Uso { get; }

    /// <summary>Gado, estoque, custos e outros dados que são do produtor: o administrador comum não vê (404).</summary>
    public bool DadosDoProdutor { get; init; }

    /// <summary>Preço, custo, venda ou conta: o vaqueiro não vê (404).</summary>
    public bool Dinheiro { get; init; }

    /// <summary>
    /// Só quem cuida do cadastro da fazenda (o dono, o gerente e o suporte): o vaqueiro não chega (404), como nos
    /// primeiros passos do protótipo.
    /// </summary>
    public bool SemVaqueiro { get; init; }

    /// <summary>
    /// Só quem é da fazenda: o dono e a equipe (gerente e vaqueiro). O administrador e o suporte que não são da fazenda
    /// não chegam (404). As telas do pasto, por decisão do responsável.
    /// </summary>
    public bool SoQuemEDaFazenda { get; init; }

    /// <summary>O que foi feito, em palavras, para a trilha do suporte ("cadastrou um lote").</summary>
    public string? Trilha { get; init; }
}

public sealed class AcessoFazendaFilter(AcessoFazendaAttribute regra, RepositorioFazendas fazendas, RepositorioSuporte suporte,
    IUsuarioAtual usuario, ContextoDaFazenda contexto) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var cancelamento = context.HttpContext.RequestAborted;
        if (!Guid.TryParse(context.RouteData.Values[AcessoFazendaAttribute.ParametroDaRota]?.ToString(), out var fazendaId)
            || !usuario.Autenticado
            || await fazendas.ObterAsync(fazendaId, cancelamento) is not { } fazenda)
        {
            context.Result = NaoEncontrada();
            return;
        }

        var acesso = RegrasDeAcesso.Na(fazenda, usuario.QuemPede);
        var decisao = (regra.SemVaqueiro && acesso.Papel == PapelEquipe.Vaqueiro) || (regra.SoQuemEDaFazenda && !acesso.DaFazenda)
            ? DecisaoDeAcesso.NaoEncontrada
            : RegrasDeAcesso.Decidir(acesso, regra.Uso, regra.DadosDoProdutor, regra.Dinheiro);
        switch (decisao)
        {
            case DecisaoDeAcesso.NaoEncontrada:
                context.Result = NaoEncontrada();
                return;
            case DecisaoDeAcesso.SoLeitura:
                context.Result = new ObjectResult(BaseResult<object>.CreateFailure(RegrasDeAcesso.AvisoSoLeitura, TipoErro.Proibido))
                    { StatusCode = StatusCodes.Status403Forbidden };
                return;
        }

        contexto.Definir(fazenda, acesso);
        var feito = await next();

        // Trilha do suporte: só o que gravou de fato (2xx, sem exceção)
        if (regra.Uso != UsoDaFazenda.Ler && acesso.EmNomeDoDono && feito.Exception is null && Gravou(feito.Result))
        {
            var dono = fazenda.DonoNome ?? "o produtor";
            await suporte.RegistrarAsync(usuario.Nome, fazenda.UsuarioId,
                $"{fazenda.Nome}, em nome de {dono}: {contexto.TrilhaDetalhada ?? regra.Trilha ?? "gravou na fazenda"}.", CancellationToken.None);
        }
    }

    /// <summary>A resposta do controller ainda não foi escrita: o status vem do resultado (sem status, 200).</summary>
    internal static bool Gravou(IActionResult? resultado) =>
        resultado is not null && ((resultado as Microsoft.AspNetCore.Mvc.Infrastructure.IStatusCodeActionResult)?.StatusCode ?? 200) is >= 200 and < 300;

    private static NotFoundObjectResult NaoEncontrada() => new(BaseResult<object>.NaoEncontrado("Fazenda não encontrada."));
}
