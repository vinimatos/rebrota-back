namespace Rebrota.Core.Dominio;

/// <summary>Os seis biomas do IBGE, como o INPE separa o PRODES. Gravado em minúsculas (<c>mata_atlantica</c>).</summary>
public enum Bioma { Amazonia, Caatinga, Cerrado, MataAtlantica, Pampa, Pantanal }

/// <summary>De onde veio a área que caiu dentro do imóvel. Gravado em minúsculas (<c>unidade_conservacao</c>).</summary>
/// <remarks>
/// <see cref="AlertaMapbiomas"/>: alerta de desmatamento do MapBiomas Alerta; <see cref="Mineracao"/>: processo minerário da
/// ANM (SIGMINE); <see cref="Sigef"/> e <see cref="Snci"/>: parcela certificada pelo INCRA.
/// </remarks>
public enum FonteOcorrencia { Prodes, UnidadeConservacao, TerraIndigena, EmbargoIbama, EmbargoIcmbio, AlertaMapbiomas, Mineracao, Sigef, Snci }

/// <summary>
/// Mapa por classes dentro do imóvel. Gravado em minúsculas (<c>pastagem_idade</c>). <see cref="CarTema"/>: o que o CAR
/// declara (APP, reserva legal, vegetação nativa...); <see cref="Cobertura"/>: uso e cobertura do MapBiomas (classe = código
/// da legenda); <see cref="PastagemIdade"/>: anos de pastagem; <see cref="PastagemVigor"/>: 1 baixo, 2 médio, 3 alto;
/// <see cref="Declividade"/>: classe de relevo da Embrapa.
/// </summary>
public enum CamadaMapa { CarTema, Cobertura, PastagemIdade, PastagemVigor, Declividade }

/// <summary>De onde veio o ponto dentro do imóvel ou a até 1 km dele. Gravado em minúsculas (<c>foco_queimada</c>).</summary>
public enum FontePonto { AutoInfracao, FocoQueimada }

/// <summary>
/// Como a fonte respondeu na hora da consulta: deu certo (mesmo sem nada achado), não respondeu (fora do ar, demorou ou
/// mudou o formato da resposta) ou não cobre o lugar.
/// </summary>
public enum SituacaoFonte { Ok, ForaDoAr, SemDado }

/// <summary>O que uma fonte devolveu, com a situação e, quando não deu certo, o motivo em palavras.</summary>
public sealed record ResultadoFonte<T>(SituacaoFonte Situacao, T? Valor, string? Motivo = null);

/// <summary>Atalhos para montar o <see cref="ResultadoFonte{T}"/>.</summary>
public static class Fonte
{
    public static ResultadoFonte<T> Certo<T>(T valor) => new(SituacaoFonte.Ok, valor);
    public static ResultadoFonte<T> SemDado<T>(string? motivo = null) => new(SituacaoFonte.SemDado, default, motivo);
    public static ResultadoFonte<T> ForaDoAr<T>(string motivo) => new(SituacaoFonte.ForaDoAr, default, motivo);
}

/// <summary>Retângulo em graus (longitude, latitude), para buscar nas fontes o que está perto do imóvel.</summary>
public readonly record struct Retangulo(double MinLon, double MinLat, double MaxLon, double MaxLat)
{
    /// <summary>O retângulo com uma folga em volta, em metros (para os pontos a até 1 km do imóvel).</summary>
    public Retangulo Ampliado(double metros)
    {
        var graus = metros / 111_320.0;
        var grausLon = graus / Math.Max(0.1, Math.Cos((MinLat + MaxLat) / 2 * Math.PI / 180));
        return new(MinLon - grausLon, MinLat - graus, MaxLon + grausLon, MaxLat + graus);
    }
}

/// <summary>Ponto em graus (longitude, latitude).</summary>
public readonly record struct Ponto(double Lon, double Lat);

