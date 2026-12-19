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

/// <summary>
/// Saúde do rebanho (porta do <c>OnGet</c> de <c>Saude/Index</c>): o calendário sanitário, os remédios com a validade e
/// os últimos registros. O app registra e lembra; não diagnostica nem indica remédio.
/// </summary>
public sealed class SaudeQueryHandler(ContextoDaFazenda contexto, RepositorioSaude saude, Frases frases, Relogio relogio)
    : IRequestHandler<SaudeQuery, BaseResult<SaudeDto>>
{
    public const int UltimosRegistros = 40;

    public static SeloDto SeloDaDose(SituacaoDose situacao) => situacao switch
    {
        SituacaoDose.Atrasada => new("atrasada", "Atrasada"),
        SituacaoDose.EstaSemana => new("esta_semana", "Nesta semana"),
        _ => new("agendada", "Marcada"),
    };

    public static SeloDto? SeloDaValidade(SituacaoValidade situacao) => situacao switch
    {
        SituacaoValidade.Vencido => new("vencido", "Vencido"),
        SituacaoValidade.Vencendo => new("vencendo", "Vence em breve"),
        _ => null,
    };

    public async Task<BaseResult<SaudeDto>> Handle(SaudeQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var hoje = relogio.Hoje;
        var eventos = await saude.EventosAsync(id, cancelamento);
        var remedios = await saude.RemediosAsync(id, cancelamento);
        var soLeitura = contexto.SoLeitura;
        return BaseResult<SaudeDto>.CreateSuccess(new(hoje, soLeitura,
            [.. ServicoSaude.Doses(eventos, hoje).Select(d => new DoseDto(d.Evento.Id, d.Evento.NaTela(), d.Evento.LoteId, d.Evento.LoteNome,
                $"/lote/{d.Evento.LoteId}", d.Quando, SeloDaDose(d.Situacao), d.Evento.Tipo, d.Evento.Produto))],
            [.. remedios.OrderBy(r => ServicoSaude.Validade(r, hoje) switch { SituacaoValidade.Vencido => 0, SituacaoValidade.Vencendo => 1, _ => 2 })
                .Select(r => new RemedioDto(r.Id, r.Nome, r.Quantidade, r.Validade, SeloDaValidade(ServicoSaude.Validade(r, hoje))))],
            [.. eventos.Take(UltimosRegistros).Select(e => new RegistroDeSaudeDto(e.Id, e.NaTela(), e.Tipo, e.LoteId, e.LoteNome, $"/lote/{e.LoteId}", e.Data,
                e.Animais, e.Dose, contexto.SemDinheiro ? null : e.Custo,
                e.LiberaEm is { } libera && libera > hoje
                    ? Frases.Preencher(frases.Saude.CarenciaAte, ("data", Application.Servicos.Formatos.Data(libera.AddDays(-1), hoje))) : null,
                e.Observacao, !soLeitura && e.Tipo != TipoSaude.Morte))],
            frases.Saude.Privacidade));
    }
}

/// <summary>Lançar na saúde (porta do <c>OnGet</c> de <c>Saude/Evento</c>): o lote de onde veio, ou o único, vem escolhido.</summary>
public sealed class RegistroSaudeQueryHandler(ContextoDaFazenda contexto, RepositorioGado gado, Frases frases, Relogio relogio)
    : IRequestHandler<RegistroSaudeQuery, BaseResult<RegistroSaudeDto>>
{
    public async Task<BaseResult<RegistroSaudeDto>> Handle(RegistroSaudeQuery request, CancellationToken cancelamento)
    {
        var lotes = await gado.ListarDaFazendaAsync(contexto.Id, cancelamento);
        var doLote = lotes.FirstOrDefault(l => l.Id == request.Lote);
        var escolhido = doLote ?? (lotes.Count == 1 ? lotes[0] : null);
        var s = frases.SemSinal;
        return BaseResult<RegistroSaudeDto>.CreateSuccess(new(relogio.Hoje, [.. lotes.Select(l => new LoteDaSaudeDto(l.Id, l.Nome, l.Quantidade))],
            [.. Enum.GetValues<TipoSaude>().Select(t => new TipoSaudeDto(t, t.Nome(), t.RotuloProduto()))], escolhido?.Id, request.Tipo,
            string.IsNullOrWhiteSpace(request.Produto) ? null : request.Produto,
            doLote is not null ? $"/lote/{doLote.Id}#saude" : $"/fazenda/{contexto.Id}/saude",
            escolhido is not null ? Frases.Preencher(s.DescricaoSaudeLote, ("lote", escolhido.Nome)) : s.DescricaoSaude));
    }
}

/// <summary>Guardar um remédio (porta do <c>OnGet</c> de <c>Saude/Remedio</c>).</summary>
public sealed class RemedioQueryHandler(ContextoDaFazenda contexto, Frases frases, Relogio relogio) : IRequestHandler<RemedioQuery, BaseResult<RemedioFormDto>>
{
    public Task<BaseResult<RemedioFormDto>> Handle(RemedioQuery request, CancellationToken cancelamento) =>
        Task.FromResult(BaseResult<RemedioFormDto>.CreateSuccess(new(relogio.Hoje, $"/fazenda/{contexto.Id}/saude#remedios", frases.SemSinal.DescricaoRemedio)));
}
