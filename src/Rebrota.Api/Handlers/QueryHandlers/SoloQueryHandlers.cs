using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Infrastructure;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>Monta o solo para a tela: as frases da regra e o endereço do laudo.</summary>
public static class SoloParaATela
{
    public const string TipoPdf = "application/pdf";

    public static SoloDoPastoDto DoPasto(ServicoSolo regra, FrasesSolo textos, SoloDoPasto? solo, IReadOnlyList<ExameSolo> exames, Guid fazendaId,
        DateOnly hoje, QueCapimDto? queCapim, ContaDaSementeDto? semente) =>
        new(solo is null ? textos.SemResposta : regra.Resumo(solo.Respostas), solo is null ? [] : regra.Detalhes(solo, hoje), Respostas(solo),
            [.. exames.Select(e => Exame(regra, textos, e, fazendaId, hoje))], queCapim, semente);

    public static ContaDaSementeDto Semente(ContaDaSemente conta) => new([.. conta.Capins.Select(c => new CapimParaSemearDto(c.Capim.Banco(), c.Nome,
        c.KgViavelPorHectare, c.Minimo is { } m ? new(m.AbaixoDoValorCultural, m.KgPorHectare) : null, c.NaTerra?.Como.Banco(), c.NaTerra?.Motivo))], conta.Avisos);

    public static QueCapimDto? QueCapim(ServicoCapimPorTerra regra, CapinsDaTerra? capins) => capins is null ? null
        : new(capins.Resumo, [.. capins.Capins.GroupBy(c => c.Como).Select(g => new GrupoDeCapimDto(g.Key.Banco(), regra.Titulo(g.Key),
            [.. g.Select(c => new CapimComMotivoDto(c.Nome, c.Motivo))]))], capins.Avisos);

    public static ExameDeSoloDto Exame(ServicoSolo regra, FrasesSolo textos, ExameSolo e, Guid fazendaId, DateOnly hoje) =>
        new(e.Id, e.Data, Frases.Preencher(textos.ExameDe, ("data", Datas.PorExtenso(e.Data, hoje))), e.Laboratorio,
            Frases.Preencher(textos.ExameValePara, ("pastos", string.Join(", ", e.Pastos.Select(p => p.Nome)))),
            [.. regra.Linhas(e.Numeros).Select(l => new NumeroDoExameDto(l.Nome, l.Valor))], e.Observacao,
            e.ArquivoTipo is null ? null : $"/api/v1/fazendas/{fazendaId}/solo/exames/{e.Id}/arquivo", e.ArquivoTipo == TipoPdf);

    private static RespostasDoSoloDto? Respostas(SoloDoPasto? solo)
    {
        if (solo is null) return null;
        var d = ServicoSolo.ParaOFormulario(solo.Respostas);
        return new(d.Terra, d.Pedra, d.Rasa, d.Empoca, d.PartesDiferentes, d.Capim, d.CapimOutro);
    }
}

/// <summary>"A terra dos pastos": cada pasto (a represa não entra) com o resumo, e os exames de solo guardados.</summary>
public sealed class SoloDaFazendaQueryHandler(ContextoDaFazenda contexto, RepositorioAreas areas, RepositorioSolo solo, ServicoSolo regra, Frases frases,
    Relogio relogio) :
    IRequestHandler<SoloDaFazendaQuery, BaseResult<SoloDaFazendaDto>>,
    IRequestHandler<LaudoDoSoloQuery, BaseResult<ArquivoDto>>
{
    public async Task<BaseResult<SoloDaFazendaDto>> Handle(SoloDaFazendaQuery request, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var pastos = (await areas.ListarDoProdutorAsync(contexto.Id, cancelamento)).Where(a => a.Tipo != TipoArea.Represa).ToList();
        var respostas = await solo.DasAreasAsync([.. pastos.Select(p => p.Id)], cancelamento);
        var linhas = pastos.Select(p => respostas.TryGetValue(p.Id, out var r)
            ? new PastoNoSoloDto(p.Id, p.Nome, true, regra.Resumo(r.Respostas))
            : new PastoNoSoloDto(p.Id, p.Nome, false, frases.Solo.SemResposta)).ToList();
        var exames = await solo.ExamesAsync(contexto.Id, null, cancelamento);
        return BaseResult<SoloDaFazendaDto>.CreateSuccess(new(hoje, regra.Andamento(respostas.Count, linhas.Count), linhas,
            [.. exames.Select(e => SoloParaATela.Exame(regra, frases.Solo, e, contexto.Id, hoje))], contexto.SoLeitura, contexto.EmNomeDe));
    }

    public async Task<BaseResult<ArquivoDto>> Handle(LaudoDoSoloQuery request, CancellationToken cancelamento) =>
        await solo.ArquivoAsync(contexto.Id, request.LaudoId, cancelamento) is { } arquivo
            ? BaseResult<ArquivoDto>.CreateSuccess(new(arquivo.Conteudo, arquivo.Tipo))
            : BaseResult<ArquivoDto>.NaoEncontrado("Exame não encontrado.");
}