/// <summary>
/// O imóvel como o SICAR devolve (camada <c>sicar_imoveis_{uf}</c>): sem nome da fazenda nem do dono, sem reserva legal
/// nem APP. A geometria vai como veio (GeoJSON em EPSG:4674) e todos os campos ficam guardados em <see cref="CamposJson"/>.
/// </summary>
public sealed record ImovelSicar(
    string Codigo,
    string? Status,
    string? Condicao,
    decimal? AreaHa,
    string? Municipio,
    int? CodMunicipioIbge,
    decimal? ModulosFiscais,
    string? Tipo,
    DateTimeOffset? CriadoEm,
    DateTimeOffset? AtualizadoEm,
    string GeometriaGeoJson,
    string CamposJson);

/// <summary>
/// Um polígono perto do imóvel: do INPE (GeoJSON em EPSG:4326) ou do IBAMA (EPSG:4674, <see cref="Srid"/>). A interseção
/// com o imóvel é feita no PostGIS. Embargo: <see cref="Numero"/> do termo ou do auto, <see cref="DataEvento"/>,
/// <see cref="Descricao"/> e <see cref="LocalAproximado"/> (desenho feito a partir de um ponto).
/// </summary>
public sealed record PoligonoFonte(
    FonteOcorrencia Fonte,
    Bioma? Bioma,
    string IdExterno,
    string GeometriaGeoJson,
    string? Nome = null,
    int? Ano = null,
    DateOnly? DataImagem = null,
    string? Satelite = null,
    string? Sensor = null,
    string? Numero = null,
    DateOnly? DataEvento = null,
    string? Descricao = null,
    bool LocalAproximado = false,
    int Srid = 4326,
    /// <summary>A geometria veio em WKT (MapBiomas Alerta), não em GeoJSON.</summary>
    bool GeometriaWkt = false,
    /// <summary>Alerta: dia em que o MapBiomas publicou (o da detecção vai em <see cref="DataEvento"/>).</summary>
    DateOnly? DataPublicacao = null,
    /// <summary>Processo minerário: fase, substância, titular (só pessoa jurídica) e uso.</summary>
    string? Fase = null,
    string? Substancia = null,
    string? Titular = null,
    string? Uso = null);

/// <summary>
/// Uma classe de um mapa como a fonte mandou: um ou mais desenhos em GeoJSON (EPSG:4674), que o banco junta, recorta pelo
/// contorno do imóvel e mede (área geodésica).
/// </summary>
public sealed record CamadaFonte(CamadaMapa Camada, string Classe, IReadOnlyList<string> Geometrias);

/// <summary>Uma classe de um mapa gravada na consulta, já dentro do imóvel, com a área calculada no banco.</summary>
public sealed record CamadaCar(CamadaMapa Camada, string Classe, decimal AreaHa, string GeoJson = "");

/// <summary>
/// O que o CAR declara (camadas temáticas da consulta pública do SICAR): APP, reserva legal, vegetação nativa, uso
/// consolidado... e as retificações do cadastro.
/// </summary>
public sealed record TemasCar(IReadOnlyList<CamadaFonte> Camadas, int? Retificacoes, DateOnly? UltimaRetificacao);

/// <summary>Relevo do imóvel (modelo de elevação): altitude, declividade média e as classes de declividade.</summary>
public sealed record RelevoImovel(string Referencia, decimal AltitudeMinimaM, decimal AltitudeMaximaM, decimal AltitudeMediaM,
    decimal DeclividadeMediaPct, IReadOnlyList<CamadaFonte> Classes);

/// <summary>Um mapa de classes do MapBiomas recortado pelo imóvel (cobertura, ou idade e vigor da pastagem).</summary>
public sealed record MapaClasses(string Referencia, int? Ano, IReadOnlyList<CamadaFonte> Camadas);

