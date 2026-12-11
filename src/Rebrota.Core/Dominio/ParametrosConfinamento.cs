using System.Runtime.CompilerServices;

namespace Rebrota.Core.Dominio;

/// <summary>Os grupos dos parâmetros do confinamento, na ordem da tela.</summary>
public enum GrupoParametro { Instalacoes, Nutricao, Adaptacao, Desempenho, Economia, Alertas }

/// <summary>
/// Um número das contas do confinamento: a unidade, a faixa aceita, o padrão (o do documento "Gado Confinado no Semiárido
/// Nordestino — Base técnica para a aplicação") e a fonte. <see cref="AValidar"/>: aproximado ou fora do documento, o
/// zootecnista confere.
/// </summary>
public sealed record ParametroConfinamento(string Chave, GrupoParametro Grupo, string Nome, string Unidade, decimal Padrao, decimal Minimo,
    decimal Maximo, string Fonte, bool AValidar, int Ordem);

/// <summary>
/// Uma linha do histórico de um parâmetro: do sistema (<see cref="FazendaId"/> nulo) ou de uma fazenda (<see cref="Valor"/>
/// nulo = a fazenda voltou ao padrão do sistema).
/// </summary>
public sealed record ValorParametro(long Id, string Chave, Guid? FazendaId, decimal? Valor, string? Motivo, string Usuario, DateTimeOffset Em);

