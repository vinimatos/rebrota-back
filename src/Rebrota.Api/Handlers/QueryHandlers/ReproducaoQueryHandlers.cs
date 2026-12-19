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
/// A reprodução da fazenda (porta de <c>Gado/Reproducao</c> com as frases que a view montava). O vaqueiro abre, sem os
/// valores em reais.
/// </summary>
public sealed class ReproducaoQueryHandler(ContextoDaFazenda contexto, ReproducaoDaFazendaWeb reproducao, ServicoReproducao regra, RepositorioGado gado,
    Frases frases, Relogio relogio) : IRequestHandler<ReproducaoQuery, BaseResult<ReproducaoDto>>
{
    public async Task<BaseResult<ReproducaoDto>> Handle(ReproducaoQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var comDinheiro = contexto.VeDinheiro;
        var dados = await reproducao.CarregarAsync(contexto.Fazenda, comDinheiro, cancelamento);
        var r = dados.Situacao;
        var estacao = r.Estacao;
        var t = frases.Reproducao;
        var gestacao = dados.Numeros.Gestacao(Especie.Bovino);

        IReadOnlyList<PartosPrevistos> partos = [];
        ConcepcaoCedo? cedo = null;
        if (estacao is not null)
        {
            partos = ServicoReproducao.Partos(estacao, dados.ExamesDaEstacao, gestacao);
            cedo = regra.Cedo(estacao, dados.ExamesDaEstacao, dados.Arroba);
        }
        // A estação que vale para a previsão: a de agora ou, sem ela, a próxima
        IReadOnlyList<NascimentosEsperados> nascimentos = (estacao ?? r.Proxima) is { } paraNascer
            ? ServicoReproducao.Nascimentos(paraNascer, (await gado.ListarDaFazendaAsync(contexto.Id, cancelamento)).Select(l => l.Categoria), dados.Numeros)
            : [];
        // Os que pedem atenção primeiro: exame atrasado, na hora, examinados, cedo
        static int Ordem(LoteNaEstacao l) => l.Situacao switch
        {
            SituacaoNaEstacao.Atrasado => 0, SituacaoNaEstacao.HoraDoExame => 1, SituacaoNaEstacao.Examinado => 2, _ => 3,
        };
        var lotes = estacao is null ? [] : r.Lotes.OrderBy(Ordem).Select(l => new LoteNaReproducaoDto(l.Lote.Id, l.Lote.Nome, l.Lote.Quantidade, l.Situacao,
            l.Situacao is SituacaoNaEstacao.HoraDoExame or SituacaoNaEstacao.Atrasado, regra.Lote(l, estacao, hoje), l.Diagnostico?.Id)).ToList();
        var podeExaminar = estacao is not null && hoje >= estacao.Inicio.AddDays(ServicoReproducao.DiasAteOExame) && !contexto.SoLeitura;

        return BaseResult<ReproducaoDto>.CreateSuccess(new(
            estacao, estacao is null ? null : regra.Estacao(estacao, hoje),
            r.Proxima, r.Proxima is null ? null : regra.Estacao(r.Proxima, hoje),
            (r.Proxima ?? estacao)?.Id,
            r.Proxima is null && estacao is not null && hoje > estacao.Fim,
            dados.TemMatrizes,
            podeExaminar,
            estacao is null ? null : regra.Total(r),
            lotes,
            estacao is null ? null : regra.Vazias(r.Vazias, dados.CustoMesCabeca, comDinheiro),
            partos.Count > 0 ? regra.Partos(partos, hoje) : [],
            cedo is null ? null : regra.Cedo(cedo, comDinheiro),
            [.. nascimentos.Select(n => Frases.Preencher(t.Nascimentos, ("especie", n.Especie.Grupo()), ("de", Formatos.Data(n.De, hoje)),
                ("ate", Formatos.Data(n.Ate, hoje))))],
            nascimentos.Count == 0 ? null : Frases.Preencher(t.NascimentosExplica,
                ("gestacoes", string.Join("; ", nascimentos.Select(n => $"{n.Especie.Grupo().ToLowerInvariant()}, {n.DiasDeGestacao} dias")))),
            comDinheiro,
            regra.ComoFuncionaCom(gestacao),
            hoje,
            contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe), t.Titulo);
    }
}

/// <summary>Marcar ou corrigir a estação de monta (porta do <c>OnGet</c> de <c>Gado/Estacao</c>).</summary>
public sealed class EstacaoQueryHandler(ContextoDaFazenda contexto, RepositorioReproducao repositorio, Relogio relogio)
    : IRequestHandler<EstacaoQuery, BaseResult<EstacaoDto>>
{
    public async Task<BaseResult<EstacaoDto>> Handle(EstacaoQuery request, CancellationToken cancelamento)
    {
        var estacoes = await repositorio.EstacoesAsync(contexto.Id, cancelamento);
        EstacaoMonta? corrigindo = null;
        if (request.Estacao is { } numero && (corrigindo = estacoes.FirstOrDefault(e => e.Id == numero)) is null)
            return BaseResult<EstacaoDto>.NaoEncontrado("Estação não encontrada.");
        return BaseResult<EstacaoDto>.CreateSuccess(new(corrigindo, estacoes, relogio.Hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe));
    }
}

/// <summary>Lançar o diagnóstico de prenhez (porta do <c>OnGet</c> de <c>Gado/Diagnostico</c>).</summary>
public sealed class DiagnosticoQueryHandler(ContextoDaFazenda contexto, RepositorioReproducao repositorio, Relogio relogio)
    : IRequestHandler<DiagnosticoQuery, BaseResult<DiagnosticoDto>>
{
    public async Task<BaseResult<DiagnosticoDto>> Handle(DiagnosticoQuery request, CancellationToken cancelamento)
    {
        var lotes = (await repositorio.LotesAsync(contexto.Id, cancelamento)).Where(l => l.Quantidade > 0).ToList();
        var escolhido = lotes.Count == 1 ? lotes[0].Id : request.Lote;
        var lote = lotes.FirstOrDefault(l => l.Id == escolhido);
        return BaseResult<DiagnosticoDto>.CreateSuccess(new(lotes, lote?.Id, lote is null ? null : Numeros.Inteiro(lote.Quantidade),
            await repositorio.EstacoesAsync(contexto.Id, cancelamento), relogio.Hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe));
    }
}
