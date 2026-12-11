namespace Rebrota.Core.Dominio;

/// <summary>
/// Regras da divisão de área pelo produtor (seção "Divisao" do appsettings).
/// </summary>
public sealed class ConfiguracaoDivisao
{
    /// <summary>Menor parte aceita, em tarefas: pedaço muito pequeno dá leitura ruim no satélite (pixel de 10 m).</summary>
    public decimal TarefasMinimas { get; init; } = 3;

    /// <summary>
    /// Ligado, a divisão já sai aprovada (leitura liberada e pedido de processamento gravados na hora).
    /// Desligado, espera o administrador conferir o desenho na área técnica. A marcação é responsabilidade do
    /// produtor: o limite dele é o KML da fazenda, e a divisão nunca sai da área que ele já tem.
    /// </summary>
    public bool AprovacaoAutomatica { get; init; }
}

/// <summary>Um ponto marcado no mapa (graus, SIRGAS 2000).</summary>
public sealed record PontoDaLinha(double Lon, double Lat);

/// <summary>Uma das partes que a linha cortou, calculada pelo PostGIS.</summary>
public sealed record ParteDaArea(string GeoJson, decimal Tarefas);

/// <summary>
/// Como ficou o corte da área pela linha marcada. <see cref="LinhaCruzada"/>: a linha passa por cima dela mesma
/// (um nó). <see cref="SobreACerca"/>: um trecho corre em cima da cerca da área, sem atravessar.
/// </summary>
public enum ResultadoCorte { Ok, LinhaInvalida, NaoAtravessou, MaisDeDuasPartes, PartePequena, LinhaCruzada, SobreACerca }

/// <summary>O que o produtor confirmou: a linha, o nome de cada parte e em qual parte fica cada lote.</summary>
/// <param name="ParteDoLote">Lote → 1 (primeira parte, a maior) ou 2.</param>
/// <param name="Substitui">"Mudar a linha": a divisão desta área que vale hoje, desfeita na mesma transação.</param>
public sealed record PedidoDivisao(
    Guid FazendaId,
    Guid AreaId,
    IReadOnlyList<PontoDaLinha> Linha,
    string NomeA,
    string NomeB,
    IReadOnlyDictionary<Guid, int> ParteDoLote,
    Guid UsuarioId,
    DateOnly Data,
    Guid? Substitui = null);

/// <summary>Uma divisão gravada, como a área técnica e a linha do tempo mostram.</summary>
public sealed class DivisaoArea
{
    public Guid Id { get; init; }
    public Guid FazendaId { get; init; }
    public string FazendaNome { get; init; } = "";
    public Guid AreaOriginalId { get; init; }
    public string OriginalNome { get; init; } = "";
    public Guid AreaAId { get; init; }
    public string NomeA { get; init; } = "";
    public decimal TarefasA { get; init; }
    public Guid AreaBId { get; init; }
    public string NomeB { get; init; } = "";
    public decimal TarefasB { get; init; }
    public DateOnly Data { get; init; }
    public string UsuarioNome { get; init; } = "";
    public DateTimeOffset? AprovadaEm { get; init; }
    public string? AprovadaPorNome { get; init; }
    public bool AprovacaoAutomatica { get; init; }
    public long? ProcessamentoId { get; init; }
    public DateTimeOffset? DesfeitaEm { get; init; }
    /// <summary>O dia em que foi desfeita, no fuso da fazenda (linha do tempo).</summary>
    public DateOnly? DesfeitaData { get; init; }
    /// <summary>As duas partes ainda ativas: dá para desfazer ou mudar a linha (parte dividida de novo, não).</summary>
    public bool PartesAtivas { get; init; }

    public bool Aprovada => AprovadaEm is not null;
    public bool Desfeita => DesfeitaEm is not null;
    /// <summary>Vale hoje e pode ser desfeita ou refeita pelo produtor.</summary>
    public bool Editavel => !Desfeita && PartesAtivas;
}

/// <summary>
/// "Tirar cerca": se dá para juntar os dois pastos. <see cref="NaoEncostam"/>: não são vizinhos (mais de
/// <see cref="Servicos.ServicoDivisao.FolgaJuncaoMetros"/> entre eles, ou a junção dá dois pedaços).
/// </summary>
public enum ResultadoJuncao { Ok, Indisponivel, MesmaArea, NaoEncostam, TiposDiferentes, ReservaDiferente }

/// <summary>
/// Como fica o pasto junto, sem gravar: o desenho, a cerca que sai e o tamanho. <paramref name="Divisao"/>: os dois
/// são as partes de uma divisão que vale hoje (tirar a cerca desfaz a divisão, e a área volta a ser
/// <paramref name="NomeOriginal"/>).
/// </summary>
public sealed record PreviaJuncao(ResultadoJuncao Resultado, string? GeoJson = null, string? Cerca = null, decimal Tarefas = 0,
    Guid? Divisao = null, string? NomeOriginal = null, string? TipoA = null, string? TipoB = null);

