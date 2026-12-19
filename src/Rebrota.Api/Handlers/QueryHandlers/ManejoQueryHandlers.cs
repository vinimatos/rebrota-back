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
/// Manejo e protocolos (porta de <c>Manejo/Index</c>): os protocolos de adaptação da fazenda, os modelos do catálogo para
/// usar com um toque, as orientações e o histórico das correções. O catálogo vem recortado pelo que o dono cria.
/// </summary>
public sealed class ProtocolosQueryHandler(ContextoDaFazenda contexto, RepositorioProtocolo protocolos, RepositorioModelosProtocolo catalogo,
    RepositorioUsuarios usuarios, RepositorioGado gado, RepositorioAlteracoes alteracoes, Relogio relogio) : IRequestHandler<ProtocolosQuery, BaseResult<ProtocolosDto>>
{
    public static IReadOnlyList<SemanaDoProtocoloDto> Semanas(IEnumerable<SemanaProtocolo> semanas) =>
        [.. semanas.Select(s => new SemanaDoProtocoloDto(s.Semana, s.PctMin, s.PctMax,
            ServicoProtocolo.Faixa(s.PctMin, s.PctMax, p => $"{p.ToString("0.0#", Numeros.PtBr)}%")))];

    /// <summary>O catálogo que serve a esta fazenda e o que o dono cria (sem resposta dele, o que o rebanho mostra).</summary>
    public static async Task<(CatalogoDaFazenda Catalogo, IReadOnlyList<Criacao> Cria, bool PeloRebanho)> CatalogoAsync(Fazenda fazenda,
        IEnumerable<string> nomes, RepositorioUsuarios usuarios, RepositorioGado gado, RepositorioModelosProtocolo catalogo, CancellationToken cancelamento)
    {
        var cria = (await usuarios.ObterAsync(fazenda.UsuarioId, cancelamento))?.Criacoes ?? [];
        var peloRebanho = false;
        if (cria.Count == 0)
        {
            cria = ServicoCatalogoProtocolos.CriaDoRebanho((await gado.ListarDaFazendaAsync(fazenda.Id, cancelamento)).Select(l => (l.Categoria, l.Finalidade)));
            peloRebanho = cria.Count > 0;
        }
        return (ServicoCatalogoProtocolos.ParaFazenda(await catalogo.ListarAsync(soPublicados: true, cancelamento), cria, nomes), cria, peloRebanho);
    }

    private static ModeloDoCatalogoDto Modelo(ModeloProtocolo m) => new(m.Id, m.Nome,
        string.Join(", ", m.Para.Select(c => c.Nome())) + (m.Fase == FaseProtocolo.Outra ? "" : $" · {m.Fase.Nome()}"), Semanas(m.Semanas), m.ComoDar,
        m.Cuidados, m.AvisoRegiao, m.Fonte, m.FonteLink, m.AValidar, m.Nota);

    public async Task<BaseResult<ProtocolosDto>> Handle(ProtocolosQuery request, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var lista = await protocolos.ListarAsync(id, cancelamento);
        var (lotesHoje, _) = await protocolos.UsoAsync(id, cancelamento);
        var (cat, cria, peloRebanho) = await CatalogoAsync(contexto.Fazenda, lista.Select(p => p.Nome), usuarios, gado, catalogo, cancelamento);
        var nomes = cria.Select(c => c.Nome().ToLowerInvariant()).ToList();
        var criaTexto = nomes.Count switch { 0 => null, 1 => nomes[0], _ => $"{string.Join(", ", nomes[..^1])} e {nomes[^1]}" };
        var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.Protocolo], limite: 30, cancelamento: cancelamento);
        return BaseResult<ProtocolosDto>.CreateSuccess(new(contexto.SoLeitura,
            [.. lista.Select(p => new ProtocoloNaListaDto(p.Id, p.Nome, p.Fase, p.Fase.Nome(), Semanas(p.Semanas), lotesHoje.GetValueOrDefault(p.Id) ?? [],
                $"/fazenda/{id}/protocolos/{p.Id}"))],
            [.. cat.Modelos.Select(Modelo)], [.. cat.Orientacoes.Select(Modelo)], criaTexto, peloRebanho,
            HistoricoDeAlteracoes.Montar(historico, true, relogio.Fuso, relogio.Hoje)));
    }
}

/// <summary>Um protocolo (porta do <c>OnGet</c> de <c>Manejo/Protocolo</c>): novo, ou aberto para corrigir ou excluir.</summary>
public sealed class ProtocoloQueryHandler(ContextoDaFazenda contexto, RepositorioProtocolo protocolos, RepositorioAlteracoes alteracoes, Frases frases,
    Relogio relogio) : IRequestHandler<ProtocoloQuery, BaseResult<ProtocoloFormDto>>
{
    public const int LinhasNoFormulario = 6;

    public async Task<BaseResult<ProtocoloFormDto>> Handle(ProtocoloQuery q, CancellationToken cancelamento)
    {
        var id = contexto.Id;
        var fases = Enum.GetValues<FaseProtocolo>().Select(f => new FaseDto(f, f.Nome())).ToList();
        var voltar = $"/fazenda/{id}/protocolos";
        var soLeitura = contexto.SoLeitura;
        if (q.Protocolo is not { } numero)
            return BaseResult<ProtocoloFormDto>.CreateSuccess(new(frases.Protocolo.Novo, null, null, FaseProtocolo.Recria, [], [], LinhasNoFormulario, null,
                null, [], false, soLeitura, [], fases, voltar, relogio.Hoje), frases.Protocolo.Novo);
        if (await protocolos.ObterAsync(id, numero, cancelamento) is not var (p, rastro))
            return BaseResult<ProtocoloFormDto>.NaoEncontrado("Protocolo não encontrado.");
        var (lotesHoje, usados) = await protocolos.UsoAsync(id, cancelamento);
        var historico = await alteracoes.ListarAsync(id, [RegistroAlterado.Protocolo], numero, cancelamento: cancelamento);
        static string Pct(decimal v) => v.ToString("0.0#", Numeros.PtBr);
        var titulo = soLeitura ? p.Nome : "Corrigir protocolo";
        return BaseResult<ProtocoloFormDto>.CreateSuccess(new(titulo, p.Id, p.Nome, p.Fase, [.. p.Semanas.Select(s => (string?)Pct(s.PctMin))],
            [.. p.Semanas.Select(s => s.PctMax == s.PctMin ? null : (string?)Pct(s.PctMax))],
            Math.Max(LinhasNoFormulario, Math.Min(ServicoProtocolo.MaximoDeSemanas, p.Semanas.Count + 1)), rastro.Versao, rastro,
            lotesHoje.GetValueOrDefault(numero) ?? [], usados.Contains(numero), soLeitura, HistoricoDeAlteracoes.Montar(historico, false, relogio.Fuso, relogio.Hoje),
            fases, voltar, relogio.Hoje), titulo);
    }
}
