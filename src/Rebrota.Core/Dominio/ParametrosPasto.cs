namespace Rebrota.Core.Dominio;

/// <summary>Os grupos dos parâmetros do pasto e do rebanho, na ordem da tela da área técnica.</summary>
public enum GrupoParametroPasto { Consumo, Uso, Gestacao, Estimativa }

/// <summary>
/// Um número das contas do pasto e do rebanho (o ajuste de lotação, as reservas e os nascimentos esperados): a unidade, a
/// faixa aceita, o padrão, a fonte (nula: a preencher pelo responsável) e se é provisório (ainda não validado).
/// </summary>
public sealed record ParametroPasto(string Chave, GrupoParametroPasto Grupo, string Nome, string Unidade, decimal Padrao, decimal Minimo,
    decimal Maximo, string? Fonte, bool Provisorio, int Ordem);

/// <summary>Uma mudança de um parâmetro do pasto, como foi gravada na área técnica (nada se edita: cada mudança é uma linha).</summary>
public sealed record ValorParametroPasto(long Id, string Chave, decimal Valor, string? Motivo, string Usuario, DateTimeOffset Em, string? Fonte = null,
    bool Provisorio = true);

/// <summary>
/// O catálogo dos parâmetros do pasto. É a mesma lista que as migrations 0085, 0092 a 0095 e 0104 gravam em <c>parametro_pasto</c> (o banco confere
/// a faixa ao gravar); um teste com o banco confere que as duas batem.
/// <list type="bullet">
/// <item>Consumo do dia em % do peso vivo, por categoria (a espécie sai da categoria): gado 2,7%, cabras e ovelhas 4,8%, com a
/// fonte da Embrapa (<see cref="ConsumoPadrao"/>); misto e outros 2,7%, a taxa da unidade animal, ainda provisório.</item>
/// <item>Fator de uso do capim, por tipo de área: pasto 45%, piquete 50% e caatinga 60%, com a fonte (<see cref="UsoPadrao"/>).</item>
/// <item>Gestação por espécie: a do gado, 288 dias com a fonte da Embrapa (<c>ServicoReproducao.Gestacao</c>, migration
/// 0094); cabras e ovelhas, 150 dias, também da Embrapa (migration 0095).</item>
/// <item>Margem da faixa da estimativa: 25% para mais e para menos.</item>
/// <item>Capim pela altura (migration 0104): 111 kg de capim seco por hectare a cada centímetro, a partir de 177 kg, da
/// Embrapa Cerrados (braquiária), provisórios (<see cref="Servicos.ServicoCapimPelaAltura"/>).</item>
/// </list>
/// A unidade animal (450 kg) continua em <see cref="ConfiguracaoGado.KgPorUa"/> e a matéria seca da palma, da silagem e do
/// feno, no catálogo dos alimentos (<c>ingrediente_catalogo</c>): já eram configuráveis e não se repetem aqui.
/// </summary>
public static class CatalogoParametrosPasto
{
    /// <summary>As categorias com consumo próprio, na ordem da tela (todas as do lote).</summary>
    public static IReadOnlyList<CategoriaLote> Categorias { get; } = Enum.GetValues<CategoriaLote>();

    /// <summary>Os tipos de área que têm capim para o gado (a represa fica de fora).</summary>
    public static IReadOnlyList<TipoArea> TiposComCapim { get; } = [TipoArea.Pasto, TipoArea.Piquete, TipoArea.Caatinga];

    /// <summary>As espécies com gestação própria.</summary>
    public static IReadOnlyList<Especie> EspeciesComGestacao { get; } = [Especie.Bovino, Especie.Caprino, Especie.Ovino];

    public const string ChaveMargem = "margem_estimativa_pct";
    /// <summary>Capim pela altura (migration 0104): kg de capim seco por hectare a cada centímetro e na altura zero.</summary>
    public const string ChaveCapimPorCm = "capim_altura_kg_ha_cm";
    public const string ChaveCapimBase = "capim_altura_kg_ha_base";
    public const string FonteCapimPorCm = "Embrapa Cerrados (Boletim de Pesquisa 191, Barioni et al., 2007, Tabela 2): altura = 0,009 x massa - 1,59 (R² 0,71), braquiária. Embrapa Semiárido (Documentos 313, 2023): buffel com 10 a 15 cm tem 1.000 a 1.500 kg/ha.";
    public const string FonteCapimBase = "Embrapa Cerrados (Boletim de Pesquisa 191, Barioni et al., 2007, Tabela 2): altura = 0,009 x massa - 1,59 (R² 0,71), braquiária cortada rente ao chão.";

    public static string ChaveConsumo(CategoriaLote categoria) => $"consumo_pct_pv_{categoria.Banco()}";
    public static string ChaveUso(TipoArea tipo) => $"fator_uso_{tipo.Banco()}";
    public static string ChaveGestacao(Especie especie) => $"gestacao_{especie.Banco()}";