/// <summary>
/// Uma cerca entre dois pastos vizinhos que pode sair ou mudar de lugar, para o produtor tocar nela no mapa: os dois
/// pastos (A antes de B pelo nome) e a linha da divisa (GeoJSON).
/// </summary>
public sealed record CercaEntrePastos(Guid AreaA, string NomeA, Guid AreaB, string NomeB, string GeoJson)
{
    /// <summary>O valor da escolha no formulário: os dois pastos, separados por vírgula.</summary>
    public string Par => $"{AreaA},{AreaB}";
}

/// <summary>O que o produtor confirmou ao tirar a cerca: os dois pastos e o nome do pasto junto.</summary>
public sealed record PedidoJuncao(Guid FazendaId, Guid AreaA, Guid AreaB, string Nome, Guid UsuarioId, DateOnly Data);

/// <summary>Uma junção gravada, para a linha do tempo e a área técnica.</summary>
public sealed class JuncaoArea
{
    public Guid Id { get; init; }
    public Guid FazendaId { get; init; }
    public Guid AreaAId { get; init; }
    public string NomeA { get; init; } = "";
    public Guid AreaBId { get; init; }
    public string NomeB { get; init; } = "";
    public Guid AreaNovaId { get; init; }
    public string NomeNova { get; init; } = "";
    public DateOnly Data { get; init; }
}

/// <summary>
/// "Mudar cerca de lugar": os dois pastos vizinhos, a cerca nova e o nome de cada pasto. <paramref name="NomeA"/> é
/// o do pasto que fica onde era <paramref name="AreaA"/> (com os lotes dele).
/// </summary>
public sealed record PedidoMudanca(Guid FazendaId, Guid AreaA, Guid AreaB, IReadOnlyList<PontoDaLinha> Linha, string NomeA, string NomeB,
    Guid UsuarioId, DateOnly Data);

/// <summary>
/// Como ficam os dois pastos com a cerca nova, sem gravar. <paramref name="Partes"/>: a de <c>AreaA</c> primeiro.
/// <paramref name="ErroJuncao"/>: os dois pastos não podem ter a cerca mudada (não são vizinhos, tipos diferentes...).
/// </summary>
public sealed record PreviaMudanca(ResultadoCorte Corte, IReadOnlyList<ParteDaArea> Partes, string? ErroJuncao = null);

/// <summary>Uma cerca mudada de lugar: os nomes dos dois pastos de agora (linha do tempo).</summary>
public sealed class CercaMudada
{
    public Guid Id { get; init; }
    public Guid AreaAId { get; init; }
    public Guid AreaBId { get; init; }
    public string NomeA { get; init; } = "";
    public string NomeB { get; init; } = "";
    public DateOnly Data { get; init; }
}

/// <summary>Cerca começada e não terminada, guardada no sistema: de qual área, de quando e de quem.</summary>
public sealed class RascunhoCerca
{
    public Guid AreaId { get; init; }
    public string AreaNome { get; init; } = "";
    /// <summary>[[lon, lat], ...], como o mapa grava no formulário.</summary>
    public string Linha { get; init; } = "";
    public DateTimeOffset AtualizadoEm { get; init; }
    public string UsuarioNome { get; init; } = "";
}

/// <summary>Uma troca de nome de pasto (linha do tempo).</summary>
public sealed class TrocaDeNome
{
    public string NomeAntigo { get; init; } = "";
    public string NomeNovo { get; init; } = "";
    public DateOnly Data { get; init; }
}

/// <summary>O que aconteceu num toque em "Terminar cerca" (a medição dos erros da marcação).</summary>
public enum ResultadoTentativa { BarradaPoucos, BarradaNo, BarradaInicio, BarradaFim, Recusada, Conferida, Salva }

/// <summary>Contagem das tentativas de um período, por resultado, e os motivos das recusas do servidor.</summary>
public sealed class ResumoTentativas
{
    public IReadOnlyDictionary<ResultadoTentativa, int> PorResultado { get; init; } = new Dictionary<ResultadoTentativa, int>();
    public IReadOnlyDictionary<string, int> Recusas { get; init; } = new Dictionary<string, int>();

    public int Quantas(ResultadoTentativa resultado) => PorResultado.GetValueOrDefault(resultado);
    /// <summary>Toques em "Terminar cerca" que o celular barrou (antes de ir ao servidor).</summary>
    public int Barradas => Quantas(ResultadoTentativa.BarradaPoucos) + Quantas(ResultadoTentativa.BarradaNo)
        + Quantas(ResultadoTentativa.BarradaInicio) + Quantas(ResultadoTentativa.BarradaFim);
    public int Erros => Barradas + Quantas(ResultadoTentativa.Recusada);
    public int Salvas => Quantas(ResultadoTentativa.Salva);
    /// <summary>Erros por cerca salva (nulo sem cerca salva). A meta do produto é ficar abaixo de 0,3.</summary>
    public decimal? ErrosPorCerca => Salvas == 0 ? null : Math.Round((decimal)Erros / Salvas, 2);
}

/// <summary>Uma parte nova que ainda não tem foto do satélite: vem da área original, que fica de referência.</summary>
public sealed record ParteAguardando(Guid ParteId, Guid OriginalId, string OriginalNome, DateOnly Data, bool Aprovada);
