using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Application.Servicos;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// "Vender, segurar ou confinar?" de um lote de corte no pasto (porta de <c>Gado/Comparar</c>). Com engorda planejada, os
/// três caminhos até a data em que ela terminaria; sem plano, vender hoje e segurar até o fim do mês em que a chuva
/// costuma pegar na fazenda (sem invernos medidos que bastem, <see cref="DiasSemChuva"/> dias). Tela de dinheiro.
/// </summary>
public sealed class CompararQueryHandler(ContextoDaFazenda contexto, ItensDaFazenda itens, RepositorioGado gado, RepositorioCiclos ciclos,
    RepositorioChuva chuva, ContasDoCiclo contas, ComparadorDoLote comparador, RepositorioParametros parametros, ServicoCenariosDeChuva regraCenarios,
    Frases frases, Relogio relogio) : IRequestHandler<CompararQuery, BaseResult<CompararDto>>
{
    /// <summary>Sem plano e sem data da chuva: quantos dias segurar na conta.</summary>
    public const int DiasSemChuva = 90;

    public async Task<BaseResult<CompararDto>> Handle(CompararQuery request, CancellationToken cancelamento)
    {
        if (await itens.LoteAsync(request.LoteId, cancelamento) is not { } lote || await gado.ResumoAsync(lote.Id, cancelamento) is not { } resumo)
            return BaseResult<CompararDto>.NaoEncontrado("Lote não encontrado.");
        var hoje = relogio.Hoje;
        var t = frases.Confinamento;
        var fazenda = contexto.Fazenda;
        CompararDto Resposta(string? semConta, IReadOnlyList<CicloConfinamento> planos, CicloConfinamento? plano, ComparacaoDto? comparacao,
            IReadOnlyList<string> cenarios, string? aviso) =>
            new(resumo.Nome, semConta, [.. planos.Select(p => new PlanoNaEscolhaDto(p.Id, p.Nome))], plano?.Id, comparacao, regraCenarios.Titulo,
                regraCenarios.Intro, cenarios, aviso, contexto.SoLeitura, contexto.EmNomeDe);

        if (ServicoCotacao.CategoriaParaVenda(lote.Categoria) is not { } categoria)
            return BaseResult<CompararDto>.CreateSuccess(Resposta(t.CompararSoBovino, [], null, null, [], null), t.CompararLoteTitulo);
        if (resumo.PesoKg is null)
            return BaseResult<CompararDto>.CreateSuccess(Resposta(t.CompararLoteSemPeso, [], null, null, [], null), t.CompararLoteTitulo);

        IReadOnlyList<CicloConfinamento> planos = [.. (await ciclos.ListarAsync(fazenda.Id, cancelamento)).Where(c => c.Status == StatusCiclo.Planejado)];
        // Sem escolha: o plano deste lote, senão o mais novo; "plano=" vazio: sem confinar
        var plano = request.PlanoEnviado ? planos.FirstOrDefault(c => c.Id == request.Plano)
            : planos.FirstOrDefault(c => c.Dados.LoteId == lote.Id) ?? (planos.Count > 0 ? planos[0] : null);
        var doLote = await comparador.LoteAsync(fazenda.Id, resumo, hoje, cancelamento);

        var historico = await chuva.ChuvaAsync(fazenda.Id, ServicoPainel.InicioDoHistorico, hoje, cancelamento);
        var epoca = EpocaDasChuvas.Da(historico, hoje);
        var invernos = ServicoInverno.AnoAAno(historico, epoca, hoje);
        string? ateAChuva = null;
        Comparacao? cmp;
        PrecoDeReferencia? arroba;
        ParametrosConfinamento numeros;
        if (plano is not null)
        {
            var (n, projetados) = await contas.ProjetarAsync(fazenda.Id, [plano], cancelamento);
            (numeros, arroba) = (n, projetados[0].Projecao.Arroba);
            cmp = ServicoComparador.Comparar(plano.Dados, projetados[0].Fases, n, arroba, projetados[0].Projecao.BoiMagro, doLote, hoje);
        }
        else
        {
            numeros = await parametros.ParametrosAsync(fazenda.Id, cancelamento);
            (arroba, var magro) = await contas.PrecosAsync(fazenda.Id, categoria, numeros, cancelamento);
            var alvo = ServicoComidaParaASeca.Alvo(invernos, epoca, hoje);
            var dias = alvo is { } a ? a.Data.DayNumber - hoje.DayNumber : DiasSemChuva;
            if (alvo is not null) ateAChuva = Frases.Preencher(t.CompararAteAChuva, ("data", Datas.PorExtenso(alvo.Data, hoje)));
            cmp = ServicoComparador.CompararSemPlano(numeros, arroba, magro, doLote, hoje, dias);
        }
        if (cmp is null) return BaseResult<CompararDto>.CreateSuccess(Resposta(t.CompararSemPreco, planos, plano, null, [], null), t.CompararLoteTitulo);

        // Segurar até a chuva de cada cenário, com o mesmo preço de hoje
        var (arrobaHoje, magroHoje) = await contas.PrecosAsync(fazenda.Id, categoria, numeros, cancelamento);
        var porCenario = ServicoCenariosDeChuva.Cenarios(invernos, epoca, hoje)
            .Select(c => (c, ServicoComparador.CompararSemPlano(numeros, arrobaHoje, magroHoje, doLote, hoje, c.Ate.DayNumber - hoje.DayNumber)))
            .Where(x => x.Item2 is not null).Select(x => (x.c, x.Item2!.Segurar)).ToList();
        var (cenarios, aviso) = regraCenarios.SegurarNosCenarios(porCenario, t, hoje);
        // Até quando segurar fica no "Ver mais" do cartão de segurar, não solto no alto da página
        var f = ServicoComparador.Frases(cmp, doLote, t, hoje);
        if (ateAChuva is not null) f = f with { Segurar = [f.Segurar[0], ateAChuva, .. f.Segurar.Skip(1)] };
        var tela = new ComparacaoNaTela(cmp, f, doLote, numeros, plano?.Dados, arroba, hoje, plano is null ? $"/fazenda/{fazenda.Id}/confinamento" : null);
        return BaseResult<CompararDto>.CreateSuccess(Resposta(null, planos, plano, ComparacaoParaTela.Montar(tela, frases), cenarios, aviso),
            t.CompararLoteTitulo);
    }
}