/// <summary>
/// O que as fontes novas trouxeram, para gravar junto com a consulta. Situação nula: a fonte não foi consultada (o
/// serviço não está configurado). Processos minerários saem da base da ANM carregada no banco.
/// </summary>
public sealed record ComplementoConsulta
{
    public SituacaoFonte? Alertas { get; init; }
    public SituacaoFonte? Mineracao { get; init; }
    public SituacaoFonte? CarTemas { get; init; }
    public SituacaoFonte? Certificacao { get; init; }
    /// <summary>Se o SNCI entrou na certificação (falso: só o SIGEF); nulo sem a certificação.</summary>
    public bool? CertificacaoSnci { get; init; }
    public SituacaoFonte? Cobertura { get; init; }
    public SituacaoFonte? Pastagem { get; init; }
    public SituacaoFonte? Relevo { get; init; }
    /// <summary>Dia da carga da base da ANM usada no cruzamento.</summary>
    public DateOnly? MineracaoBaseEm { get; init; }
    public int? CarRetificacoes { get; init; }
    public DateOnly? CarUltimaRetificacao { get; init; }
    public string? CoberturaReferencia { get; init; }
    public int? CoberturaAno { get; init; }
    public string? PastagemReferencia { get; init; }
    public int? PastagemAno { get; init; }
    public RelevoImovel? DadosRelevo { get; init; }
    public IReadOnlyList<CamadaFonte> Camadas { get; init; } = [];

    public static ComplementoConsulta Nenhum { get; } = new();
}

/// <summary>
/// Um ponto perto do imóvel, como a fonte mandou (graus, SIRGAS 2000 ou WGS 84, que diferem menos de 1 m): auto de
/// infração do IBAMA ou foco de queimada do INPE. A distância até o imóvel é calculada no PostGIS.
/// </summary>
public sealed record PontoFonte(
    FontePonto Fonte,
    string IdExterno,
    double Lon,
    double Lat,
    DateOnly? Data = null,
    string? Numero = null,
    string? Descricao = null,
    string? Tipo = null,
    string? Situacao = null,
    decimal? Valor = null,
    string? Satelite = null);

/// <summary>Um ponto gravado numa consulta, com a distância até o imóvel (0 dentro dele) calculada no banco.</summary>
public sealed record PontoCar(
    FontePonto Fonte,
    string IdExterno,
    double Lon,
    double Lat,
    DateOnly? Data,
    string? Numero,
    string? Descricao,
    string? Tipo,
    string? Situacao,
    decimal? Valor,
    string? Satelite,
    decimal DistanciaM)
{
    public bool Dentro => DistanciaM == 0;
}

/// <summary>Como cada fonte respondeu na hora da consulta, para gravar junto.</summary>
public sealed record SituacoesConsulta(
    SituacaoFonte Prodes,
    SituacaoFonte AreasProtegidas,
    SituacaoFonte Embargos,
    SituacaoFonte Autos,
    SituacaoFonte Queimadas,
    int QueimadasDesde);

