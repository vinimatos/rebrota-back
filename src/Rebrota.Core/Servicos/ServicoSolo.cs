using Rebrota.Core.Dominio;
using static Rebrota.Core.Servicos.Frases;

namespace Rebrota.Core.Servicos;

/// <summary>As respostas do formulário do solo, como a tela manda: o valor do banco ("barro"), "sim", "nao" ou "nao_sei".</summary>
public sealed record SoloDigitado(string? Terra, string? Pedra, string? Rasa, string? Empoca, string? PartesDiferentes, string? Capim, string? CapimOutro);

/// <summary>Os campos do laudo, como digitados.</summary>
public sealed record ExameDigitado(string? Laboratorio, string? Areia, string? Argila, string? TexturaUnidade, string? Ph, string? PhMedidoEm,
    string? Fosforo, string? Potassio, string? PotassioUnidade, string? Aluminio, string? AluminioUnidade, string? SaturacaoBases, string? Observacao);

/// <summary>Um número do laudo pronto para a tela: o nome e o valor com a unidade do laudo.</summary>
public sealed record LinhaDoExame(string Nome, string Valor);

/// <summary>
/// O solo de cada pasto e o exame de solo, sem banco e sem tela (docs/estudo-solo-e-manejo.md). O produtor responde o que
/// vê (areia ou barro, pedra, terra rasa, água empoçada, o capim), sempre com "não sei"; o exame é convite, não
/// obrigação. O app guarda e mostra: não receita calcário nem adubo, e nenhuma conta usa estas respostas ainda (só a
/// orientação de capim: <see cref="ServicoCapimPorTerra"/>).
/// </summary>
public sealed class ServicoSolo(Frases frases)
{
    public const string Sim = "sim";
    public const string Nao = "nao";
    public const string NaoSei = "nao_sei";
    public const int TamanhoCapimOutro = 40;
    public const int TamanhoLaboratorio = 80;
    public const int TamanhoObservacao = 500;
    /// <summary>O laudo mais antigo que o app aceita: serve para pegar o ano digitado errado.</summary>
    public static readonly DateOnly ExameMaisAntigo = new(1980, 1, 1);

    private FrasesSolo Textos => frases.Solo;

    /// <summary>
    /// Lê as respostas; <paramref name="erros"/> por campo. "Não sei" é resposta (fica nulo); o formulário em branco não.
    /// </summary>
    public RespostasDoSolo Ler(SoloDigitado d, IDictionary<string, string> erros)
    {
        if (new[] { d.Terra, d.Pedra, d.Rasa, d.Empoca, d.PartesDiferentes, d.Capim }.All(string.IsNullOrWhiteSpace))
            erros["Terra"] = Textos.ErroNenhuma;
        var capim = Opcao<CapimDoPasto>(d.Capim, "Capim", erros);
        string? outro = null;
        if (capim == CapimDoPasto.Outro)
        {
            outro = string.IsNullOrWhiteSpace(d.CapimOutro) ? null : d.CapimOutro.Trim();
            if (outro?.Length > TamanhoCapimOutro) erros["CapimOutro"] = Textos.ErroCapimOutro;
        }
        return new(Opcao<TipoDeTerra>(d.Terra, "Terra", erros), Opcao<QuantaPedra>(d.Pedra, "Pedra", erros), SimOuNao(d.Rasa, "Rasa", erros),
            SimOuNao(d.Empoca, "Empoca", erros), SimOuNao(d.PartesDiferentes, "PartesDiferentes", erros), capim, outro);
    }

    /// <summary>As respostas de volta para o formulário: a que ficou em branco volta como "não sei".</summary>
    public static SoloDigitado ParaOFormulario(RespostasDoSolo r) => new(r.Terra?.Banco() ?? NaoSei, r.Pedra?.Banco() ?? NaoSei, Texto(r.Rasa),
        Texto(r.Empoca), Texto(r.PartesDiferentes), r.Capim?.Banco() ?? NaoSei, r.CapimOutro);

