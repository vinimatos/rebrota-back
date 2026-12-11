using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>O que veio do formulário da ida à fazenda, ainda em texto (como o produtor digitou).</summary>
public sealed record FormularioViagem(
    DateOnly? Data,
    string? Valor,
    MeioDaViagem? Meio = null,
    Equipamento? Equipamento = null,
    Trajeto? Trajeto = null,
    string? Origem = null,
    string? KmIda = null,
    bool SoIda = false,
    string? Consumo = null,
    Combustivel? Combustivel = null,
    string? PrecoLitro = null,
    string? Desgaste = null,
    string? Pedagio = null,
    string? Alimentacao = null,
    string? Descricao = null);

/// <summary>A viagem pronta para gravar: o valor que entra nos gastos e a "foto" do que foi usado.</summary>
public sealed record ViagemPronta(decimal Valor, Viagem Viagem, string? Descricao);

/// <summary>A sugestão para a próxima viagem: o consumo, o combustível e o preço do litro da última do mesmo jeito.</summary>
public sealed record SugestaoViagem(decimal? ConsumoKmL, Combustivel? Combustivel, decimal? PrecoLitro);

/// <summary>
/// A ida à fazenda (deslocamento / visitas), sem banco e sem tela. Só o dia e o valor são exigidos; o resto ajuda a
/// conta, sem travar: com os km, o consumo e o preço do litro, o sistema faz a conta (km ÷ consumo × preço + km ×
/// desgaste + pedágio + alimentação) e ela vira o valor quando o produtor não diz outro. O valor que ele diz (recibo,
/// "botei 200 de combustível") sempre vale.
/// </summary>
public static class ServicoDeslocamento
{
    public const decimal MaximoKmIda = 3000;
    public const decimal MaximoKm = 10_000;

    /// <summary>Os km que entram na conta: ida e volta (o padrão) ou só a ida.</summary>
    public static decimal Km(decimal kmIda, bool soIda) => soIda ? kmIda : kmIda * 2;

