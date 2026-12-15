using System.Text.Json;

namespace Rebrota.Core.Dominio;

/// <summary>
/// Em que pé está a planta da obra: lendo (na fila ou com o Claude), lida (esperando o produtor conferir), não deu para
/// ler (falhou) ou conferida (o produtor disse "está certo"). Gravado em minúsculas (<c>.Banco()</c>).
/// </summary>
public enum SituacaoPlanta { Lendo, Lida, Falhou, Conferida }

/// <summary>Por que a leitura não saiu: a planta não foi entendida, o serviço de leitura não respondeu ou recusou.</summary>
public enum FalhaPlanta { NaoEntendida, Indisponivel, Recusada }

/// <summary>A planta guardada com a obra (sem o arquivo): a situação, a leitura (o JSON do modelo) e quando.</summary>
public sealed record PlantaDaObra(long Id, long MelhoriaId, string Tipo, string? NomeArquivo, long Tamanho, SituacaoPlanta Situacao,
    FalhaPlanta? Falha, string? Leitura, DateTimeOffset CriadaEm, DateTimeOffset? LidaEm, DateTimeOffset? ConferidaEm);

/// <summary>Uma planta esperando leitura (para a rotina): o arquivo e quantas vezes já tentou.</summary>
public sealed record PlantaParaLer(long Id, Guid FazendaId, long MelhoriaId, string Tipo, byte[] Conteudo, int Tentativas);

/// <summary>
/// A leitura da planta baixa do curral, no formato pedido ao modelo (<c>esquema-planta.json</c> da API): metros, origem
/// no canto de cima à esquerda da obra, x para a direita e y para baixo, como a folha. Campo sem informação vem com 0 ou
/// texto vazio (o formato garantido da API não aceita campo nulo em quantidade).
/// </summary>
public sealed record LeituraDaPlanta(
    CabecalhoDaPlanta Cabecalho,
    EnvolventeDaPlanta Envolvente,
    IReadOnlyList<CadeiaDeCotas> CadeiasCotas,
    IReadOnlyList<RecintoDaPlanta> Recintos,
    IReadOnlyList<CercaDaPlanta> Cercas,
    IReadOnlyList<PorteiraDaPlanta> Porteiras,
    IReadOnlyList<EquipamentoDaPlanta> Equipamentos,
    IReadOnlyList<CoberturaDaPlanta> Cobertura,
    LegendaDaPlanta Legenda,
    IReadOnlyList<IncertezaDaPlanta> Incertezas)
{
    /// <summary>Os nomes do JSON (<c>cadeias_cotas</c>, <c>area_declarada_m2</c>...).</summary>
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Lê o JSON do modelo; nulo quando não é a leitura (faltou parte, tipo errado).</summary>
    public static LeituraDaPlanta? Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var leitura = JsonSerializer.Deserialize<LeituraDaPlanta>(json, Json);
            return leitura is { Cabecalho: not null, Envolvente: not null, CadeiasCotas: not null, Recintos: not null, Cercas: not null, Porteiras: not null,
                Equipamentos: not null, Cobertura: not null, Legenda: not null, Incertezas: not null } ? leitura : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Um ponto da planta, em metros.</summary>
public sealed record PontoDaPlanta(double X, double Y);

public sealed record CabecalhoDaPlanta(string Titulo, string Projetista, int CapacidadeAnimais, double AreaTotalDeclaradaM2,
    double AreaCoberturaDeclaradaM2, string Prancha);

public sealed record EnvolventeDaPlanta(double LarguraM, double ProfundidadeM, string Origem);

/// <summary>Uma linha de cotas: os valores na ordem e o total escrito (0 = sem total).</summary>
public sealed record CadeiaDeCotas(string Posicao, string Descricao, IReadOnlyList<double> ValoresM, double TotalDeclaradoM);

/// <summary>Um recinto (curral, remanga, seringa...): o polígono e a área escrita na planta (0 = sem área).</summary>
public sealed record RecintoDaPlanta(string Id, string Nome, string Tipo, IReadOnlyList<PontoDaPlanta> Poligono, double AreaDeclaradaM2,
    string Piso, double InclinacaoPercentual, string Origem);

/// <summary>Um trecho de cerca ou parede: reto (raio 0) ou arco de <c>Inicio</c> a <c>Fim</c> no sentido do relógio.</summary>
public sealed record CercaDaPlanta(string Id, string Tipo, PontoDaPlanta Inicio, PontoDaPlanta Fim, PontoDaPlanta Centro, double RaioM,
    double AlturaM, IReadOnlyList<string> SeparaRecintos, string Origem);

/// <summary>Uma porteira na posição fechada: a dobradiça, a ponta e a largura.</summary>
public sealed record PorteiraDaPlanta(string Id, PontoDaPlanta Dobradica, PontoDaPlanta Extremidade, double LarguraM, string Tipo,
    string CorNaPlanta, string AbreParaRecinto, IReadOnlyList<string> ConectaRecintos, string Origem);

/// <summary>Um equipamento (bebedouro, escada, toco...): o meio dele, as medidas (0 = não se sabe) e o giro.</summary>
public sealed record EquipamentoDaPlanta(string Id, string Tipo, PontoDaPlanta Posicao, double ComprimentoM, double LarguraM, double AlturaM,
    double RotacaoGraus, string Recinto, string Origem);

public sealed record CoberturaDaPlanta(string Descricao, IReadOnlyList<PontoDaPlanta> Poligono, double LarguraM, double ComprimentoM, string Origem);

public sealed record LegendaDaPlanta(IReadOnlyList<AlturaNaLegenda> Alturas, IReadOnlyList<ConvencaoNaLegenda> Convencoes, IReadOnlyList<string> Observacoes);

public sealed record AlturaNaLegenda(string Elemento, double AlturaM);

public sealed record ConvencaoNaLegenda(string Simbolo, string Significado);

/// <summary>O que o modelo não teve certeza: o item, o que viu e o que escolheu.</summary>
public sealed record IncertezaDaPlanta(string Elemento, string Descricao, string Gravidade);
