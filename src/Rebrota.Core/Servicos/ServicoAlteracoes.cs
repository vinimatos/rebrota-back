using System.Globalization;
using System.Text.Json;
using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>Um campo que mudou numa correção, já em palavras: "Quantidade: 100 kg → 80 kg".</summary>
public sealed record MudancaDeCampo(string Campo, string Antes, string Depois);

/// <summary>
/// O rastro das correções em palavras do produtor, sem banco e sem tela. O antes e o depois vêm do banco em JSON,
/// com os nomes das colunas (<c>kg</c>, <c>valor</c>, <c>data</c>...); aqui viram "Quantidade: 100 kg → 80 kg".
/// Campo desconhecido (coluna nova) fica de fora em vez de aparecer com nome técnico.
/// </summary>
public static class ServicoAlteracoes
{
    /// <summary>A ordem em que os campos aparecem (a mesma dos formulários).</summary>
    private static readonly string[] Ordem = ["tipo", "nome", "categoria", "descricao", "fase", "kg", "kg_saco", "litros", "animais", "valor", "comprador", "motivo", "data", "vence_em", "mes", "todo_mes", "ate_mes", "lote", "engorda", "estrutura", "obra", "semanas",
        "classe", "nao_usual", "ms_pct", "pb_pct", "ndt_pct", "fdn_pct", "ee_pct", "laudo", "produto_tipo", "produto_nome",
        "meio", "equipamento", "origem", "km", "so_ida", "consumo_km_l", "combustivel", "preco_litro", "desgaste_km", "pedagio", "alimentacao",
        "valor_compra", "animais_compra", "peso_entrada_kg", "data_entrada", "meta_recria_arrobas", "meta_venda_arrobas", "ganho_recria_kg_dia",
        "ganho_engorda_kg_dia", "suplemento", "custo_mes_cabeca"];

    /// <summary>Os campos que mudaram, na ordem do formulário. Vazio na exclusão (não há "depois").</summary>
    public static IReadOnlyList<MudancaDeCampo> Mudancas(Alteracao alteracao, DateOnly hoje)
    {
        if (alteracao.Depois is null) return [];
        using var antes = JsonDocument.Parse(alteracao.Antes);
        using var depois = JsonDocument.Parse(alteracao.Depois);
        var lista = new List<MudancaDeCampo>();
        foreach (var campo in Ordem)
        {
            var temAntes = antes.RootElement.TryGetProperty(campo, out var a);
            var temDepois = depois.RootElement.TryGetProperty(campo, out var d);
            if (!temAntes && !temDepois) continue;
            var textoAntes = temAntes ? Valor(alteracao.Registro, campo, a, hoje) : "—";
            var textoDepois = temDepois ? Valor(alteracao.Registro, campo, d, hoje) : "—";
            if (textoAntes != textoDepois) lista.Add(new(Rotulo(alteracao.Registro, campo), textoAntes, textoDepois));
        }
        return lista;
    }

    /// <summary>
    /// O aviso depois de salvar a correção: "Quantidade: 100 kg → 80 kg." O <paramref name="depois"/> é a alteração
    /// mais recente do registro depois de salvar; se é a mesma de <paramref name="antes"/>, nada mudou.
    /// </summary>
    public static string AvisoDaCorrecao(Alteracao? antes, Alteracao? depois, DateOnly hoje) =>
        depois is null || depois.Id == antes?.Id || depois.Operacao != OperacaoAlteracao.Corrigiu
            ? "Nada mudou."
            : string.Join(" ", Mudancas(depois, hoje).Select(m => $"{m.Campo}: {m.Antes} → {m.Depois}."));

