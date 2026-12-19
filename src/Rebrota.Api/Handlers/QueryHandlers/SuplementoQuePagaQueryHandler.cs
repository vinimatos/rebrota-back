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
/// "O suplemento se paga?" (porta de <c>Gado/Suplemento</c>, com as frases que a view montava): o custo por dia e por mês
/// e o ganho a mais que paga esse custo pela arroba de hoje; a outra dose e, com os dois ganhos, se ele se paga. Aberta de
/// um lote, vem com o peso, o suplemento que ele come e o ganho das pesagens; senão, com o preço do estoque e o peso
/// médio do rebanho. Não grava nada. Tela de dinheiro.
/// </summary>
public sealed class SuplementoQuePagaQueryHandler(ContextoDaFazenda contexto, RepositorioGado gado, EstoqueDaFazenda estoque, PracasDaFazenda pracas,
    ServicoGanho ganho, ServicoSuplementoQuePaga regra, ServicoResultadoDoLote regraLote, Frases frases, Relogio relogio)
    : IRequestHandler<SuplementoQuePagaQuery, BaseResult<SuplementoQuePagaDto>>
{
    public async Task<BaseResult<SuplementoQuePagaDto>> Handle(SuplementoQuePagaQuery q, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var t = frases.SuplementoPaga;
        var fazenda = contexto.Fazenda;
        var doLote = q.Lote is { } loteId && await gado.ResumoAsync(loteId, cancelamento) is { } achado && achado.FazendaId == fazenda.Id ? achado : null;
        var cotacao = doLote is null ? CategoriaCotacao.BoiGordo : ServicoResultadoDoLote.CotacaoDaVenda(doLote.Categoria) ?? CategoriaCotacao.BoiGordo;
        var arrobaHoje = (await pracas.CarregarAsync(fazenda, cotacao, cancelamento))?.Sugerida;

        var (precoTexto, pesoTexto, pctTexto, comTexto) = (q.Preco, q.Peso, q.Pct, q.Com);
        var enviado = new[] { q.Preco, q.Peso, q.Pct }.Any(v => !string.IsNullOrWhiteSpace(v));
        string? origem = null;
        if (!enviado)
        {
            // A primeira vez: do lote, o peso, o suplemento que ele come e o ganho das pesagens; da fazenda, o estoque e o rebanho
            if (doLote is not null)
            {
                pesoTexto = doLote.PesoKg is { } pesoLote ? Texto(Math.Round(pesoLote)) : null;
                var suplementos = await gado.SuplementosAsync(doLote.Id, cancelamento);
                var escolhido = suplementos.FirstOrDefault(s => s is { EmUso: true, PrecoKg: > 0 } && s.Id == q.Item) ?? ServicoSuplementoQuePaga.Principal(suplementos);
                if (escolhido is not null)
                {
                    precoTexto = Reais(escolhido.PrecoKg!.Value);
                    if (doLote.PesoKg is > 0)
                        pctTexto = Texto(Math.Round(escolhido.KgDiaPorAnimal / doLote.PesoKg.Value * 100m, 2, MidpointRounding.AwayFromZero));
                    origem = Frases.Preencher(t.DoLote, ("lote", doLote.Nome), ("produto", escolhido.NomeNaTela),
                        ("kg", ServicoSuplementoQuePaga.Consumo(escolhido.KgDiaPorAnimal)));
                }
                if (ganho.GanhoParaProjetar(await gado.PesagensAsync(doLote.Id, cancelamento), hoje)?.GanhoPorDia is { } medido and > 0)
                    comTexto = Texto(Math.Round(medido, 2));
            }
            else
            {
                var doEstoque = (await estoque.SituacaoAsync(fazenda.Id, hoje, cancelamento))
                    .Where(s => s.PrecoKg is > 0 && ServicoSuplementoQuePaga.Tipos.Contains(s.Produto.Tipo))
                    .OrderBy(s => Array.IndexOf(ServicoSuplementoQuePaga.Tipos, s.Produto.Tipo)).FirstOrDefault();
                if (doEstoque is not null)
                {
                    precoTexto = Reais(doEstoque.PrecoKg!.Value);
                    origem = Frases.Preencher(t.DoEstoque, ("produto", doEstoque.Produto.NomeNaTela), ("valor", Numeros.Reais(doEstoque.PrecoKg.Value)));
                }
                var comPeso = (await gado.ListarDaFazendaAsync(fazenda.Id, cancelamento)).Where(l => l is { PesoKg: > 0, Quantidade: > 0 }).ToList();
                if (comPeso.Count > 0) pesoTexto = Texto(Math.Round(comPeso.Sum(l => l.PesoKg!.Value * l.Quantidade) / comPeso.Sum(l => l.Quantidade)));
            }
        }
        pctTexto ??= Texto(ServicoSuplementoQuePaga.PctPadrao);
        var outraTexto = q.Outra ?? Texto(Numeros.Ler(pctTexto) >= ServicoSuplementoQuePaga.OutraPctPadrao
            ? ServicoSuplementoQuePaga.PctPadrao : ServicoSuplementoQuePaga.OutraPctPadrao);
        var campos = new Dictionary<string, string?>
        {
            ["preco"] = precoTexto, ["peso"] = pesoTexto, ["pct"] = pctTexto, ["outra"] = outraTexto, ["arroba"] = q.Arroba, ["com"] = comTexto, ["sal"] = q.Sal,
        };
        var (preco, peso, pct, outra) = (Numeros.Ler(precoTexto), Numeros.Ler(pesoTexto), Numeros.Ler(pctTexto), Numeros.Ler(outraTexto));
        var (arroba, com, sal) = (Numeros.Ler(q.Arroba), Numeros.Ler(comTexto), Numeros.Ler(q.Sal));
        var ajudaConsumo = peso is >= 30 and <= 1_200 && pct is >= 0.05m and <= 3 ? regra.AjudaConsumo(pct.Value, peso.Value) : t.AjudaConsumoSemPeso;
        var ajudaArroba = arrobaHoje is { } h
            ? Frases.Preencher(frases.ResultadoLote.ArrobaDaPraca, ("valor", Numeros.Reais(h.Preco)), ("praca", h.Cotacao.Praca), ("data", Formatos.Data(h.Cotacao.Data, hoje)))
            : t.SemArroba;
        SuplementoQuePagaDto Resposta(IReadOnlyList<string> faltam, IReadOnlyDictionary<string, string> erros, RespostaDoSuplementoDto? resposta) =>
            new(doLote?.Id, doLote?.Nome, campos, origem, ajudaConsumo, ajudaArroba, arrobaHoje is { } ah ? Numeros.UmaCasa(ah.Preco) : null, enviado, faltam,
                faltam.Count == 0 ? null : Frases.Preencher(t.Falta, ("campos", string.Join(", ", faltam.Select(f => f.ToLowerInvariant())))), erros, resposta,
                hoje, contexto.Fazenda.Nome, contexto.SoLeitura, contexto.EmNomeDe);
        // Aberta sem nada preenchido: só o formulário, sem "falta"
        if (!enviado && (preco is null || peso is null))
            return BaseResult<SuplementoQuePagaDto>.CreateSuccess(Resposta([], new Dictionary<string, string>(), null), t.Titulo);

        IReadOnlyList<string> faltam = [.. new[] { (precoTexto, t.CampoPreco), (pesoTexto, t.CampoPeso), (pctTexto, t.CampoConsumo) }
            .Where(x => string.IsNullOrWhiteSpace(x.Item1)).Select(x => x.Item2)];
        var validacao = regra.Validar(preco, peso, pct, outra, arroba, com, sal);
        // Escrito e não lido (letra no lugar de número) também é erro
        foreach (var (campo, valor, mensagem) in new[] { ("Outra", outraTexto, t.ErroConsumo), ("Arroba", q.Arroba, t.ErroArroba), ("Com", comTexto, t.ErroGanho), ("Sal", q.Sal, t.ErroGanho) })
            if (!string.IsNullOrWhiteSpace(valor) && Numeros.Ler(valor) is null) validacao[campo] = mensagem;
        foreach (var (chave, campo) in new[] { ("OutraPct", "Outra"), ("GanhoCom", "Com"), ("GanhoSal", "Sal") })
            if (validacao.Remove(chave, out var m)) validacao[campo] = m;
        // O que está vazio só "falta" (sem vermelho); o vermelho é para o que foi escrito errado
        var erros = validacao.Select(e => (Campo: Application.Erros.Chave(e.Key), e.Value))
            .Where(e => !string.IsNullOrWhiteSpace(campos.GetValueOrDefault(e.Campo))).ToDictionary(e => e.Campo, e => e.Value);
        if (faltam.Count > 0 || erros.Count > 0) return BaseResult<SuplementoQuePagaDto>.CreateSuccess(Resposta(faltam, erros, null), t.Titulo);

        var (arrobaConta, deHoje) = arroba is { } digitada ? (digitada, false) : (arrobaHoje?.Preco, arrobaHoje is not null);
        var p = regra.Calcular(new EntradaSuplemento(peso!.Value, preco!.Value, pct!.Value, outra, arrobaConta, com, sal));
        var veredito = p.SePaga switch { true => t.SePaga, false => t.NaoSePaga, _ => null };
        var sePagaCom = regra.SePagaCom(p.Dose);
        var resposta = new RespostaDoSuplementoDto(
            regra.CustoDia(p.Dose),
            $"{regra.CustoMes(p.Dose)} · {ServicoSuplementoQuePaga.Consumo(p.Dose.KgDia)} por animal por dia",
            p.SePaga,
            veredito is null ? null : new SeloDto((p.SePaga == true ? Selo.Bom : Selo.Critico).Banco(), veredito),
            sePagaCom,
            sePagaCom is null ? null : Frases.Preencher(t.DoQueSoSal, ("arroba", regraLote.ComAArroba(p.Entrada.Arroba!.Value, deHoje))),
            sePagaCom is null ? t.SemArroba : null,
            regra.Veredito(p),
            regra.Comparacao(p),
            regra.CustoArroba(p),
            t.TabelaTitulo, t.TabelaGanho, ServicoSuplementoQuePaga.Pct(p.Dose.Pct), p.Outra is { } od ? ServicoSuplementoQuePaga.Pct(od.Pct) : null,
            [.. p.Tabela.Select(l => new LinhaDoCustoDaArrobaDto(ServicoSuplementoQuePaga.Consumo(l.GanhoDia), Numeros.ReaisRedondo(l.CustoArroba),
                l.CustoArrobaOutra is { } co ? Numeros.ReaisRedondo(co) : null, l.DoProdutor))],
            t.TabelaNota, t.PastoRapado, t.ComoSaber, regra.ComoFunciona);
        return BaseResult<SuplementoQuePagaDto>.CreateSuccess(Resposta([], erros, resposta), t.Titulo);
    }

    private static string Texto(decimal valor) => valor.ToString("0.##", Numeros.PtBr);

    /// <summary>Preço no jeito do campo, com os centavos ("2,80").</summary>
    private static string Reais(decimal valor) => valor.ToString("0.00", Numeros.PtBr);
}