    public static IReadOnlyList<ParametroPasto> Todos { get; } =
    [
        .. Categorias.Select((c, i) => new ParametroPasto(ChaveConsumo(c), GrupoParametroPasto.Consumo,
            $"Consumo do dia: {c.Nome().ToLowerInvariant()}", "% do peso vivo", ConsumoPadrao(c).Valor, 0.5m, 6m, ConsumoPadrao(c).Fonte,
            c.Especie() is not (Especie.Bovino or Especie.Caprino or Especie.Ovino), 10 + i)),
        .. TiposComCapim.Select((t, i) => new ParametroPasto(ChaveUso(t), GrupoParametroPasto.Uso,
            $"Fator de uso do capim: {(t switch { TipoArea.Pasto => "pasto", TipoArea.Piquete => "piquete", _ => "caatinga" })}", "% do capim",
            UsoPadrao(t).Valor, 5m, 100m, UsoPadrao(t).Fonte, false, 10 + i)),
        new(ChaveGestacao(Especie.Bovino), GrupoParametroPasto.Gestacao, "Gestação: gado", "dias", 288m, 250m, 320m, FonteGestacaoGado, false, 10),
        new(ChaveGestacao(Especie.Caprino), GrupoParametroPasto.Gestacao, "Gestação: cabras", "dias", 150m, 130m, 170m, FonteGestacaoMiudos, false, 20),
        new(ChaveGestacao(Especie.Ovino), GrupoParametroPasto.Gestacao, "Gestação: ovelhas", "dias", 150m, 130m, 170m, FonteGestacaoMiudos, false, 30),
        new(ChaveMargem, GrupoParametroPasto.Estimativa, "Margem da faixa da estimativa (para mais e para menos)", "%", 25m, 0m, 80m, null, true, 10),
        new(ChaveCapimPorCm, GrupoParametroPasto.Estimativa, "Capim pela altura: kg de capim seco por hectare a cada centímetro", "kg/ha por cm",
            111m, 30m, 300m, FonteCapimPorCm, true, 20),
        new(ChaveCapimBase, GrupoParametroPasto.Estimativa, "Capim pela altura: kg de capim seco por hectare na altura zero", "kg/ha",
            177m, 0m, 1500m, FonteCapimBase, true, 21),
    ];

    /// <summary>Fonte do consumo do gado (migration 0092): 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia.</summary>
    public const string FonteConsumoGado = "Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia. Embrapa Cerrados (Circular Técnica 46, 2020): de 2,5% a 3%.";
    public const string FonteGestacaoGado = "Embrapa Pecuária Sudeste (Alencar et al., Pesquisa Agropecuária Brasileira, 1995): 287,5 dias em 5.510 gestações de vacas Nelore e cruzadas Tabapuã x Gir. Embrapa Gado de Leite (Gado de leite: o produtor pergunta, a Embrapa responde, 2012): de 280 a 290 dias, mais longa nas zebuínas.";
    public const string FonteGestacaoMiudos = "Embrapa Semiárido (Manejo reprodutivo, em Produção de caprinos e ovinos no Semiárido, 2011): a prenhez da cabra dura de 145 a 151 dias e a da ovelha de 144 a 152. Embrapa Caprinos (Fonseca, Otimização da eficiência reprodutiva em caprinos e ovinos): considera 150 dias.";
    public const string FonteConsumoMisto = "Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): 1 unidade animal de 450 kg come cerca de 12 kg de matéria seca por dia. Lote sem a espécie: a taxa da unidade animal, provisória (cabras e ovelhas comem mais, 4,8%).";
    public const string FonteConsumoMiudos = "Embrapa Caprinos (Leite e Cavalcante, Nutrição de caprinos e ovinos em pastejo, 2005): os 12 kg de matéria seca por dia de 1 unidade animal servem a cerca de 250 kg de cabras ou ovelhas.";

    /// <summary>
    /// O consumo do dia de cada categoria, em % do peso vivo, com a fonte (migration 0092): gado 2,7% (12 kg de matéria seca
    /// por unidade animal de 450 kg), cabras e ovelhas 4,8% (os mesmos 12 kg para 250 kg de animais). Misto e outros não
    /// dizem a espécie: 2,7%, a taxa da unidade animal da mesma fonte (migration 0093), provisório porque cabras e ovelhas
    /// no lote comem mais que isso.
    /// </summary>
    public static (decimal Valor, string? Fonte) ConsumoPadrao(CategoriaLote categoria) => categoria.Especie() switch
    {
        Especie.Bovino => (2.7m, FonteConsumoGado),
        Especie.Caprino or Especie.Ovino => (4.8m, FonteConsumoMiudos),
        _ => (2.7m, FonteConsumoMisto),
    };