/// <summary>
/// O catálogo dos parâmetros. É a mesma lista que as migrations 0062, 0068, 0072 e 0083 gravam em <c>parametro_confinamento</c> (o banco confere
/// a faixa ao gravar); um teste com o banco confere que as duas batem.
/// </summary>
public static class CatalogoParametros
{
    public static IReadOnlyList<ParametroConfinamento> Todos { get; } =
    [
        new("area_m2_por_cabeca", GrupoParametro.Instalacoes, "Área do curral por cabeça (recomendada)", "m²/cabeça", 12m, 5m, 60m,
            "Embrapa (10 a 12 m² na seca); FGV Agroanalysis (12 a 14 m² para bem-estar)", false, 10),
        new("area_m2_minima_por_cabeca", GrupoParametro.Instalacoes, "Área mínima por cabeça (abaixo disso o app recusa)", "m²/cabeça", 10m, 5m, 60m,
            "Embrapa (10 m² na seca)", false, 20),
        new("cocho_cm_por_cabeca", GrupoParametro.Instalacoes, "Cocho por cabeça", "cm/cabeça", 70m, 20m, 150m,
            "Embrapa", false, 30),
        new("cocho_pasto_sal_cm", GrupoParametro.Instalacoes, "Cocho por cabeça no pasto: sal mineral", "cm/cabeça", 5m, 2m, 30m,
            "Literatura técnica (3 a 6 cm por cabeça no cocho de sal; aprox.)", true, 31),
        new("cocho_pasto_proteinado_cm", GrupoParametro.Instalacoes, "Cocho por cabeça no pasto: proteinado", "cm/cabeça", 15m, 5m, 60m,
            "Literatura técnica (10 a 20 cm no proteinado de baixo consumo; aprox.)", true, 32),
        new("cocho_pasto_racao_cm", GrupoParametro.Instalacoes, "Cocho por cabeça no pasto: ração, proteico-energético ou volumoso", "cm/cabeça", 40m, 10m, 100m,
            "Literatura técnica (30 a 50 cm quando o lote todo come junto; aprox.)", true, 33),
        new("sombra_m2_por_cabeca", GrupoParametro.Instalacoes, "Sombra mínima por cabeça", "m²/cabeça", 2.5m, 0.5m, 10m,
            "Literatura técnica (2,5 a 4 m², tela 80% ou telhado; aprox.)", true, 40),
        new("agua_litros_cabeca_dia", GrupoParametro.Instalacoes, "Água por cabeça por dia", "L/cabeça/dia", 50m, 20m, 150m,
            "Embrapa", false, 50),
        new("agua_dias_reserva", GrupoParametro.Instalacoes, "Reserva de água do curral", "dias", 3m, 1m, 30m,
            "Embrapa Pecuária Sul (no mínimo 3 dias)", false, 60),
        new("tratos_por_dia", GrupoParametro.Instalacoes, "Tratos por dia", "tratos", 2m, 1m, 6m,
            "Embrapa (2 a 3 por dia)", false, 70),
        new("cms_pct_pv", GrupoParametro.Nutricao, "Consumo de matéria seca", "% do peso vivo", 2.3m, 1m, 4m,
            "BR-CORTE/NRC (2,0 a 2,5%; cai com o calor e com o peso; aprox.)", true, 10),
        new("pb_min_pct", GrupoParametro.Nutricao, "Proteína bruta mínima (terminação)", "% da MS", 12m, 3m, 30m,
            "BR-CORTE/NRC (12 a 14%; aprox.)", true, 20),
        new("pb_max_pct", GrupoParametro.Nutricao, "Proteína bruta máxima (terminação)", "% da MS", 14m, 3m, 30m,
            "BR-CORTE/NRC (12 a 14%; aprox.)", true, 30),
        new("ndt_min_pct", GrupoParametro.Nutricao, "Energia (NDT) mínima (terminação)", "% da MS", 68m, 30m, 95m,
            "BR-CORTE/NRC (68 a 75% para ganho de 1,2 a 1,6 kg; aprox.)", true, 40),
        new("ndt_max_pct", GrupoParametro.Nutricao, "Energia (NDT) máxima (terminação)", "% da MS", 75m, 30m, 95m,
            "BR-CORTE/NRC (68 a 75% para ganho de 1,2 a 1,6 kg; aprox.)", true, 50),
        new("fdn_min_pct", GrupoParametro.Nutricao, "Fibra (FDN) mínima", "% da MS", 20m, 5m, 60m,
            "BR-CORTE/NRC (~20%, com volumoso picado; aprox.)", true, 60),
        new("ee_aviso_pct", GrupoParametro.Nutricao, "Gordura (extrato etéreo): aviso", "% da MS", 6m, 1m, 15m,
            "BR-CORTE/NRC (6 a 7%; aprox.)", true, 70),
        new("ee_max_pct", GrupoParametro.Nutricao, "Gordura (extrato etéreo): máximo", "% da MS", 7m, 1m, 15m,
            "BR-CORTE/NRC (6 a 7%; aprox.)", true, 80),
        new("volumoso_min_pct", GrupoParametro.Nutricao, "Volumoso mínimo na dieta", "% da MS", 20m, 0m, 100m,
            "Embrapa (de 80:20 a 20:80; faixas de 83:17 a 17:83)", true, 90),
        new("volumoso_max_pct", GrupoParametro.Nutricao, "Volumoso máximo na dieta", "% da MS", 80m, 0m, 100m,
            "Embrapa (de 80:20 a 20:80; faixas de 83:17 a 17:83)", true, 100),
        new("palma_max_pct", GrupoParametro.Nutricao, "Palma máxima", "% da MS", 40m, 5m, 80m,
            "Redalyc (novilhas: até 40% da MS deu o melhor ganho); UESB (vacas de leite: 48%)", true, 110),
        new("fibroso_min_pct_com_palma", GrupoParametro.Nutricao, "Volumoso com fibra mínimo quando há palma", "% da MS", 10m, 0m, 60m,
            "Sugestão do app: o documento só diz que é obrigatório (a validar)", true, 120),
        new("ureia_max_pct", GrupoParametro.Nutricao, "Ureia máxima na dieta", "% da MS", 1m, 0m, 3m,
            "UEM (1% da MS da dieta total)", false, 130),
        new("ureia_g_kg_pv_trato_max", GrupoParametro.Nutricao, "Ureia por trato: limite de segurança", "g/kg de peso vivo", 0.44m, 0.05m, 2m,
            "UEM (0,44 g/kg de peso vivo em jejum dá sinais clínicos)", false, 140),
        new("ureia_max_parcela_pb_pct", GrupoParametro.Nutricao, "Proteína vinda da ureia: máximo", "% da proteína", 33m, 0m, 100m,
            "Sugestão do app (um terço da proteína; a validar)", true, 150),
        new("caroco_max_pct", GrupoParametro.Nutricao, "Caroço de algodão máximo", "% da MS", 15m, 0m, 40m,
            "Documento (\"limitar pelo teor de gordura, ~15% da MS\"; lido como inclusão máxima)", true, 160),
        new("nao_usual_max_pct", GrupoParametro.Nutricao, "Alimentos não usuais: máximo", "% da MS", 20m, 0m, 100m,
            "Embrapa (até 20% da ração total)", false, 170),
        new("sobra_meta_min_pct", GrupoParametro.Nutricao, "Sobra no cocho: meta mínima", "% do fornecido", 2m, 0m, 30m,
            "Documento (2 a 5%; aprox.)", true, 180),
        new("sobra_meta_max_pct", GrupoParametro.Nutricao, "Sobra no cocho: meta máxima", "% do fornecido", 5m, 0m, 30m,
            "Documento (2 a 5%; aprox.)", true, 190),
        new("dias_recepcao", GrupoParametro.Adaptacao, "Recepção (só água e volumoso, sem concentrado nem ureia)", "dias", 1m, 0m, 5m,
            "Embrapa (primeiras 24 horas)", false, 10),
        new("dias_por_fase_adaptacao", GrupoParametro.Adaptacao, "Dias de cada fase da adaptação", "dias", 5m, 2m, 15m,
            "Documento (3 fases de 5 dias; Embrapa: 15 a 30 dias até o consumo firmar)", true, 20),
        new("concentrado_fase1_pct", GrupoParametro.Adaptacao, "Concentrado na fase 1 (teto: o da dieta final)", "% da MS", 40m, 0m, 100m,
            "Documento (30 a 40%), subindo de 10 em 10 pontos para não disparar o alerta de acidose", true, 30),
        new("concentrado_fase2_pct", GrupoParametro.Adaptacao, "Concentrado na fase 2 (teto: o da dieta final)", "% da MS", 50m, 0m, 100m,
            "Documento (45 a 50%), subindo de 10 em 10 pontos", true, 40),
        new("concentrado_fase3_pct", GrupoParametro.Adaptacao, "Concentrado na fase 3 (teto: o da dieta final)", "% da MS", 60m, 0m, 100m,
            "Documento (55 a 60%), subindo de 10 em 10 pontos", true, 50),
        new("ureia_fase1_pct", GrupoParametro.Adaptacao, "Ureia na fase 1", "% da dose final", 33m, 0m, 100m,
            "Documento (um terço da dose final)", false, 60),
        new("ureia_fase2_pct", GrupoParametro.Adaptacao, "Ureia na fase 2", "% da dose final", 67m, 0m, 100m,
            "Documento (dois terços da dose final)", false, 70),
        new("ureia_fase3_pct", GrupoParametro.Adaptacao, "Ureia na fase 3", "% da dose final", 100m, 0m, 100m,
            "Documento (dose final)", false, 80),
        new("acidose_salto_max_pp", GrupoParametro.Adaptacao, "Subida de concentrado que vira alerta", "pontos de %", 10m, 1m, 50m,
            "Documento (mais de 10 pontos em menos de 4 dias)", true, 90),
        new("acidose_janela_dias", GrupoParametro.Adaptacao, "Janela da subida de concentrado", "dias", 4m, 1m, 14m,
            "Documento (menos de 4 dias)", true, 100),
        new("gmd_max_terminacao", GrupoParametro.Desempenho, "Ganho máximo esperado: terminação", "kg/dia", 1.6m, 0m, 3m,
            "Documento (1,2 a 1,6 kg; aprox.)", true, 10),
        new("gmd_max_seca", GrupoParametro.Desempenho, "Ganho máximo esperado: engorda de seca", "kg/dia", 1.2m, 0m, 3m,
            "Documento (0,8 a 1,2 kg; aprox.)", true, 20),
        new("gmd_max_semiconfinamento", GrupoParametro.Desempenho, "Ganho máximo esperado: semiconfinamento", "kg/dia", 1m, 0m, 3m,
            "Documento (0,6 a 1,0 kg; aprox.)", true, 30),
        new("gmd_max_manutencao", GrupoParametro.Desempenho, "Ganho máximo esperado: manutenção na seca", "kg/dia", 0.3m, 0m, 3m,
            "Documento (0 a 0,3 kg; aprox.)", true, 40),
        new("fator_gmd_adaptacao", GrupoParametro.Desempenho, "Ganho na adaptação em relação ao planejado", "vezes", 1m, 0.2m, 1.5m,
            "Regra do app: o ganho planejado é a média do ciclo inteiro (1 = igual); a validar", true, 50),
        new("rc_entrada_pct", GrupoParametro.Desempenho, "Rendimento de carcaça na entrada", "%", 50m, 40m, 65m,
            "Documento (50% para boi magro; aprox.)", true, 60),
        new("rc_saida_pct", GrupoParametro.Desempenho, "Rendimento de carcaça na saída", "%", 54m, 40m, 65m,
            "Documento (52 a 56% para zebuíno terminado no confinamento; aprox.)", true, 70),
        new("desconto_jejum_pct", GrupoParametro.Desempenho, "Desconto no peso de quem não pesou em jejum", "%", 0m, 0m, 10m,
            "Sugestão do app (3 a 5% de enchimento; a validar). Zero: não desconta", true, 80),
        new("peso_abate_macho_min", GrupoParametro.Desempenho, "Peso de abate do macho: mínimo", "kg", 450m, 200m, 900m,
            "Embrapa (estrutura média: 450 a 520 kg)", false, 90),
        new("peso_abate_macho_max", GrupoParametro.Desempenho, "Peso de abate do macho: máximo", "kg", 520m, 200m, 900m,
            "Embrapa (estrutura média: 450 a 520 kg)", false, 100),
        new("peso_abate_femea_min", GrupoParametro.Desempenho, "Peso de abate da fêmea: mínimo", "kg", 400m, 200m, 900m,
            "Embrapa (estrutura média: 400 a 475 kg)", false, 110),
        new("peso_abate_femea_max", GrupoParametro.Desempenho, "Peso de abate da fêmea: máximo", "kg", 475m, 200m, 900m,
            "Embrapa (estrutura média: 400 a 475 kg)", false, 120),
        new("homogeneidade_pct", GrupoParametro.Desempenho, "Diferença de peso na entrada (para mais ou para menos)", "%", 10m, 1m, 50m,
            "Documento (±10% no lote; aprox.)", true, 130),
        new("pesagem_intervalo_dias", GrupoParametro.Desempenho, "Pesar o lote a cada", "dias", 30m, 7m, 90m,
            "Documento (28 a 30 dias; aprox.)", true, 140),
        new("gmd_intervalo_minimo_dias", GrupoParametro.Desempenho, "Menor intervalo entre pesagens para medir o ganho", "dias", 14m, 7m, 60m,
            "Mesma regra do resto do app (Gado:IntervaloMinimoPesagemDias)", false, 150),
        new("gmd_alerta_pct", GrupoParametro.Desempenho, "Ganho real abaixo de (do planejado)", "%", 85m, 50m, 100m,
            "Documento (85% do planejado)", true, 160),
        new("gmd_pasto_seca", GrupoParametro.Desempenho, "Ganho no pasto na seca (lote sem pesagem recente)", "kg/dia", 0m, -1m, 1.5m,
            "Documento (na seca o pasto não sustenta ganho; aprox.)", true, 170),
        new("parcela_alimentacao_pct", GrupoParametro.Economia, "Parte da diária que é comida", "%", 80m, 30m, 100m,
            "Compre Rural/Scot (cerca de 80% da diária)", false, 10),
        new("mortalidade_pct", GrupoParametro.Economia, "Mortalidade esperada", "%", 0.5m, 0m, 10m,
            "Documento (abaixo de 0,5% em confinamento bem conduzido; aprox.)", true, 20),
        new("funrural_pct", GrupoParametro.Economia, "Funrural na venda", "% da venda", 1.5m, 0m, 5m,
            "Pessoa física: 1,2% + 0,1% + 0,2% (Lei 13.606/2018). Depende do enquadramento: confirmar com o contador", true, 30),
        new("comissao_pct", GrupoParametro.Economia, "Comissão na venda", "% da venda", 0m, 0m, 10m,
            "Informar (corretor, leiloeiro)", false, 40),
        new("juros_mes_pct", GrupoParametro.Economia, "Juros ao mês (dinheiro parado no gado e na comida)", "% ao mês", 0m, 0m, 10m,
            "Informar (pergunta em aberto no documento)", false, 50),
        new("sanidade_reais_cabeca", GrupoParametro.Economia, "Sanidade por cabeça (previsão)", "R$/cabeça", 0m, 0m, 5000m,
            "Informar", false, 60),
        new("frete_reais_cabeca", GrupoParametro.Economia, "Frete por cabeça (previsão)", "R$/cabeça", 0m, 0m, 5000m,
            "Informar", false, 70),
        new("cenario_preco_pct", GrupoParametro.Economia, "Variação dos cenários de preço", "%", 10m, 1m, 50m,
            "Documento (preço de hoje, 10% a menos e 10% a mais)", false, 80),
        new("cotacao_validade_dias", GrupoParametro.Economia, "Cotação mais velha que isso: avisar", "dias", 15m, 1m, 120m,
            "Regra do app", false, 90),
        new("agua_dias_alerta", GrupoParametro.Alertas, "Água para menos de", "dias", 15m, 1m, 90m,
            "Documento (15 dias; aprox.)", true, 10),
        new("estoque_dias_grave", GrupoParametro.Alertas, "Comida para menos de (grave)", "dias", 7m, 1m, 60m,
            "Regra do app", false, 20),
        new("margem_grave_pct", GrupoParametro.Alertas, "Preço abaixo do equilíbrio que vira grave", "%", 10m, 1m, 50m,
            "Regra do app", false, 30),
        new("sinal_dias_seguidos", GrupoParametro.Alertas, "Sinal no cocho ou nas fezes por dias seguidos", "dias", 2m, 1m, 10m,
            "Sugestão do app (a validar)", true, 40),
        new("cocho_nota_sobra_alta", GrupoParametro.Alertas, "Nota do cocho que é sobra alta (igual ou acima)", "nota de 0 a 4", 3m, 1m, 4m,
            "Sugestão do app (a validar)", true, 50),
        new("fezes_nota_mole", GrupoParametro.Alertas, "Nota das fezes que é mole (igual ou abaixo)", "nota de 1 a 5", 2m, 1m, 5m,
            "Sugestão do app (a validar)", true, 60),
        new("ajuste_cocho_pct", GrupoParametro.Alertas, "Ajuste do trato pela leitura do cocho", "%", 5m, 0m, 20m,
            "Sugestão do app (a validar)", true, 70),
        new("aviso_mercado_dias", GrupoParametro.Alertas, "Aviso do mercado: no máximo um por lote a cada", "dias", 7m, 1m, 60m,
            "Regra do app", false, 80),
        new("aviso_mercado_mudanca_pct", GrupoParametro.Alertas, "Aviso do mercado: mudança na conta do lote", "% do custo do lote", 5m, 1m, 50m,
            "Regra do app", false, 90),
    ];

