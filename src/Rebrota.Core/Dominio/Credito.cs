namespace Rebrota.Core.Dominio;

/// <summary>
/// Quem pede o crédito rural, do jeito que o banco enquadra: agricultor familiar (Pronaf, com o CAF), médio produtor
/// (Pronamp) ou os demais (crédito rural comum do banco). No arquivo de frases, em minúsculas.
/// </summary>
public enum PerfilCredito { Familiar, Medio, Demais }

/// <summary>Para que o produtor quer o dinheiro. No arquivo de frases, em minúsculas.</summary>
public enum ObjetivoCredito
{
    /// <summary>Despesas do ano: ração, sal, vacina, remédio, mão de obra, garrote para recria e engorda.</summary>
    Custeio,
    /// <summary>Matrizes, reprodutores, cerca, curral, galpão, máquinas.</summary>
    Investir,
    /// <summary>Poço, cisterna, barragem, aguada, bebedouro, irrigação.</summary>
    Agua,
    /// <summary>Formar ou recuperar pasto, palma, capineira, correção do solo.</summary>
    Pasto,
    /// <summary>Energia solar, ordenha e resfriamento do leite, balança, programas de gestão, genética.</summary>
    Tecnologia,
}

/// <summary>Os grupos da lista de documentos, na ordem em que o produtor costuma juntar.</summary>
public enum GrupoDocumento { Pessoais, Terra, Ambiental, Producao, Projeto }

/// <param name="Quando">Em que caso o banco pede ("Se for casado"); nulo quando é sempre.</param>
/// <param name="OndeTirar">Onde o produtor consegue o documento (na Bahia).</param>
public sealed record DocumentoCredito(string Chave, GrupoDocumento Grupo, string Nome, string? Quando, string ParaQue, string OndeTirar);

/// <summary>Os documentos de um grupo, já com o título do grupo.</summary>
public sealed record GrupoDeDocumentos(GrupoDocumento Grupo, string Titulo, IReadOnlyList<DocumentoCredito> Documentos);

/// <summary>Uma linha de crédito rural do Banco do Brasil, com os documentos que ela pede além dos de todas.</summary>
/// <param name="Apelido">O que a linha é, em poucas palavras ("Custeio da agricultura familiar").</param>
/// <param name="NaFazenda">Um exemplo com gado, pasto e água, do jeito da fazenda do sertão.</param>
/// <param name="Pagamento">Como se paga, sem juros nem limite (mudam a cada Plano Safra).</param>
public sealed record LinhaCredito(
    string Chave,
    string Nome,
    string Apelido,
    string ParaQuem,
    IReadOnlyList<string> Financia,
    string NaFazenda,
    string Pagamento,
    string ComoPedir,
    IReadOnlySet<PerfilCredito> Perfis,
    IReadOnlySet<ObjetivoCredito> Objetivos,
    IReadOnlyList<DocumentoCredito> DocumentosAMais);

/// <summary>
/// O guia pronto para a tela: os documentos que toda linha pede (em grupos), as linhas que combinam com o perfil e o
/// objetivo escolhidos e os documentos a mais dessas linhas, sem repetir.
/// </summary>
public sealed record GuiaCredito(
    PerfilCredito? Perfil,
    ObjetivoCredito? Objetivo,
    IReadOnlyList<GrupoDeDocumentos> DocumentosDeTodas,
    IReadOnlyList<LinhaCredito> Linhas,
    IReadOnlyList<DocumentoCredito> DocumentosAMais);

/// <summary>O que o produtor marcou num documento. No banco, em minúsculas com sublinhado (<c>nao_preciso</c>).</summary>
public enum SituacaoDocumento { Tenho, NaoPreciso }

/// <param name="Em">O dia da marca (na Bahia).</param>
public sealed record MarcaDocumento(SituacaoDocumento Situacao, DateOnly Em);

/// <summary>Um documento na lista do produtor.</summary>
/// <param name="PodeNaoPrecisar">Só o documento que vale em um caso ("Se for casado") aceita "Não preciso".</param>
/// <param name="ConferirValidade">"Já tenho" marcado há mais de um ano: pode ter vencido.</param>
public sealed record EstadoDocumento(MarcaDocumento? Marca, bool PodeNaoPrecisar, bool ConferirValidade)
{
    public bool Tenho => Marca?.Situacao == SituacaoDocumento.Tenho;
    public bool NaoPreciso => Marca?.Situacao == SituacaoDocumento.NaoPreciso;
}

/// <summary>A lista conferida: quantos o produtor já tem dos que valem para ele (os da tela, menos os "Não preciso").</summary>
public sealed record ListaDeDocumentos(int Tenho, int Total, IReadOnlyDictionary<string, EstadoDocumento> Estados)
{
    public bool Completa => Total > 0 && Tenho == Total;
    public EstadoDocumento Estado(string chave) => Estados[chave];

    /// <summary>A conta de um pedaço da lista (um grupo), do mesmo jeito que a lista inteira: o "Não preciso" fica de fora.</summary>
    public ContagemDocumentos Contar(IEnumerable<DocumentoCredito> documentos)
    {
        var valem = documentos.Select(d => Estado(d.Chave)).Where(e => !e.NaoPreciso).ToList();
        return new(valem.Count(e => e.Tenho), valem.Count);
    }
}

/// <summary>Quantos documentos de um grupo o produtor já tem, dos que valem para ele.</summary>
/// <param name="Pronto">Nada falta no grupo (também quando todos são "Não preciso"): na tela, o grupo começa fechado.</param>
public sealed record ContagemDocumentos(int Tenho, int Total)
{
    public bool Pronto => Tenho == Total;
}