    /// <summary>A terra numa linha ("Barro, com muita pedra, rasa, empoça água"); sem nada sabido, diz que ninguém sabe.</summary>
    public string Resumo(RespostasDoSolo r)
    {
        string?[] partes =
        [
            r.Terra switch
            {
                TipoDeTerra.Areia => Textos.ResumoAreia,
                TipoDeTerra.Misturada => Textos.ResumoMisturada,
                TipoDeTerra.Barro => Textos.ResumoBarro,
                _ => null,
            },
            r.Pedra switch
            {
                QuantaPedra.QuaseNada => Textos.ResumoQuaseNada,
                QuantaPedra.UmPouco => Textos.ResumoUmPouco,
                QuantaPedra.Muita => Textos.ResumoMuita,
                _ => null,
            },
            r.Rasa switch { true => Textos.ResumoRasa, false => Textos.ResumoFunda, _ => null },
            r.Empoca switch { true => Textos.ResumoEmpoca, false => Textos.ResumoNaoEmpoca, _ => null },
        ];
        var texto = string.Join(", ", partes.Where(p => p is not null));
        return texto.Length == 0 ? Textos.ResumoNaoSabe : char.ToUpper(texto[0], Numeros.PtBr) + texto[1..];
    }

    /// <summary>O que vem depois do resumo: as partes diferentes, o capim e quem respondeu.</summary>
    public IReadOnlyList<string> Detalhes(SoloDoPasto solo, DateOnly hoje)
    {
        var linhas = new List<string>();
        if (solo.Respostas.PartesDiferentes == true) linhas.Add(Textos.PartesDiferentesFrase);
        if (NomeDoCapim(solo.Respostas) is { } capim) linhas.Add(Preencher(Textos.CapimFrase, ("capim", capim)));
        linhas.Add(Preencher(Textos.QuemRespondeu, ("quem", solo.Quem), ("data", Datas.PorExtenso(solo.Em, hoje))));
        return linhas;
    }

    /// <summary>"3 de 8 pastos com a terra respondida.", ou que todos estão.</summary>
    public string Andamento(int respondidos, int total) => respondidos >= total && total > 0
        ? Textos.TodosRespondidos
        : Preencher(Textos.Andamento, ("feitos", Numeros.Inteiro(respondidos)), ("total", Numeros.Inteiro(total)));

    private string? NomeDoCapim(RespostasDoSolo r) => r.Capim switch
    {
        CapimDoPasto.Buffel => Textos.CapimBuffel,
        CapimDoPasto.Corrente => Textos.CapimCorrente,
        CapimDoPasto.Andropogon => Textos.CapimAndropogon,
        CapimDoPasto.Braquiaria => Textos.CapimBraquiaria,
        CapimDoPasto.Humidicola => Textos.CapimHumidicola,
        CapimDoPasto.Panicum => Textos.CapimPanicum,
        CapimDoPasto.Nativo => Textos.CapimNativo,
        CapimDoPasto.Outro => r.CapimOutro ?? Textos.CapimOutro,
        _ => null,
    };

    /// <summary>
    /// Lê o laudo; <paramref name="erros"/> por campo. O número que muda de unidade de um laboratório para outro só vale com
    /// a unidade escolhida. Precisa do arquivo ou de pelo menos um número.
    /// </summary>
    public NumerosDoExame LerExame(ExameDigitado d, DateOnly? data, bool temArquivo, DateOnly hoje, IDictionary<string, string> erros)
    {
        if (data is null) erros["Data"] = Textos.ErroData;
        else if (data > hoje) erros["Data"] = Textos.ErroDataFutura;
        else if (data < ExameMaisAntigo) erros["Data"] = Textos.ErroDataAntiga;
        if (d.Laboratorio?.Trim().Length > TamanhoLaboratorio) erros["Laboratorio"] = Textos.ErroLaboratorio;
        if (d.Observacao?.Trim().Length > TamanhoObservacao) erros["Observacao"] = Textos.ErroObservacao;

        var unidade = Opcao<UnidadeDaTextura>(d.TexturaUnidade, "TexturaUnidade", erros);
        var cheio = unidade == UnidadeDaTextura.PorCento ? 100m : 1000m;
        var areia = Numero(d.Areia, "Areia", 1, 0, cheio, erros);
        var argila = Numero(d.Argila, "Argila", 1, 0, cheio, erros);
        if (areia + argila > cheio) erros["Argila"] = Textos.ErroSomaTextura;
        var ph = Numero(d.Ph, "Ph", 2, 3, 11, erros, Textos.ErroPh);
        var potassio = Numero(d.Potassio, "Potassio", 2, 0, 9999, erros);
        var aluminio = Numero(d.Aluminio, "Aluminio", 2, 0, 9999, erros);
        var numeros = new NumerosDoExame(areia, argila, SeTem(areia ?? argila, unidade, "TexturaUnidade", erros),
            ph, SeTem(ph, Opcao<MeioDoPh>(d.PhMedidoEm, "PhMedidoEm", erros), "PhMedidoEm", erros),
            Numero(d.Fosforo, "Fosforo", 2, 0, 9999, erros),
            potassio, SeTem(potassio, Opcao<UnidadeDoLaudo>(d.PotassioUnidade, "PotassioUnidade", erros), "PotassioUnidade", erros),
            aluminio, SeTem(aluminio, Opcao<UnidadeDoLaudo>(d.AluminioUnidade, "AluminioUnidade", erros), "AluminioUnidade", erros),
            Numero(d.SaturacaoBases, "SaturacaoBases", 1, 0, 100, erros, Textos.ErroSaturacao));
        // O alumínio não sai em mg/dm³ em laudo nenhum: a unidade foi escolhida errado
        if (numeros.AluminioUnidade == UnidadeDoLaudo.MgPorLitro) erros["AluminioUnidade"] = Textos.ErroUnidade;
        if (!temArquivo && !numeros.Algum && erros.Count == 0) erros["Arquivo"] = Textos.ErroSemLaudo;
        return numeros;
    }

