using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>A fazenda como aparece no alto do retrato.</summary>
public sealed record FazendaDoRetrato(string Nome, string Municipio, string Uf, decimal? Tarefas, decimal? Hectares, string? DonoNome);

/// <summary>
/// Um relatório do CAR aceito na fazenda, resumido para o agente: o código, quando e quem consultou, a mata tirada
/// depois do marco (nula quando o PRODES não respondeu) e os embargos dentro do imóvel.
/// </summary>
public sealed record CarDoRetrato(string Codigo, DateOnly ConsultadoEm, string ConsultadoPor, decimal? MataDepoisHa, int Embargos);

/// <summary>
/// O que o retrato recebe: a fazenda, as partes autorizadas e os dados de cada uma. A tela só carrega o que foi
/// autorizado; o serviço ainda ignora o que vier de uma parte que não foi.
/// </summary>
public sealed record DadosDoRetrato(FazendaDoRetrato Fazenda, IReadOnlyList<ParteRetrato> Partes)
{
    public IReadOnlyList<CarDoRetrato> Car { get; init; } = [];
    public IReadOnlyList<ChuvaDia> Chuva { get; init; } = [];
    public IReadOnlyList<AreaDoRelatorio> AreasDaSeca { get; init; } = [];
    public IReadOnlyList<LoteResumo> Lotes { get; init; } = [];
    public IReadOnlyDictionary<Guid, IReadOnlyList<Pesagem>> Pesagens { get; init; } = new Dictionary<Guid, IReadOnlyList<Pesagem>>();
    public IReadOnlyList<Venda> Vendas { get; init; } = [];
    /// <summary>A situação de cada área (como no painel do produtor, <see cref="LeituraDoPastoService"/>).</summary>
    public IReadOnlyList<SituacaoArea> Pastos { get; init; } = [];
    public IReadOnlyList<CustoFixo> Fixos { get; init; } = [];
    /// <summary>Despesas lançadas, com a saúde do rebanho e a manutenção como despesas (como no relatório financeiro).</summary>
    public IReadOnlyList<Despesa> Gastos { get; init; } = [];
    public IReadOnlyList<CompraRacao> Compras { get; init; } = [];
}

/// <summary>A identificação: a área desenhada e os relatórios do CAR (cada um em linhas curtas).</summary>
public sealed record IdentificacaoNoRetrato(string Area, IReadOnlyList<CarNoRetrato> Car);

public sealed record CarNoRetrato(string Titulo, IReadOnlyList<string> Linhas, bool Alerta);

/// <summary>Uma linha de pesagem ou de venda: o dia e o texto.</summary>
public sealed record LinhaDoRetrato(DateOnly Data, string Texto);

public sealed record RebanhoNoRetrato(int Cabecas, int Corte, int Leite, IReadOnlyList<(string Tipo, int Cabecas)> PorTipo,
    IReadOnlyList<LinhaDoRetrato> Pesagens, IReadOnlyList<LinhaDoRetrato> Vendas, string? TotalVendas);

/// <summary>Um pasto: nome, tamanho, o selo e a frase principal, como no painel do produtor (sem número do satélite).</summary>
public sealed record PastoNoRetrato(string Nome, string Tamanho, Selo Selo, string Frase);

/// <summary>Os gastos deste ano (até hoje) e do ano passado, como no relatório financeiro.</summary>
public sealed record DinheiroNoRetrato(RelatorioAnual Ano, RelatorioAnual AnoPassado);

/// <summary>O retrato da fazenda para o agente de crédito: cada parte é nula quando não foi autorizada.</summary>
public sealed record RetratoCredito(
    FazendaDoRetrato Fazenda,
    IReadOnlyList<ParteRetrato> Partes,
    IdentificacaoNoRetrato? Identificacao,
    RelatorioSeca? Chuva,
    RebanhoNoRetrato? Rebanho,
    IReadOnlyList<PastoNoRetrato>? Pasto,
    DinheiroNoRetrato? Dinheiro);

/// <summary>
/// Retrato da fazenda para o agente de crédito (fase 3 da consulta por CAR), sem banco e sem tela. Só as partes
/// autorizadas pelo produtor, montadas com as regras que já existem, sem repetir conta: a chuva e o pasto mês a mês pelo
/// <see cref="ServicoRelatorioSeca"/>, o pasto de hoje pela <see cref="SituacaoArea"/> do painel e os gastos pelo
/// <see cref="RelatorioFinanceiro"/>. O texto é para quem está de fora: sem número do satélite.
/// </summary>
public sealed class ServicoRetratoCredito(ServicoRelatorioSeca seca, Frases frases)
{
    /// <summary>As pesagens "recentes": dos últimos 6 meses.</summary>
    public const int MesesDePesagem = 6;
    public const int MaximoDePesagens = 12;
    /// <summary>As vendas dos últimos 12 meses.</summary>
    public const int MesesDeVenda = 12;

    public FrasesDadosDaFazenda Textos => frases.ConsultaCar.Dados;

