using System.Globalization;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Application.Queries;
using Rebrota.Api.Infrastructure;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Servicos;

/// <summary>
/// Um cenário do simulador já lido e calculado: as premissas valendo (o horizonte conferido, o preço da praça nos campos
/// vazios), as mudanças que a conta aceitou, o resultado, a <see cref="Consulta"/> (as premissas como endereço) e o
/// <see cref="Resumo"/> que vai junto quando o cenário é guardado.
/// </summary>
public sealed record SimulacaoMontada(DateOnly Hoje, int Horizonte, DateOnly? ChuvaValida, PremissasDoSimulador Premissas, EntradasAutonomia Entradas,
    VendaSimulada? Venda, CompraSimulada? Compra, TratoSimulado? Trato, SegurarSimulado? Segurar, CarroPipaSimulado? CarroPipa,
    PrecosNasPracas? Pracas, string? SugeridoVenda, string? SugeridoSegurar, IReadOnlyList<ItemDoTratoDto> ItensDoTrato, ResultadoCenario Resultado,
    string Consulta, string Resumo, string NomeDaSeca)
{
    public bool TemMudanca => Venda is not null || Compra is not null || Trato is not null || Segurar is not null || CarroPipa is not null;

    public string NomeDoLote(Guid? lote) => Entradas.Lotes.FirstOrDefault(l => l.Lote.Id == lote)?.Lote.Nome ?? "lote";

    /// <summary>Cisternas e caixas d'água que o carro-pipa pode encher.</summary>
    public IReadOnlyList<Estrutura> Tanques => [.. Entradas.Estruturas.Where(s => s.Tipo.TemNivel())];
}

