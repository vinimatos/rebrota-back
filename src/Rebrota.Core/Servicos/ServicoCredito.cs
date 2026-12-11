using Rebrota.Core.Dominio;

namespace Rebrota.Core.Servicos;

/// <summary>
/// Guia do crédito rural (Banco do Brasil), sem banco e sem tela. O conteúdo (documentos, linhas, passos) mora em
/// <c>Textos/frases.pt-BR.json</c> (<c>credito</c>), para ser revisado a cada Plano Safra sem mexer no código; aqui
/// ele é conferido uma vez (toda chave citada existe, todo perfil e objetivo é conhecido) e filtrado pelo que o
/// produtor escolheu. Juros e limites ficam de fora de propósito: mudam todo ano e quem confirma é o banco.
/// </summary>
public sealed class ServicoCredito
{
    private readonly FrasesCredito textos;
    private readonly IReadOnlyList<DocumentoCredito> documentos;
    private readonly IReadOnlyList<LinhaCredito> linhas;

    public ServicoCredito(Frases frases)
    {
        textos = frases.Credito;
        documentos = [.. textos.Documentos.Select(d => new DocumentoCredito(
            d.Chave, Ler<GrupoDocumento>(d.Grupo, $"grupo do documento {d.Chave}"), d.Nome,
            string.IsNullOrWhiteSpace(d.Quando) ? null : d.Quando, d.ParaQue, d.OndeTirar))];
        var porChave = documentos.ToDictionary(d => d.Chave, StringComparer.Ordinal);
        var deTodas = textos.Documentos.Where(d => d.DeTodas).Select(d => d.Chave).ToHashSet(StringComparer.Ordinal);

        linhas = [.. textos.Linhas.Select(l => new LinhaCredito(
            l.Chave, l.Nome, l.Apelido, l.ParaQuem, l.Financia, l.NaFazenda, l.Pagamento, l.ComoPedir,
            l.Perfis.Select(p => Ler<PerfilCredito>(p, $"perfil da linha {l.Chave}")).ToHashSet(),
            l.Objetivos.Select(o => Ler<ObjetivoCredito>(o, $"objetivo da linha {l.Chave}")).ToHashSet(),
            [.. l.Documentos.Select(c => porChave.TryGetValue(c, out var d) && !deTodas.Contains(c) ? d
                : throw new InvalidOperationException($"A linha {l.Chave} cita o documento \"{c}\", que não existe ou já é de todas."))]))];
    }

    /// <summary>O perfil escrito no endereço (<c>?perfil=familiar</c>); nulo quando vazio ou desconhecido.</summary>
    public static PerfilCredito? LerPerfil(string? valor) => PorNome<PerfilCredito>(valor);

    /// <summary>O objetivo escrito no endereço (<c>?objetivo=agua</c>); nulo quando vazio ou desconhecido.</summary>
    public static ObjetivoCredito? LerObjetivo(string? valor) => PorNome<ObjetivoCredito>(valor);

    /// <summary>Só pelo nome: número ("1") não vale, para o endereço e o arquivo de frases não dependerem da ordem do enum.</summary>
    private static T? PorNome<T>(string? valor) where T : struct, Enum =>
        Enum.GetValues<T>().Select(v => (T?)v).FirstOrDefault(v => string.Equals(v.ToString(), valor, StringComparison.OrdinalIgnoreCase));

    /// <summary>Todas as linhas, na ordem do arquivo de frases.</summary>
    public IReadOnlyList<LinhaCredito> Linhas => linhas;

    /// <summary>
    /// O guia para quem escolheu (ou não) perfil e objetivo: sem escolha, todas as linhas. Os documentos a mais são os
    /// das linhas mostradas, cada um uma vez, na ordem da lista de documentos.
    /// </summary>
    public GuiaCredito Montar(PerfilCredito? perfil, ObjetivoCredito? objetivo)
    {
        var mostradas = linhas
            .Where(l => perfil is not { } p || l.Perfis.Contains(p))
            .Where(l => objetivo is not { } o || l.Objetivos.Contains(o))
            .ToList();
        var aMais = mostradas.SelectMany(l => l.DocumentosAMais).Select(d => d.Chave).ToHashSet(StringComparer.Ordinal);
        var deTodas = textos.Documentos.Where(d => d.DeTodas).Select(d => d.Chave).ToHashSet(StringComparer.Ordinal);

        var grupos = documentos.Where(d => deTodas.Contains(d.Chave)).GroupBy(d => d.Grupo).OrderBy(g => g.Key)
            .Select(g => new GrupoDeDocumentos(g.Key, TituloDoGrupo(g.Key), [.. g]))
            .ToList();
        return new(perfil, objetivo, grupos, mostradas, [.. documentos.Where(d => aMais.Contains(d.Chave))]);
    }

    /// <summary>"Já tenho" marcado há mais de tantos dias pede para conferir a validade (CCIR, certidões e ficha do rebanho são do ano).</summary>
    public const int DiasParaConferir = 365;

    /// <summary>O documento pela chave (a do formulário); nulo para o que não está na lista.</summary>
    public DocumentoCredito? Documento(string? chave) => documentos.FirstOrDefault(d => d.Chave == chave);

    /// <summary>"Não preciso" só vale para o documento de um caso (casado, terra de outro, posseiro, CAF...).</summary>
    public static bool PodeNaoPrecisar(DocumentoCredito documento) => documento.Quando is not null;

    /// <summary>
    /// Confere as marcas da fazenda contra os documentos da tela (lista básica e os a mais das linhas mostradas). O total
    /// deixa de fora o "Não preciso"; marca de documento que saiu do arquivo de frases é ignorada.
    /// </summary>
    public static ListaDeDocumentos Conferir(GuiaCredito guia, IReadOnlyDictionary<string, MarcaDocumento> marcas, DateOnly hoje)
    {
        var naTela = guia.DocumentosDeTodas.SelectMany(g => g.Documentos).Concat(guia.DocumentosAMais).ToList();
        var estados = naTela.ToDictionary(d => d.Chave, d =>
        {
            var marca = marcas.GetValueOrDefault(d.Chave);
            if (marca is { Situacao: SituacaoDocumento.NaoPreciso } && !PodeNaoPrecisar(d)) marca = null;
            return new EstadoDocumento(marca, PodeNaoPrecisar(d),
                marca is { Situacao: SituacaoDocumento.Tenho } m && hoje.DayNumber - m.Em.DayNumber > DiasParaConferir);
        }, StringComparer.Ordinal);
        var valem = estados.Values.Where(e => !e.NaoPreciso).ToList();
        return new(valem.Count(e => e.Tenho), valem.Count, estados);
    }

    public string TituloDoGrupo(GrupoDocumento grupo) =>
        textos.Grupos.TryGetValue(grupo.ToString().ToLowerInvariant(), out var titulo) ? titulo
            : throw new InvalidOperationException($"Falta o título do grupo de documentos {grupo} no arquivo de frases.");

    private static T Ler<T>(string valor, string onde) where T : struct, Enum =>
        PorNome<T>(valor) ?? throw new InvalidOperationException($"Valor \"{valor}\" desconhecido no {onde} (arquivo de frases, crédito).");
}