    public RetratoCredito Montar(DadosDoRetrato dados, DateOnly hoje)
    {
        bool Tem(ParteRetrato p) => dados.Partes.Contains(p);
        return new(dados.Fazenda, [.. dados.Partes.Distinct().Order()],
            Tem(ParteRetrato.Identificacao) ? Identificacao(dados, hoje) : null,
            Tem(ParteRetrato.Chuva) ? seca.Montar(dados.Chuva, dados.AreasDaSeca, hoje) : null,
            Tem(ParteRetrato.Rebanho) ? Rebanho(dados, hoje) : null,
            Tem(ParteRetrato.Pasto) ? Pasto(dados.Pastos) : null,
            Tem(ParteRetrato.Dinheiro) ? Dinheiro(dados, hoje) : null);
    }

    private IdentificacaoNoRetrato Identificacao(DadosDoRetrato dados, DateOnly hoje)
    {
        var t = Textos;
        var f = dados.Fazenda;
        var area = f.Tarefas is null && f.Hectares is null ? t.FazendaSemDesenho
            : f.Hectares is { } ha ? $"{Tarefas.Formatar(f.Tarefas)} ({ha.ToString("#,##0.00", Numeros.PtBr)} ha)"
            : Tarefas.Formatar(f.Tarefas);
        var car = dados.Car.Select(c =>
        {
            var linhas = new List<string>
            {
                c.MataDepoisHa switch
                {
                    null => t.CarFaltou,
                    0 => t.CarSemMataDepois,
                    var depois => Frases.Preencher(t.CarMataDepois, ("area", ServicoConsultaCar.Hectares(depois.Value))),
                },
                c.Embargos == 0 ? t.CarSemEmbargo : Frases.Preencher(t.CarEmbargos, ("quantos", c.Embargos)),
            };
            return new CarNoRetrato(Frases.Preencher(t.CarLinha, ("codigo", c.Codigo), ("data", Datas.PorExtenso(c.ConsultadoEm, hoje)),
                ("nome", c.ConsultadoPor)), linhas, c.MataDepoisHa > 0 || c.Embargos > 0);
        }).ToList();
        return new(area, car);
    }

    private RebanhoNoRetrato Rebanho(DadosDoRetrato dados, DateOnly hoje)
    {
        var t = Textos;
        var lotes = dados.Lotes;
        var porTipo = lotes.GroupBy(l => l.Categoria).OrderBy(g => g.Key)
            .Select(g => (g.Key.Nome(), g.Sum(l => l.Quantidade))).ToList();

        var desdePesagem = hoje.AddMonths(-MesesDePesagem);
        var nomes = lotes.ToDictionary(l => l.Id, l => l.Nome);
        var pesagens = dados.Pesagens.Where(p => nomes.ContainsKey(p.Key))
            .SelectMany(p => p.Value.Where(x => x.Data > desdePesagem && x.Data <= hoje).Select(x => (Lote: nomes[p.Key], Pesagem: x)))
            .OrderByDescending(x => x.Pesagem.Data).ThenBy(x => x.Lote, StringComparer.CurrentCultureIgnoreCase).Take(MaximoDePesagens)
            .Select(x => new LinhaDoRetrato(x.Pesagem.Data, Frases.Preencher(t.PesagemLinha, ("lote", x.Lote),
                ("peso", x.Pesagem.PesoMedioKg.ToString("#,##0.#", Numeros.PtBr)), ("animais", x.Pesagem.QtdAnimais))))
            .ToList();

        var desdeVenda = hoje.AddMonths(-MesesDeVenda);
        var vendas = dados.Vendas.Where(v => v.Data > desdeVenda && v.Data <= hoje).OrderByDescending(v => v.Data).ToList();
        var linhasVenda = vendas.Select(v => new LinhaDoRetrato(v.Data, Frases.Preencher(t.VendaLinha, ("lote", v.LoteNome),
            ("animais", v.Animais), ("valor", Numeros.Reais(v.Valor))))).ToList();
        var total = vendas.Count == 0 ? null
            : Frases.Preencher(t.VendasTotal, ("cabecas", Numeros.Inteiro(vendas.Sum(v => v.Animais))), ("valor", Numeros.Reais(vendas.Sum(v => v.Valor))));

        return new(lotes.Sum(l => l.Quantidade), lotes.Where(l => l.Finalidade == FinalidadeLote.Corte).Sum(l => l.Quantidade),
            lotes.Where(l => l.Finalidade == FinalidadeLote.Leite).Sum(l => l.Quantidade), porTipo, pesagens, linhasVenda, total);
    }

    private static IReadOnlyList<PastoNoRetrato> Pasto(IReadOnlyList<SituacaoArea> areas) =>
        [.. areas.Where(a => a.Tipo != TipoArea.Represa).OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new PastoNoRetrato(a.Nome, Tarefas.Formatar(a.Tarefas), a.Selo, a.FrasePrincipal))];

    private static DinheiroNoRetrato Dinheiro(DadosDoRetrato d, DateOnly hoje) =>
        new(RelatorioFinanceiro.Montar(hoje.Year, d.Fixos, d.Gastos, d.Compras, hoje),
            RelatorioFinanceiro.Montar(hoje.Year - 1, d.Fixos, d.Gastos, d.Compras, hoje));
}