    /// <summary>
    /// Quanto do capim medido o gado aproveita, com a fonte (migration 0092): pasto 45% (extensivo) e piquete 50%
    /// (semi-intensivo), da Circular Técnica 46 da Embrapa Cerrados; caatinga 60%, a utilização máxima da Circular Técnica 34
    /// da Embrapa Caprinos.
    /// </summary>
    public static (decimal Valor, string Fonte) UsoPadrao(TipoArea tipo) => tipo switch
    {
        TipoArea.Pasto => (45m, "Embrapa Cerrados (Circular Técnica 46, Braga et al., 2020, Tabela 5): o gado aproveita 45% do capim no pasto extensivo."),
        TipoArea.Piquete => (50m, "Embrapa Cerrados (Circular Técnica 46, Braga et al., 2020, Tabela 5): o gado aproveita 50% do capim no pasto semi-intensivo."),
        _ => (60m, "Embrapa Caprinos (Circular Técnica 34, Silva, Araújo Filho e Sousa, 2007): usar no máximo 60% da forragem disponível da caatinga."),
    };

    public static ParametroPasto? Achar(string chave) => Todos.FirstOrDefault(p => p.Chave == chave);

    /// <summary>Nulo quando o valor serve; senão, a mensagem para o campo.</summary>
    public static string? ValidarValor(ParametroPasto parametro, decimal valor) =>
        valor < parametro.Minimo || valor > parametro.Maximo
            ? $"Use de {Numeros.UmaCasa(parametro.Minimo)} a {Numeros.UmaCasa(parametro.Maximo)} ({parametro.Unidade})."
            : null;
}

/// <summary>Os números que valem agora (o último valor gravado de cada parâmetro; nunca mudado: o padrão do catálogo).</summary>
public sealed class ParametrosPasto
{
    private readonly IReadOnlyDictionary<string, ValorParametroPasto> valores;

    private ParametrosPasto(IReadOnlyDictionary<string, ValorParametroPasto> valores) => this.valores = valores;

    /// <summary>Só os padrões do catálogo (sem banco: os testes e quem ainda não mudou nada).</summary>
    public static ParametrosPasto Padrao { get; } = new(new Dictionary<string, ValorParametroPasto>());

    /// <param name="historico">As mudanças, em qualquer ordem: vale a mais nova de cada chave.</param>
    public static ParametrosPasto Montar(IEnumerable<ValorParametroPasto> historico) =>
        new(historico.GroupBy(v => v.Chave).ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Em).ThenByDescending(v => v.Id).First()));

    public decimal Valor(string chave) =>
        valores.TryGetValue(chave, out var valor) ? valor.Valor
        : CatalogoParametrosPasto.Achar(chave)?.Padrao ?? throw new ArgumentException($"Parâmetro desconhecido: {chave}", nameof(chave));

    /// <summary>A fonte do valor em uso: a do último valor gravado ou, nunca mudado, a do catálogo (nula: a preencher).</summary>
    public string? Fonte(string chave) => valores.TryGetValue(chave, out var valor) ? valor.Fonte : CatalogoParametrosPasto.Achar(chave)?.Fonte;

    /// <summary>Se o valor em uso ainda é provisório (o do último valor gravado ou, nunca mudado, o do catálogo).</summary>
    public bool Provisorio(string chave) => valores.TryGetValue(chave, out var valor) ? valor.Provisorio : CatalogoParametrosPasto.Achar(chave)?.Provisorio ?? true;

    /// <summary>Se o valor em uso é o padrão do catálogo (nunca mudado).</summary>
    public bool NoPadrao(string chave) => !valores.ContainsKey(chave);

    /// <summary>Consumo do dia em fração do peso vivo (2,5% = 0,025).</summary>
    public decimal Consumo(CategoriaLote categoria) => Valor(CatalogoParametrosPasto.ChaveConsumo(categoria)) / 100m;

    /// <summary>Fração do capim que o gado pode comer sem acabar com o pasto (50% = 0,5). Represa: zero (não tem capim).</summary>
    public decimal FatorUso(TipoArea tipo) => tipo == TipoArea.Represa ? 0m : Valor(CatalogoParametrosPasto.ChaveUso(tipo)) / 100m;

    /// <summary>Dias de gestação da espécie (sem espécie: a do gado).</summary>
    public int Gestacao(Especie especie) =>
        (int)Valor(CatalogoParametrosPasto.ChaveGestacao(especie == Especie.NaoInformada ? Especie.Bovino : especie));

    /// <summary>Margem da faixa em fração (25% = 0,25).</summary>
    public decimal Margem => Valor(CatalogoParametrosPasto.ChaveMargem) / 100m;
}

public static class RotulosParametroPasto
{
    public static string Nome(this GrupoParametroPasto grupo) => grupo switch
    {
        GrupoParametroPasto.Consumo => "Consumo do dia",
        GrupoParametroPasto.Uso => "Fator de uso do capim",
        GrupoParametroPasto.Gestacao => "Gestação",
        _ => "Estimativa",
    };
}