    /// <summary>O registro numa linha, para a exclusão: "Ração · 100 kg · R$ 50,00 · 1 de novembro".</summary>
    public static string Resumo(RegistroAlterado registro, string json, DateOnly hoje)
    {
        using var documento = JsonDocument.Parse(json);
        var partes = new List<string>();
        foreach (var campo in Ordem)
        {
            if (campo is "todo_mes" or "ate_mes" or "semanas" or "lote" or "engorda" or "nao_usual" or "ms_pct" or "pb_pct" or "ndt_pct" or "fdn_pct" or "ee_pct"
                or "laudo" or "produto_nome" or "so_ida" or "consumo_km_l" or "combustivel" or "preco_litro" or "desgaste_km" or "pedagio" or "alimentacao") continue;
            if (!documento.RootElement.TryGetProperty(campo, out var valor) || valor.ValueKind == JsonValueKind.Null) continue;
            partes.Add(Valor(registro, campo, valor, hoje));
        }
        return string.Join(" · ", partes);
    }

    private static string Rotulo(RegistroAlterado registro, string campo) => campo switch
    {
        "tipo" => "Produto",
        "nome" => registro is RegistroAlterado.Protocolo or RegistroAlterado.Ingrediente ? "Nome" : "Nome do produto",
        "categoria" => registro == RegistroAlterado.Despesa ? "Tipo de despesa" : "Tipo de custo",
        "descricao" => "Descrição",
        "fase" => "Fase do lote",
        "kg" => "Quantidade",
        "kg_saco" => "Peso do saco",
        "litros" => registro == RegistroAlterado.LeiteVenda ? "Litros entregues" : "Litros do dia",
        "animais" => "Animais ordenhados",
        "comprador" => "Comprador",
        "valor" => registro switch
        {
            RegistroAlterado.CustoFixo => "Valor por mês", RegistroAlterado.Despesa => "Valor", RegistroAlterado.LeiteVenda => "Valor recebido",
            _ => "Valor pago",
        },
        "motivo" => "Motivo",
        "data" => "Dia",
        "vence_em" => "Validade",
        "mes" => "A partir de",
        "todo_mes" => "Repete todo mês",
        "ate_mes" => "Vale até",
        "semanas" => "Semanas",
        "lote" => "Lote",
        "engorda" => "Engorda",
        "estrutura" => "Compra da estrutura",
        "obra" => "Obra",
        "classe" => "Tipo de alimento",
        "nao_usual" => "Alimento não usual",
        "ms_pct" => "Matéria seca",
        "pb_pct" => "Proteína bruta",
        "ndt_pct" => "Energia (NDT)",
        "fdn_pct" => "Fibra (FDN)",
        "ee_pct" => "Gordura (EE)",
        "laudo" => "De onde vêm os números",
        "produto_tipo" => "Produto do estoque",
        "produto_nome" => "Nome no estoque",
        "meio" => "Como foi",
        "equipamento" => "Veículo da fazenda",
        "origem" => "Caminho",
        "km" => "Km",
        "so_ida" => "Só a ida",
        "consumo_km_l" => "Km com 1 litro",
        "combustivel" => "Combustível",
        "preco_litro" => "Preço do litro",
        "desgaste_km" => "Desgaste por km",
        "pedagio" => "Pedágio",
        "alimentacao" => "Alimentação",
        "valor_compra" => "Valor pago pelo lote",
        "animais_compra" => "Animais na entrada",
        "peso_entrada_kg" => "Peso na entrada",
        "data_entrada" => "Dia da entrada",
        "meta_recria_arrobas" => "Recria até",
        "meta_venda_arrobas" => "Vende com",
        "ganho_recria_kg_dia" => "Ganho por dia na recria",
        "ganho_engorda_kg_dia" => "Ganho por dia na engorda",
        "suplemento" => "Gasto com suplemento",
        "custo_mes_cabeca" => "Custo da fazenda por cabeça por mês",
        _ => campo,
    };