/// <summary>Uma consulta gravada: a foto do que as fontes diziam naquele momento.</summary>
public sealed class ConsultaCar
{
    public Guid Id { get; init; }
    public Guid UsuarioId { get; init; }
    public string UsuarioNome { get; init; } = "";
    public DateTimeOffset ConsultadoEm { get; init; }
    public string Codigo { get; init; } = "";
    public string Uf { get; init; } = "";
    public string? StatusImovel { get; init; }
    public string? Condicao { get; init; }
    public decimal? AreaDeclaradaHa { get; init; }
    public string? Municipio { get; init; }
    public int? CodMunicipioIbge { get; init; }
    public decimal? ModulosFiscais { get; init; }
    public string? TipoImovel { get; init; }
    public DateTimeOffset? CriadoNoCar { get; init; }
    public DateTimeOffset? AtualizadoNoCar { get; init; }
    /// <summary>Área do desenho, calculada no banco (geodésica).</summary>
    public decimal AreaHa { get; init; }
    public Bioma? Bioma { get; init; }
    public SituacaoFonte SituacaoProdes { get; init; }
    public SituacaoFonte SituacaoAreasProtegidas { get; init; }
    /// <summary>Nulas nas consultas feitas antes de o relatório trazer embargos, autos e focos de queimada.</summary>
    public SituacaoFonte? SituacaoEmbargos { get; init; }
    public SituacaoFonte? SituacaoAutos { get; init; }
    public SituacaoFonte? SituacaoQueimadas { get; init; }
    /// <summary>Primeiro ano em que se procurou foco de queimada.</summary>
    public int? QueimadasDesde { get; init; }
    /// <summary>Fontes novas: nulas nas consultas feitas antes delas (ou com o serviço não configurado).</summary>
    public SituacaoFonte? SituacaoAlertas { get; init; }
    public SituacaoFonte? SituacaoMineracao { get; init; }
    public SituacaoFonte? SituacaoCarTemas { get; init; }
    public SituacaoFonte? SituacaoCertificacao { get; init; }
    /// <summary>Falso: só o SIGEF foi consultado. Nulo: consulta de antes (com o SNCI) ou sem a certificação.</summary>
    public bool? CertificacaoSnci { get; init; }
    /// <summary>Se o SNCI (certificação antiga) foi consultado; as consultas de antes da 0069 o consultavam.</summary>
    public bool SnciConsultado => CertificacaoSnci ?? true;
    public SituacaoFonte? SituacaoCobertura { get; init; }
    public SituacaoFonte? SituacaoPastagem { get; init; }
    public SituacaoFonte? SituacaoRelevo { get; init; }
    public DateOnly? MineracaoBaseEm { get; init; }
    public int? CarRetificacoes { get; init; }
    public DateOnly? CarUltimaRetificacao { get; init; }
    public string? CoberturaReferencia { get; init; }
    public int? CoberturaAno { get; init; }
    public string? PastagemReferencia { get; init; }
    public int? PastagemAno { get; init; }
    public string? RelevoReferencia { get; init; }
    public decimal? AltitudeMinimaM { get; init; }
    public decimal? AltitudeMaximaM { get; init; }
    public decimal? AltitudeMediaM { get; init; }
    public decimal? DeclividadeMediaPct { get; init; }
    /// <summary>
    /// Áreas juntadas no banco (a mesma terra contada uma vez): o que os processos minerários cobrem do imóvel e o
    /// desmatamento depois do marco do PRODES e dos alertas somados sem contar duas vezes onde se cruzam.
    /// </summary>
    public decimal AreaMineracaoHa { get; init; }
    public decimal AreaDepoisDoMarcoHa { get; init; }
    /// <summary>Contorno do imóvel, saído do PostGIS (<c>ST_AsGeoJSON</c>).</summary>
    public string GeoJson { get; init; } = "";
}

/// <summary>O que caiu dentro do imóvel numa consulta (área), com a área dentro calculada no banco.</summary>
public sealed record OcorrenciaCar(
    FonteOcorrencia Fonte,
    Bioma? Bioma,
    string IdExterno,
    string? Nome,
    int? Ano,
    DateOnly? DataImagem,
    string? Satelite,
    string? Sensor,
    decimal AreaPoligonoHa,
    decimal AreaDentroHa,
    /// <summary>Só a parte dentro do imóvel, saída do PostGIS. Vazio na lista de consultas.</summary>
    string GeoJsonDentro = "",
    string? Numero = null,
    DateOnly? DataEvento = null,
    string? Descricao = null,
    bool LocalAproximado = false,
    DateOnly? DataPublicacao = null,
    string? Fase = null,
    string? Substancia = null,
    string? Titular = null,
    string? Uso = null);

/// <summary>Uma linha de "Minhas consultas".</summary>
public sealed class ResumoConsultaCar
{
    public Guid Id { get; init; }
    public string Codigo { get; init; } = "";
    public string? Municipio { get; init; }
    public string Uf { get; init; } = "";
    public DateTimeOffset ConsultadoEm { get; init; }
    public decimal AreaHa { get; init; }
    public string UsuarioNome { get; init; } = "";
    /// <summary>Como veio o PRODES (gravado em minúsculas: ok, fora_do_ar, sem_dado).</summary>
    public string SituacaoProdes { get; init; } = "";
    public bool ProdesVeio => SituacaoProdes == SituacaoFonte.Ok.Banco();
    /// <summary>Quantas anotações da visita a consulta tem.</summary>
    public int Notas { get; init; }
}