    /// <summary>Os números do laudo para a tela, na ordem do formulário, só os informados. Sem dizer se é bom ou ruim.</summary>
    public IReadOnlyList<LinhaDoExame> Linhas(NumerosDoExame n)
    {
        var linhas = new List<LinhaDoExame>();
        void Linha(string nome, decimal? valor, string unidade)
        {
            if (valor is { } v) linhas.Add(new(nome, $"{v.ToString("#,##0.##", Numeros.PtBr)} {unidade}".TrimEnd()));
        }
        var textura = n.TexturaUnidade == UnidadeDaTextura.PorCento ? Textos.UnidadePorCento : Textos.UnidadeGPorKg;
        Linha(Textos.Areia, n.Areia, textura);
        Linha(Textos.Argila, n.Argila, textura);
        Linha(Textos.Ph, n.Ph, n.PhMedidoEm == MeioDoPh.Cloreto ? Textos.PhNoCloreto : Textos.PhNaAgua);
        Linha(Textos.Fosforo, n.Fosforo, Textos.UnidadeMgPorDm3);
        Linha(Textos.Potassio, n.Potassio, Unidade(n.PotassioUnidade));
        Linha(Textos.Aluminio, n.Aluminio, Unidade(n.AluminioUnidade));
        Linha(Textos.SaturacaoBases, n.SaturacaoBases, Textos.UnidadePorCento);
        return linhas;
    }

    private string Unidade(UnidadeDoLaudo? unidade) => unidade switch
    {
        UnidadeDoLaudo.MgPorLitro => Textos.UnidadeMgPorDm3,
        UnidadeDoLaudo.CmolcPorLitro => Textos.UnidadeCmolcPorDm3,
        UnidadeDoLaudo.MmolcPorLitro => Textos.UnidadeMmolcPorDm3,
        _ => "",
    };

    private T? Opcao<T>(string? valor, string campo, IDictionary<string, string> erros) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(valor) || valor == NaoSei) return null;
        if (ValoresBanco.TentarDoBanco(valor, out T lido)) return lido;
        erros.TryAdd(campo, Textos.ErroOpcao);
        return null;
    }

    private bool? SimOuNao(string? valor, string campo, IDictionary<string, string> erros)
    {
        if (valor is Sim or Nao) return valor == Sim;
        if (!string.IsNullOrWhiteSpace(valor) && valor != NaoSei) erros.TryAdd(campo, Textos.ErroOpcao);
        return null;
    }

    private decimal? Numero(string? texto, string campo, int casas, decimal minimo, decimal maximo, IDictionary<string, string> erros, string? mensagem = null)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        if (Numeros.Ler(texto) is { } lido && Math.Round(lido, casas, MidpointRounding.AwayFromZero) is var n && n >= minimo && n <= maximo) return n;
        erros[campo] = mensagem ?? Textos.ErroNumero;
        return null;
    }

    /// <summary>A unidade só quando tem o número; o número sem a unidade é erro no campo dela.</summary>
    private T? SeTem<T>(decimal? numero, T? unidade, string campo, IDictionary<string, string> erros) where T : struct, Enum
    {
        if (numero is null) return null;
        if (unidade is null) erros.TryAdd(campo, Textos.ErroUnidade);
        return unidade;
    }

    private static string Texto(bool? resposta) => resposta switch { true => Sim, false => Nao, _ => NaoSei };
}