    private static readonly Dictionary<string, ParametroConfinamento> PorChave = Todos.ToDictionary(p => p.Chave, StringComparer.Ordinal);

    public static ParametroConfinamento? Obter(string chave) => PorChave.GetValueOrDefault(chave);

    public static string Nome(this GrupoParametro grupo) => grupo switch
    {
        GrupoParametro.Instalacoes => "Curral e água",
        GrupoParametro.Nutricao => "Dieta",
        GrupoParametro.Adaptacao => "Adaptação à dieta",
        GrupoParametro.Desempenho => "Ganho de peso e pesagem",
        GrupoParametro.Economia => "Dinheiro",
        _ => "Alertas",
    };

    /// <summary>"1,5", "0,44", "12": o número do parâmetro, com as casas que ele tem.</summary>
    public static string Formatar(decimal valor) => valor.ToString("#,##0.####", Numeros.PtBr);

    /// <summary>A mensagem de erro do valor digitado (nula: pode gravar).</summary>
    public static string? ValidarValor(ParametroConfinamento parametro, decimal? valor) =>
        valor is not { } v ? "Informe um número."
        : v < parametro.Minimo || v > parametro.Maximo
            ? $"Use um valor de {Formatar(parametro.Minimo)} a {Formatar(parametro.Maximo)} ({parametro.Unidade})."
            : null;
}