/// <summary>Uma anotação da visita no relatório (texto, foto ou os dois). Não muda nem se apaga.</summary>
public sealed class NotaVisita
{
    public long Id { get; init; }
    public Guid ConsultaId { get; init; }
    public string? Texto { get; init; }
    public bool TemFoto { get; init; }
    public DateTimeOffset CriadoEm { get; init; }
}

/// <summary>
/// Filtros de "Minhas consultas". Ocorrência aqui é o que a lista mostra em selo: desmatamento do PRODES, alerta do
/// MapBiomas ou embargo (do IBAMA ou do ICMBio); "sem" só vale quando o PRODES veio.
/// </summary>
public enum FiltroConsultas { Todas, ComOcorrencia, SemOcorrencia, NoLocal, ComAnotacao }

/// <summary>Em que pé está o envio do relatório ao produtor.</summary>
public enum SituacaoEnvio { Aguardando, Aceito, Recusado, Retirado }

/// <summary>
/// O relatório de uma consulta enviado ao produtor (fase 2): pelo celular dele ou por uma fazenda em que o profissional
/// está na equipe. Aceito, aparece na fazenda; recusar e retirar só gravam a data (nada se apaga).
/// </summary>
public sealed class EnvioCar
{
    public long Id { get; init; }
    public Guid ConsultaId { get; init; }
    public string Codigo { get; init; } = "";
    public string? Municipio { get; init; }
    public string Uf { get; init; } = "";
    public DateTimeOffset ConsultadoEm { get; init; }
    public Guid EnviadoPor { get; init; }
    public string EnviadoPorNome { get; init; } = "";
    public Perfil EnviadoPorPerfil { get; init; }
    public Guid DestinatarioId { get; init; }
    /// <summary>O celular (login) do produtor: é o que quem enviou digitou.</summary>
    public string DestinatarioLogin { get; init; } = "";
    public Guid? FazendaId { get; init; }
    public string? FazendaNome { get; init; }
    public bool PelaFazenda { get; init; }
    public DateTimeOffset EnviadoEm { get; init; }
    public DateTimeOffset? AceitoEm { get; init; }
    public DateTimeOffset? RecusadoEm { get; init; }
    public DateTimeOffset? RetiradoEm { get; init; }
    public Guid? RetiradoPor { get; init; }

    public SituacaoEnvio Situacao =>
        RetiradoEm is not null ? SituacaoEnvio.Retirado
        : RecusadoEm is not null ? SituacaoEnvio.Recusado
        : AceitoEm is not null ? SituacaoEnvio.Aceito
        : SituacaoEnvio.Aguardando;

    /// <summary>Quem enviou ainda pode retirar (aguardando ou aceito).</summary>
    public bool Vivo => Situacao is SituacaoEnvio.Aguardando or SituacaoEnvio.Aceito;
}

/// <summary>
/// Uma fazenda que pode receber o relatório, com o que o sistema reconheceu: o mesmo CAR já aceito nela antes
/// (<see cref="MesmoCar"/>) ou o desenho dela cruzando o do CAR (<see cref="AreaEmComumHa"/>, calculada no banco).
/// Reconhecer não dispensa o aceite.
/// </summary>
public sealed record FazendaParaCar(Guid Id, string Nome, string? DonoNome, bool MesmoCar, decimal AreaEmComumHa)
{
    public bool Reconhecida => MesmoCar || AreaEmComumHa > 0;
}

/// <summary>Resultado de enviar o relatório.</summary>
public enum ResultadoEnvioCar { Enviado, JaEstaComEle }
