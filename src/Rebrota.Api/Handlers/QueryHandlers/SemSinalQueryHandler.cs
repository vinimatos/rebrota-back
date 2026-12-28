using MediatR;
using Rebrota.Api.Application.Authorization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Shared;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Handlers.QueryHandlers;

/// <summary>
/// As telas da fazenda que o celular guarda de antemão, para abrirem na roça sem sinal mesmo que a pessoa nunca as tenha
/// aberto (o <c>TelasSemSinal</c> do protótipo, com a mesma lista): as telas principais e, para quem vê o gado, as de
/// lançamento (estoque, custos, despesas, manejo, saúde, manutenção), as de cada lote e de cada pasto e o trato do dia de
/// cada engorda no curral. Diferença: aqui as telas de dinheiro só entram para quem vê dinheiro (o vaqueiro receberia
/// 403 nelas), as de cada pasto só para quem é da fazenda (o suporte e o administrador recebem 404 nelas), e as que não
/// têm rota própria na API (o menu, a vedação, a medida do capim e a terra, que vêm na tela do pasto) ficam de fora.
/// </summary>
public sealed class SemSinalQueryHandler(ContextoDaFazenda contexto, RepositorioAreas areas, RepositorioGado gado,
    RepositorioManutencao manutencao, RepositorioCiclos ciclos) : IRequestHandler<SemSinalQuery, BaseResult<SemSinalDto>>
{
    public async Task<BaseResult<SemSinalDto>> Handle(SemSinalQuery request, CancellationToken cancellationToken)
    {
        var id = contexto.Id;
        var comGado = contexto.VeGado;
        // As telas do pasto só abrem para quem é da fazenda (o dono e a equipe): o suporte e o administrador não as guardam
        IEnumerable<Area> ativas = contexto.Acesso.DaFazenda ? await areas.ListarDoProdutorAsync(id, cancellationToken) : [];
        var lotes = comGado ? (await gado.ListarDaFazendaAsync(id, cancellationToken)).Select(l => l.Id) : [];
        var estruturas = comGado ? (await manutencao.EstruturasAsync(id, cancellationToken)).Select(e => e.Id) : [];
        var engordas = comGado
            ? (await ciclos.ListarAsync(id, cancellationToken)).Where(c => c.Status == StatusCiclo.Andamento).Select(c => c.Id)
            : [];
        return BaseResult<SemSinalDto>.CreateSuccess(new SemSinalDto(Telas(id, comGado, contexto.VeDinheiro, ativas, lotes, estruturas, engordas)));
    }

    public static IReadOnlyList<TelaSemSinalDto> Telas(Guid fazendaId, bool comGado, bool comDinheiro, IEnumerable<Area> areas,
        IEnumerable<Guid> lotes, IEnumerable<long> estruturas, IEnumerable<Guid> engordas)
    {
        var f = $"/fazenda/{fazendaId}";
        var a = $"/api/v1/fazendas/{fazendaId}";
        var lista = new List<TelaSemSinalDto>();
        void Por(string tela, string api) => lista.Add(new(tela, api));

        // O menu da fazenda: o grupo principal para todos; gestão e acompanhamento para quem vê o gado
        Por(f, $"{a}/inicio");
        Por($"{f}/pastos", $"{a}/pastos");
        Por($"{f}/agua", $"{a}/agua");
        if (comGado)
        {
            Por($"{f}/gado", $"{a}/gado");
            Por($"{f}/estoque", $"{a}/estoque");
            Por($"{f}/autonomia", $"{a}/autonomia");
            Por($"{f}/confinamento", $"{a}/confinamento");
            if (comDinheiro) Por($"{f}/custos", $"{a}/custos");
            Por($"{f}/manutencao", $"{a}/manutencao");
            Por($"{f}/melhorias", $"{a}/melhorias");
            if (comDinheiro)
            {
                Por($"{f}/credito", $"{a}/credito");
                Por($"{f}/mercado", $"{a}/mercado");
            }
            Por($"{f}/protocolos", $"{a}/protocolos");
            Por($"{f}/saude", $"{a}/saude");
            if (comDinheiro) Por($"{f}/primeiros-passos", $"{a}/primeiros-passos");
            Por($"{f}/chuva", $"{a}/chuva");
            Por($"{f}/calendario", $"{a}/calendario");
            Por($"{f}/historico", $"{a}/historico");
        }
        Por($"{f}/agua/nova-represa", $"{a}/agua/represas/nova");
        if (comGado)
        {
            // Os lançamentos do dia a dia (a fila do celular manda depois, com o envio)
            Por($"{f}/estoque/compra", $"{a}/estoque/movimentos/compra");
            Por($"{f}/estoque/contagem", $"{a}/estoque/movimentos/contagem");
            Por($"{f}/estoque/saida", $"{a}/estoque/movimentos/saida");
            if (comDinheiro)
            {
                Por($"{f}/custos/novo", $"{a}/custos/fixos/novo");
                Por($"{f}/custos/despesas", $"{a}/custos/despesas");
                Por($"{f}/custos/despesas/nova", $"{a}/custos/despesas/nova");
                Por($"{f}/custos/deslocamento/nova", $"{a}/custos/deslocamento/nova");
            }
            Por($"{f}/protocolos/novo", $"{a}/protocolos/novo");
            Por($"{f}/saude/novo", $"{a}/saude/registro");
            Por($"{f}/saude/remedio", $"{a}/saude/remedio");
            Por($"{f}/manutencao/nova", $"{a}/manutencao/nova");
            Por($"{f}/estoque/campo", $"{a}/estoque/campo");
            Por($"{f}/agua/qualidade", $"{a}/agua/qualidade");
            if (comDinheiro) Por($"{f}/vendas", $"{a}/gado/vendas");
            foreach (var e in estruturas) Por($"{f}/manutencao/{e}", $"{a}/manutencao/{e}");
            // O trato do dia de cada engorda no curral (a leitura do cocho é feita no curral, muitas vezes sem sinal)
            foreach (var c in engordas) Por($"{f}/confinamento/hoje/{c}", $"{a}/confinamento/engordas/{c}/hoje");
            foreach (var l in lotes)
            {
                Por($"/lote/{l}", $"{a}/lotes/{l}");
                Por($"/lote/{l}/animais", $"{a}/lotes/{l}/animais");
                Por($"/lote/{l}/pesagem", $"{a}/lotes/{l}/pesagem");
                Por($"/lote/{l}/escore", $"{a}/lotes/{l}/escore");
                Por($"/lote/{l}/mudar", $"{a}/lotes/{l}/mudar");
                Por($"/lote/{l}/racao", $"{a}/lotes/{l}/racao");
                Por($"{f}/saude/novo?lote={l}", $"{a}/saude/registro?lote={l}");
                if (comDinheiro) Por($"/lote/{l}/venda", $"{a}/lotes/{l}/venda");
            }
        }
        var pastos = areas.Where(x => x.Tipo != TipoArea.Represa).ToList();
        if (comGado && pastos.Count > 0)
        {
            Por($"{f}/solo", $"{a}/solo");
            Por($"{f}/solo/exame", $"{a}/solo");
        }
        foreach (var area in pastos)
        {
            Por($"/area/{area.Id}", $"{a}/areas/{area.Id}");
            // A saída do gado só existe em pasto e piquete (a caatinga responde 404)
            if (comGado && area.Tipo is TipoArea.Pasto or TipoArea.Piquete) Por($"/area/{area.Id}/saidas", $"{a}/areas/{area.Id}/saidas");
        }
        return [.. lista.DistinctBy(t => t.Tela)];
    }
}