/// <summary>
/// Os parâmetros em uso numa conta: o valor da fazenda, senão o do sistema, senão o padrão do catálogo. Cada propriedade
/// lê a chave de mesmo nome (<c>AreaM2PorCabeca</c> → <c>area_m2_por_cabeca</c>). Sem banco: as contas recebem pronto.
/// </summary>
public sealed class ParametrosConfinamento
{
    private readonly Dictionary<string, decimal> _valores;

    public ParametrosConfinamento(IReadOnlyDictionary<string, decimal>? valores = null)
    {
        _valores = new(StringComparer.Ordinal);
        foreach (var (chave, valor) in valores ?? new Dictionary<string, decimal>())
        {
            if (CatalogoParametros.Obter(chave) is null) throw new ArgumentException($"Parâmetro desconhecido: {chave}.", nameof(valores));
            _valores[chave] = valor;
        }
    }

    /// <summary>Os padrões do documento.</summary>
    public static ParametrosConfinamento Padrao { get; } = new();

    public decimal this[string chave] => _valores.TryGetValue(chave, out var valor) ? valor
        : (CatalogoParametros.Obter(chave) ?? throw new ArgumentException($"Parâmetro desconhecido: {chave}.", nameof(chave))).Padrao;

    /// <summary>Verdadeiro quando o valor em uso não é o padrão do catálogo.</summary>
    public bool Mudou(string chave) => _valores.TryGetValue(chave, out var valor) && valor != CatalogoParametros.Obter(chave)!.Padrao;