    private static string Valor(RegistroAlterado registro, string campo, JsonElement valor, DateOnly hoje)
    {
        if (valor.ValueKind == JsonValueKind.Null)
            return campo switch
            {
                "ate_mes" => "continua", "lote" => "nenhum (da fazenda)", "engorda" => "nenhuma", "estrutura" => "nenhuma", "obra" => "nenhuma", "comprador" => "não informado", "laudo" => "a tabela",
                "produto_tipo" => "nenhum", "meio" or "equipamento" or "combustivel" => "não dito",
                "meta_recria_arrobas" => "sem recria", "ganho_recria_kg_dia" or "ganho_engorda_kg_dia" => "o das pesagens", "suplemento" => "não informado",
                "custo_mes_cabeca" => "o dos custos fixos", "kg_saco" => "em kg", "vence_em" => "sem validade", _ => "—",
            };
        return campo switch
        {
            "tipo" => ValoresBanco.DoBanco<TipoSuplemento>(valor.GetString()!).Nome(),
            "categoria" when registro == RegistroAlterado.Despesa => ValoresBanco.DoBanco<CategoriaDespesa>(valor.GetString()!).Nome(),
            "categoria" => ValoresBanco.DoBanco<CategoriaCusto>(valor.GetString()!).Nome(),
            "fase" => ValoresBanco.DoBanco<FaseProtocolo>(valor.GetString()!).Nome(),
            "motivo" => ValoresBanco.DoBanco<MotivoSaida>(valor.GetString()!).Nome(),
            "kg" or "kg_saco" => Numeros.Kg(valor.GetDecimal()),
            "litros" => RotulosLeite.Litros(valor.GetDecimal()),
            "animais" => Numeros.Inteiro(valor.GetInt32()),
            "valor" => Numeros.Reais(valor.GetDecimal()),
            "data" or "vence_em" => Datas.PorExtenso(Data(valor), hoje),
            "mes" or "ate_mes" => Mes(Data(valor), hoje),
            "todo_mes" => valor.ValueKind == JsonValueKind.True ? "sim" : "não",
            "semanas" => Semanas(valor),
            "classe" => ValoresBanco.DoBanco<ClasseIngrediente>(valor.GetString()!).Nome(),
            "nao_usual" => valor.ValueKind == JsonValueKind.True ? "sim" : "não",
            "ms_pct" or "pb_pct" or "ndt_pct" or "fdn_pct" or "ee_pct" => ServicoDieta.Pct(valor.GetDecimal()),
            "produto_tipo" => ValoresBanco.DoBanco<TipoSuplemento>(valor.GetString()!).Nome(),
            "meio" => ValoresBanco.DoBanco<MeioDaViagem>(valor.GetString()!).Nome(),
            "combustivel" => ValoresBanco.DoBanco<Combustivel>(valor.GetString()!).Nome(),
            "km" => $"{Numeros.UmaCasa(valor.GetDecimal())} km",
            "so_ida" => valor.ValueKind == JsonValueKind.True ? "sim" : "não",
            "consumo_km_l" => $"{Numeros.UmaCasa(valor.GetDecimal())} km",
            "preco_litro" or "desgaste_km" or "pedagio" or "alimentacao" => Numeros.Reais(valor.GetDecimal()),
            "valor_compra" or "suplemento" or "custo_mes_cabeca" => Numeros.Reais(valor.GetDecimal()),
            "animais_compra" => Numeros.Inteiro(valor.GetInt32()),
            "peso_entrada_kg" or "ganho_recria_kg_dia" or "ganho_engorda_kg_dia" => Numeros.Kg(valor.GetDecimal()),
            "data_entrada" => Datas.PorExtenso(Data(valor), hoje),
            "meta_recria_arrobas" or "meta_venda_arrobas" => $"{Numeros.UmaCasa(valor.GetDecimal())} arrobas",
            _ => valor.ValueKind == JsonValueKind.String ? valor.GetString()!.Trim() : valor.ToString(),
        };
    }

    private static DateOnly Data(JsonElement valor) => DateOnly.ParseExact(valor.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Mes(DateOnly data, DateOnly hoje) => Datas.MesPorExtenso(data.Year, data.Month, hoje.Year);

    /// <summary>"1ª 0,3% · 2ª 0,6% · 3ª 1% a 1,5%".</summary>
    private static string Semanas(JsonElement valor) => valor.ValueKind != JsonValueKind.Array ? "—" : string.Join(" · ",
        valor.EnumerateArray().Select(s => $"{s.GetProperty("semana").GetInt32()}ª " +
            ServicoProtocolo.Faixa(s.GetProperty("pct_min").GetDecimal(), s.GetProperty("pct_max").GetDecimal(),
                p => $"{p.ToString("0.0#", Numeros.PtBr)}%")));
}