    /// <summary>
    /// A conta da viagem. O combustível entra com os km, o consumo e o preço do litro; o desgaste, com os km e o valor
    /// por km; o pedágio e a alimentação somam. Nula quando não dá para fazer a conta do combustível nem a do desgaste
    /// (só pedágio e alimentação não são a viagem toda: o produtor diz o valor).
    /// </summary>
    public static decimal? Conta(decimal? km, decimal? consumoKmL, decimal? precoLitro, decimal? desgasteKm, decimal? pedagio, decimal? alimentacao)
    {
        decimal? combustivel = km is > 0 && consumoKmL is > 0 && precoLitro is > 0 ? km / consumoKmL * precoLitro : null;
        decimal? desgaste = km is > 0 && desgasteKm is > 0 ? km * desgasteKm : null;
        if (combustivel is null && desgaste is null) return null;
        var total = (combustivel ?? 0) + (desgaste ?? 0) + (pedagio ?? 0) + (alimentacao ?? 0);
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Confere o formulário e monta a viagem. Erros por campo, com os nomes das propriedades do formulário ("Valor",
    /// "KmIda", "PrecoLitro"...). Só o dia é sempre exigido; o valor, quando não há conta.
    /// </summary>
    public static (ViagemPronta? Viagem, Dictionary<string, string> Erros) Montar(FormularioViagem f, DateOnly hoje, FrasesDeslocamento t)
    {
        var erros = new Dictionary<string, string>();
        if (f.Data is null) erros["Data"] = t.ErroDia;
        else if (f.Data > hoje) erros["Data"] = t.ErroDiaFuturo;

        decimal? Numero(string campo, string? texto, decimal minimo, decimal maximo, bool zeroVale = false)
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            var n = Numeros.Ler(texto);
            if (n is not { } v || v > maximo || v < minimo || (!zeroVale && v == 0))
            {
                erros[campo] = t.ErroNumero;
                return null;
            }
            return v;
        }

        // O caminho salvo dá os km de ida; os km digitados valem por cima (a viagem foi por outro lugar)
        var kmIda = Numero("KmIda", f.KmIda, 0, MaximoKmIda) ?? f.Trajeto?.KmIda;
        // O equipamento só vale com "Veículo da fazenda" (ou sem dizer como foi); de carro ou moto, fica de fora
        var equipamento = f.Meio is null or MeioDaViagem.VeiculoFazenda ? f.Equipamento : null;
        var consumo = Numero("Consumo", f.Consumo, 0, 100) ?? equipamento?.ConsumoKmL;
        var preco = Numero("PrecoLitro", f.PrecoLitro, 0, 100);
        var desgaste = Numero("Desgaste", f.Desgaste, 0, 100, zeroVale: true);
        var pedagio = Numero("Pedagio", f.Pedagio, 0, 100_000, zeroVale: true);
        var alimentacao = Numero("Alimentacao", f.Alimentacao, 0, 100_000, zeroVale: true);
        var valorDigitado = Numero("Valor", f.Valor, 0, 10_000_000);
        if (f.Descricao is { Length: > 0 } d && d.Trim().Length > ServicoCustos.TamanhoMaximoDescricao)
            erros["Descricao"] = Frases.Preencher(t.ErroMotivo, ("n", ServicoCustos.TamanhoMaximoDescricao));
        var origem = f.Origem?.Trim() is { Length: > 0 } o ? o : f.Trajeto?.Origem;
        if (origem is { Length: > 60 or < 2 }) erros["Origem"] = t.ErroOrigem;

        decimal? km = kmIda is { } ida ? Km(ida, f.SoIda) : null;
        var conta = Conta(km, consumo, preco, desgaste, pedagio, alimentacao);
        if (valorDigitado is null && conta is not > 0 && !erros.ContainsKey("Valor")) erros["Valor"] = t.ErroValor;
        if (erros.Count > 0) return (null, erros);

        var valor = valorDigitado ?? conta!.Value;
        var viagem = new Viagem(
            Meio: equipamento is not null ? MeioDaViagem.VeiculoFazenda : f.Meio,
            EquipamentoId: equipamento?.Id,
            EquipamentoNome: equipamento?.Nome,
            TrajetoId: f.Trajeto?.Id,
            Origem: origem,
            Km: km,
            SoIda: km is not null && f.SoIda,
            ConsumoKmL: consumo,
            Combustivel: f.Combustivel ?? (equipamento?.Combustivel),
            PrecoLitro: preco,
            DesgasteKm: desgaste,
            Pedagio: pedagio,
            Alimentacao: alimentacao,
            CustoCalculado: conta,
            ValorDeclarado: valorDigitado is not null && valorDigitado != conta);
        return (new ViagemPronta(valor, viagem, f.Descricao?.Trim() is { Length: > 0 } m ? m : null), erros);
    }

    /// <summary>
    /// O consumo, o combustível e o preço do litro da última viagem do mesmo jeito (carro com carro, moto com moto, o
    /// mesmo veículo da fazenda), para não digitar de novo. O preço do litro vem da última viagem com preço, de qualquer
    /// jeito, quando o combustível é o mesmo ou não foi dito. Sem viagem anterior, o do equipamento (se houver).
    /// </summary>
    public static SugestaoViagem Sugestao(IEnumerable<Despesa> despesas, MeioDaViagem? meio, Equipamento? equipamento)
    {
        var viagens = despesas.Where(d => d.Viagem is not null).OrderByDescending(d => d.Data).ThenByDescending(d => d.Id).Select(d => d.Viagem!).ToList();
        var mesmoJeito = viagens.Where(v => meio is not null && v.Meio == meio && (equipamento is null || v.EquipamentoId == equipamento.Id)).ToList();
        var consumo = mesmoJeito.FirstOrDefault(v => v.ConsumoKmL is not null)?.ConsumoKmL ?? equipamento?.ConsumoKmL;
        var combustivel = mesmoJeito.FirstOrDefault(v => v.Combustivel is not null)?.Combustivel ?? equipamento?.Combustivel;
        var preco = viagens.FirstOrDefault(v => v.PrecoLitro is not null && (combustivel is null || v.Combustivel is null || v.Combustivel == combustivel))?.PrecoLitro;
        return new(consumo, combustivel, preco);
    }

    /// <summary>A ida à fazenda numa linha, para a lista: "Senhor do Bonfim · 240 km · carro".</summary>
    public static string Resumo(Viagem v)
    {
        var partes = new List<string>();
        if (v.Origem is { } o) partes.Add(o);
        if (v.Km is { } km) partes.Add($"{Numeros.UmaCasa(km)} km" + (v.SoIda ? " (só ida)" : ""));
        if (v.EquipamentoNome is { } e) partes.Add(e);
        else if (v.Meio is { } m) partes.Add(m.Nome().ToLowerInvariant());
        return string.Join(" · ", partes);
    }

    /// <summary>Os km das idas à fazenda (só das que têm km).</summary>
    public static decimal KmTotal(IEnumerable<Despesa> despesas) => despesas.Where(d => d.EhDeslocamento).Sum(d => d.Viagem?.Km ?? 0);

    /// <summary>O gasto com as idas à fazenda num mês (<paramref name="mes"/> = dia 1).</summary>
    public static decimal DoMes(IEnumerable<Despesa> despesas, DateOnly mes) =>
        despesas.Where(d => d.EhDeslocamento && d.Data.Year == mes.Year && d.Data.Month == mes.Month).Sum(d => d.Valor);
}