/// <summary>
/// O simulador "E se..." (porta do <c>CarregarAsync</c> de <c>Simulador/Index</c>): lê as entradas da autonomia, confere as
/// premissas (sem escolha, 90 dias; a chuva voltando em até dois anos), põe o preço da praça mais perto nos campos de arroba
/// vazios e refaz a conta com as mudanças. Simular não grava nada.
/// </summary>
public sealed class SimuladorDaFazenda(AutonomiaDaFazendaWeb autonomia, ServicoSimulador simulador, ServicoAutonomia regraAutonomia,
    RepositorioCustos custos, ServicoSecaLonga secaLonga, PracasDaFazenda pracas, Frases frases, Relogio relogio)
{
    /// <summary>Sem escolha, uma estiagem comum no sertão: 3 meses.</summary>
    public const int HorizontePadrao = 90;

    /// <summary>A chuva voltando em até dois anos: até onde vai a conta da comida e da água.</summary>
    public const int DiasMaximosChuva = ServicoRepresa.DiasMaximos;

    public string Faixa(FonteDaFazenda? f, DateOnly hoje) => f is null ? "sem conta" : regraAutonomia.Faixa(f, hoje);

    public static string Reais(Faixa f) => f.De == f.Ate ? Numeros.Reais(f.De) : $"de {Numeros.Reais(f.De)} a {Numeros.Reais(f.Ate)}";

    public static string Kg(Faixa f) => f.De == f.Ate ? Numeros.Kg(f.De) : $"de {Numeros.Kg(f.De)} a {Numeros.Kg(f.Ate)}";

    public async Task<SimulacaoMontada> MontarAsync(Fazenda fazenda, PremissasDoSimulador p, CancellationToken cancelamento)
    {
        var hoje = relogio.Hoje;
        var id = fazenda.Id;
        var entradas = await autonomia.EntradasAsync(id, hoje, cancelamento);
        var horizonte = p.H is { } h && ServicoSimulador.Horizontes.Contains(h) ? h : HorizontePadrao;
        DateOnly? chuvaValida = null;
        if (p.Chuva is { } volta && volta > hoje && volta.DayNumber - hoje.DayNumber <= DiasMaximosChuva)
            (chuvaValida, horizonte) = (volta, volta.DayNumber - hoje.DayNumber);
        p = p with { H = horizonte };
        var lotes = entradas.Lotes.Select(l => l.Lote).ToList();
        string NomeDoLote(Guid? lote) => lotes.FirstOrDefault(l => l.Id == lote)?.Nome ?? "lote";
        IReadOnlyList<ItemDoTratoDto> itens = [.. entradas.Consumos.Where(c => c.Ate is null && c.LoteId is not null && lotes.Any(l => l.Id == c.LoteId))
            .Select(c => new ItemDoTratoDto($"{c.LoteId}|{c.Produto.Tipo}|{c.Produto.Nome}",
                $"{NomeDoLote(c.LoteId)}: {c.Produto.NomeNaTela} ({Numeros.Kg(c.KgDiaPorAnimal)} por animal)", c.KgDiaPorAnimal))];

        // Preço da arroba vazio: vem o da praça mais perto (se ainda vale), e a pessoa troca para simular outro
        var precos = await pracas.CarregarAsync(fazenda, CategoriaCotacao.BoiGordo, cancelamento);
        string? sugeridoVenda = null, sugeridoSegurar = null;
        if (precos?.Sugerida is { } sugerida)
        {
            var preco = sugerida.Preco.ToString("0.##", Numeros.PtBr);
            var texto = Frases.Preencher(frases.Pracas.SugeridaSimulador, ("praca", sugerida.Cotacao.Praca), ("data", Formatos.Data(sugerida.Cotacao.Data, hoje)));
            if (string.IsNullOrWhiteSpace(p.VArroba) && string.IsNullOrWhiteSpace(p.VCabeca)) (p, sugeridoVenda) = (p with { VArroba = preco }, texto);
            if (string.IsNullOrWhiteSpace(p.SArroba)) (p, sugeridoSegurar) = (p with { SArroba = preco }, texto);
        }

        VendaSimulada? venda = null;
        CompraSimulada? compra = null;
        TratoSimulado? trato = null;
        SegurarSimulado? segurar = null;
        CarroPipaSimulado? carroPipa = null;
        if (lotes.FirstOrDefault(l => l.Id == p.VLote) is { } loteVenda && Numeros.Ler(p.VAnimais) is { } animais and >= 1)
            venda = new(loteVenda.Id, (int)Math.Min(animais, loteVenda.Quantidade), Numeros.Ler(p.VArroba), Numeros.Ler(p.VCabeca));
        if (p.CTipo is { } tipo && Numeros.Ler(p.CKg) is { } kg and > 0)
            compra = new(new ProdutoRacao(tipo, string.IsNullOrWhiteSpace(p.CNome) ? null : p.CNome.Trim()), kg, Numeros.Ler(p.CPreco));
        if (p.TItem?.Split('|') is [var loteTexto, var tipoTexto, var nome] && Guid.TryParse(loteTexto, out var loteTrato)
            && Enum.TryParse<TipoSuplemento>(tipoTexto, out var tipoTrato) && Numeros.Ler(p.TKg) is { } novoKg and >= 0)
            trato = new(loteTrato, new ProdutoRacao(tipoTrato, string.IsNullOrEmpty(nome) ? null : nome), novoKg);
        if (lotes.Any(l => l.Id == p.SLote) && p.SDias is 30 or 60 && Numeros.Ler(p.SArroba) is { } arroba and > 0)
            segurar = new(p.SLote!.Value, p.SDias.Value, arroba);
        if (entradas.Estruturas.Any(t => t.Tipo.TemNivel() && t.Id == p.PFonte) && Numeros.Ler(p.PLitros) is { } litros and >= 100 and <= 100_000
            && p.PViagens is >= 1 and <= 50)
            carroPipa = new(p.PFonte!.Value, (int)litros, p.PViagens.Value, Numeros.Ler(p.PPreco) is { } precoPipa and >= 0 ? precoPipa : null);

        var mes = new DateOnly(hoje.Year, hoje.Month, 1);
        var fixos = (await custos.ListarAsync(id, cancelamento)).Where(c => c.ValeNo(mes)).Sum(c => c.Valor);
        var resultado = simulador.Simular(entradas, new Cenario(horizonte, venda, compra, trato, segurar, carroPipa), fixos);
        var nomeDaSeca = chuvaValida is { } v ? $"até {Formatos.Data(v, hoje)}" : $"de {secaLonga.Duracao(horizonte).Rotulo}";

        var partes = new List<string> { chuvaValida is { } c ? $"Se a chuva voltar em {Formatos.Data(c, hoje)}" : $"Seca de {secaLonga.Duracao(horizonte).Rotulo}" };
        if (venda is { } vs) partes.Add($"vender {vs.Animais} de {NomeDoLote(vs.LoteId)}");
        if (compra is { } cs) partes.Add($"comprar {Numeros.Kg(cs.Kg)} de {cs.Produto.NomeNaTela}");
        if (trato is { } ts) partes.Add($"{ts.Produto.NomeNaTela} de {NomeDoLote(ts.LoteId)} a {Numeros.Kg(ts.NovoKgDiaPorAnimal)} por animal");
        if (segurar is { } ss) partes.Add($"segurar {NomeDoLote(ss.LoteId)} {ss.Dias} dias");
        if (carroPipa is { } ps) partes.Add($"carro-pipa com {Numeros.Inteiro(ps.LitrosPorViagem)} litros, {ps.ViagensPorSemana} por semana");
        var r = resultado;
        var resumo = $"{string.Join("; ", partes)}. Comida: {Faixa(r.Depois.Comida, hoje)} (antes {Faixa(r.Antes.Comida, hoje)}). Água: {Faixa(r.Depois.Agua, hoje)} " +
            $"(antes {Faixa(r.Antes.Agua, hoje)}). Dinheiro para atravessar: {Reais(r.Dinheiro)}.";

        return new(hoje, horizonte, chuvaValida, p, entradas, venda, compra, trato, segurar, carroPipa, precos, sugeridoVenda, sugeridoSegurar, itens,
            resultado, Consulta(p), resumo, nomeDaSeca);
    }

    /// <summary>As premissas como endereço, com os mesmos nomes do protótipo (refaz a simulação com os números do dia).</summary>
    public static string Consulta(PremissasDoSimulador p) => string.Join("&", new (string Chave, string? Valor)[]
    {
        ("h", p.H?.ToString(CultureInfo.InvariantCulture)), ("vLote", p.VLote?.ToString()), ("vAnimais", p.VAnimais),
        ("vArroba", p.VArroba), ("vCabeca", p.VCabeca), ("cTipo", p.CTipo?.ToString()), ("cNome", p.CNome), ("cKg", p.CKg),
        ("cPreco", p.CPreco), ("tItem", p.TItem), ("tKg", p.TKg), ("sLote", p.SLote?.ToString()),
        ("sDias", p.SDias?.ToString(CultureInfo.InvariantCulture)), ("sArroba", p.SArroba),
        ("chuva", p.Chuva?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("pFonte", p.PFonte?.ToString(CultureInfo.InvariantCulture)), ("pLitros", p.PLitros),
        ("pViagens", p.PViagens?.ToString(CultureInfo.InvariantCulture)), ("pPreco", p.PPreco),
        ("foco", p.Foco == "venda" ? p.Foco : null),
    }.Where(x => !string.IsNullOrWhiteSpace(x.Valor)).Select(x => $"{x.Chave}={Uri.EscapeDataString(x.Valor!)}"));
}