    /// <summary>Uma cópia com alguns valores trocados (simulação, testes).</summary>
    public ParametrosConfinamento Com(params (string Chave, decimal Valor)[] trocas)
    {
        var valores = new Dictionary<string, decimal>(_valores, StringComparer.Ordinal);
        foreach (var (chave, valor) in trocas) valores[chave] = valor;
        return new(valores);
    }

    /// <summary>
    /// Monta os valores em uso a partir do histórico: em cada chave vale a linha mais nova da fazenda (a que volta ao padrão
    /// solta a fazenda) e, sem ela, a mais nova do sistema.
    /// </summary>
    public static ParametrosConfinamento Montar(IEnumerable<ValorParametro> historico)
    {
        var lista = historico.ToList();
        var valores = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var grupo in lista.Where(v => v.FazendaId is null).GroupBy(v => v.Chave))
            valores[grupo.Key] = grupo.OrderByDescending(v => v.Em).ThenByDescending(v => v.Id).First().Valor!.Value;
        foreach (var grupo in lista.Where(v => v.FazendaId is not null).GroupBy(v => v.Chave))
            if (grupo.OrderByDescending(v => v.Em).ThenByDescending(v => v.Id).First().Valor is { } daFazenda) valores[grupo.Key] = daFazenda;
        return new(valores.Where(v => CatalogoParametros.Obter(v.Key) is not null).ToDictionary());
    }

    /// <summary>A chave da propriedade: <c>AreaM2PorCabeca</c> → <c>area_m2_por_cabeca</c>.</summary>
    public static string Chave(string propriedade)
    {
        var texto = new System.Text.StringBuilder(propriedade.Length + 8);
        for (var i = 0; i < propriedade.Length; i++)
        {
            if (i > 0 && char.IsUpper(propriedade[i])) texto.Append('_');
            texto.Append(char.ToLowerInvariant(propriedade[i]));
        }
        return texto.ToString();
    }

    private decimal Valor([CallerMemberName] string propriedade = "") => this[Chave(propriedade)];

    /// <summary>Área do curral por cabeça (recomendada).</summary>
    public decimal AreaM2PorCabeca => Valor();
    /// <summary>Área mínima por cabeça (abaixo disso o app recusa).</summary>
    public decimal AreaM2MinimaPorCabeca => Valor();
    /// <summary>Cocho por cabeça.</summary>
    public decimal CochoCmPorCabeca => Valor();
    /// <summary>Cocho por cabeça no pasto, quando o lote só recebe sal mineral (ou nada lançado).</summary>
    public decimal CochoPastoSalCm => Valor();
    /// <summary>Cocho por cabeça no pasto, com proteinado.</summary>
    public decimal CochoPastoProteinadoCm => Valor();
    /// <summary>Cocho por cabeça no pasto, com ração, proteico-energético ou volumoso no cocho.</summary>
    public decimal CochoPastoRacaoCm => Valor();
    /// <summary>Sombra mínima por cabeça.</summary>
    public decimal SombraM2PorCabeca => Valor();
    /// <summary>Água por cabeça por dia.</summary>
    public decimal AguaLitrosCabecaDia => Valor();
    /// <summary>Reserva de água do curral.</summary>
    public decimal AguaDiasReserva => Valor();
    /// <summary>Tratos por dia.</summary>
    public decimal TratosPorDia => Valor();
    /// <summary>Consumo de matéria seca.</summary>
    public decimal CmsPctPv => Valor();
    /// <summary>Proteína bruta mínima (terminação).</summary>
    public decimal PbMinPct => Valor();
    /// <summary>Proteína bruta máxima (terminação).</summary>
    public decimal PbMaxPct => Valor();
    /// <summary>Energia (NDT) mínima (terminação).</summary>
    public decimal NdtMinPct => Valor();
    /// <summary>Energia (NDT) máxima (terminação).</summary>
    public decimal NdtMaxPct => Valor();
    /// <summary>Fibra (FDN) mínima.</summary>
    public decimal FdnMinPct => Valor();
    /// <summary>Gordura (extrato etéreo): aviso.</summary>
    public decimal EeAvisoPct => Valor();
    /// <summary>Gordura (extrato etéreo): máximo.</summary>
    public decimal EeMaxPct => Valor();
    /// <summary>Volumoso mínimo na dieta.</summary>
    public decimal VolumosoMinPct => Valor();
    /// <summary>Volumoso máximo na dieta.</summary>
    public decimal VolumosoMaxPct => Valor();
    /// <summary>Palma máxima.</summary>
    public decimal PalmaMaxPct => Valor();
    /// <summary>Volumoso com fibra mínimo quando há palma.</summary>
    public decimal FibrosoMinPctComPalma => Valor();
    /// <summary>Ureia máxima na dieta.</summary>
    public decimal UreiaMaxPct => Valor();
    /// <summary>Ureia por trato: limite de segurança.</summary>
    public decimal UreiaGKgPvTratoMax => Valor();
    /// <summary>Proteína vinda da ureia: máximo.</summary>
    public decimal UreiaMaxParcelaPbPct => Valor();
    /// <summary>Caroço de algodão máximo.</summary>
    public decimal CarocoMaxPct => Valor();
    /// <summary>Alimentos não usuais: máximo.</summary>
    public decimal NaoUsualMaxPct => Valor();
    /// <summary>Sobra no cocho: meta mínima.</summary>
    public decimal SobraMetaMinPct => Valor();
    /// <summary>Sobra no cocho: meta máxima.</summary>
    public decimal SobraMetaMaxPct => Valor();
    /// <summary>Recepção (só água e volumoso, sem concentrado nem ureia).</summary>
    public decimal DiasRecepcao => Valor();
    /// <summary>Dias de cada fase da adaptação.</summary>
    public decimal DiasPorFaseAdaptacao => Valor();
    /// <summary>Concentrado na fase 1 (teto: o da dieta final).</summary>
    public decimal ConcentradoFase1Pct => Valor();
    /// <summary>Concentrado na fase 2 (teto: o da dieta final).</summary>
    public decimal ConcentradoFase2Pct => Valor();
    /// <summary>Concentrado na fase 3 (teto: o da dieta final).</summary>
    public decimal ConcentradoFase3Pct => Valor();
    /// <summary>Ureia na fase 1.</summary>
    public decimal UreiaFase1Pct => Valor();
    /// <summary>Ureia na fase 2.</summary>
    public decimal UreiaFase2Pct => Valor();
    /// <summary>Ureia na fase 3.</summary>
    public decimal UreiaFase3Pct => Valor();
    /// <summary>Subida de concentrado que vira alerta.</summary>
    public decimal AcidoseSaltoMaxPp => Valor();
    /// <summary>Janela da subida de concentrado.</summary>
    public decimal AcidoseJanelaDias => Valor();
    /// <summary>Ganho máximo esperado: terminação.</summary>
    public decimal GmdMaxTerminacao => Valor();
    /// <summary>Ganho máximo esperado: engorda de seca.</summary>
    public decimal GmdMaxSeca => Valor();
    /// <summary>Ganho máximo esperado: semiconfinamento.</summary>
    public decimal GmdMaxSemiconfinamento => Valor();
    /// <summary>Ganho máximo esperado: manutenção na seca.</summary>
    public decimal GmdMaxManutencao => Valor();
    /// <summary>Ganho na adaptação em relação ao planejado.</summary>
    public decimal FatorGmdAdaptacao => Valor();
    /// <summary>Rendimento de carcaça na entrada.</summary>
    public decimal RcEntradaPct => Valor();
    /// <summary>Rendimento de carcaça na saída.</summary>
    public decimal RcSaidaPct => Valor();
    /// <summary>Desconto no peso de quem não pesou em jejum.</summary>
    public decimal DescontoJejumPct => Valor();
    /// <summary>Peso de abate do macho: mínimo.</summary>
    public decimal PesoAbateMachoMin => Valor();
    /// <summary>Peso de abate do macho: máximo.</summary>
    public decimal PesoAbateMachoMax => Valor();
    /// <summary>Peso de abate da fêmea: mínimo.</summary>
    public decimal PesoAbateFemeaMin => Valor();
    /// <summary>Peso de abate da fêmea: máximo.</summary>
    public decimal PesoAbateFemeaMax => Valor();
    /// <summary>Diferença de peso na entrada (para mais ou para menos).</summary>
    public decimal HomogeneidadePct => Valor();
    /// <summary>Pesar o lote a cada.</summary>
    public decimal PesagemIntervaloDias => Valor();
    /// <summary>Menor intervalo entre pesagens para medir o ganho.</summary>
    public decimal GmdIntervaloMinimoDias => Valor();
    /// <summary>Ganho real abaixo de (do planejado).</summary>
    public decimal GmdAlertaPct => Valor();
    /// <summary>Ganho no pasto na seca, para o lote sem pesagem recente (comparador; pode ser negativo).</summary>
    public decimal GmdPastoSeca => Valor();
    /// <summary>Parte da diária que é comida.</summary>
    public decimal ParcelaAlimentacaoPct => Valor();
    /// <summary>Mortalidade esperada.</summary>
    public decimal MortalidadePct => Valor();
    /// <summary>Funrural na venda.</summary>
    public decimal FunruralPct => Valor();
    /// <summary>Comissão na venda.</summary>
    public decimal ComissaoPct => Valor();
    /// <summary>Juros ao mês (dinheiro parado no gado e na comida).</summary>
    public decimal JurosMesPct => Valor();
    /// <summary>Sanidade por cabeça (previsão).</summary>
    public decimal SanidadeReaisCabeca => Valor();
    /// <summary>Frete por cabeça (previsão).</summary>
    public decimal FreteReaisCabeca => Valor();
    /// <summary>Variação dos cenários de preço.</summary>
    public decimal CenarioPrecoPct => Valor();
    /// <summary>Cotação mais velha que isso: avisar.</summary>
    public decimal CotacaoValidadeDias => Valor();
    /// <summary>Água para menos de.</summary>
    public decimal AguaDiasAlerta => Valor();
    /// <summary>Comida para menos de (grave).</summary>
    public decimal EstoqueDiasGrave => Valor();
    /// <summary>Preço abaixo do equilíbrio que vira grave.</summary>
    public decimal MargemGravePct => Valor();
    /// <summary>Sinal no cocho ou nas fezes por dias seguidos.</summary>
    public decimal SinalDiasSeguidos => Valor();
    /// <summary>Nota do cocho que é sobra alta (igual ou acima).</summary>
    public decimal CochoNotaSobraAlta => Valor();
    /// <summary>Nota das fezes que é mole (igual ou abaixo).</summary>
    public decimal FezesNotaMole => Valor();
    /// <summary>Ajuste do trato pela leitura do cocho.</summary>
    public decimal AjusteCochoPct => Valor();
    /// <summary>Aviso do mercado: no máximo um por lote a cada.</summary>
    public decimal AvisoMercadoDias => Valor();
    /// <summary>Aviso do mercado: mudança na conta do lote (em % do custo do lote) que vale avisar.</summary>
    public decimal AvisoMercadoMudancaPct => Valor();
}
