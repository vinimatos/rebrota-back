using System.Text.Json.Nodes;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>Uma ficha da Água: a situação, o texto do selo, o mesmo mês do ano anterior, se a marca ficou no meio do
/// pasto (pede para marcar) e a limpeza planejada ou feita (abre a obra).</summary>
public sealed record RepresaNaAguaDto(SituacaoRepresa Represa, string Selo, string? Comparacao, bool NoMeioDoPasto, Melhoria? Limpeza);

/// <summary>A tela Água: as represas (a que pede mais atenção primeiro), os lotes que bebem nelas, as tiradas da lista.</summary>
public sealed record AguaDto(DateOnly Hoje, AcessoDto Acesso, bool VeGado, int PedemAtencao, IReadOnlyList<RepresaNaAguaDto> Represas,
    IReadOnlyList<LoteNaRepresa> Lotes, IReadOnlyList<RepresaTirada> Tiradas, bool AguaSalobra);

/// <summary>Um pasto onde a represa nova pode ficar.</summary>
public sealed record PastoDaRepresaDto(Guid Id, string Nome, int? Numero);

/// <summary>O formulário de represa nova: os pastos, o mapa de marcar o ponto e o código do envio (sem sinal).</summary>
public sealed record NovaRepresaDto(IReadOnlyList<PastoDaRepresaDto> Pastos, JsonObject Mapa, Guid Envio, string? EmNomeDe, bool SoLeitura);

/// <summary>"Marcar no mapa" da represa cadastrada pelo produtor: o nome, a marca de hoje e o mapa.</summary>
public sealed record MarcarRepresaDto(Guid Represa, string Nome, PontoNoMapa Ponto, JsonObject Mapa, string? EmNomeDe, bool SoLeitura);

/// <summary>Uma fonte de água para a análise: "r:{área}" para represa, "e:{estrutura}" para a fonte da manutenção.</summary>
public sealed record FonteDeAguaDto(string Valor, string Nome);

/// <summary>
/// Qualidade da água: as análises de laboratório guardadas, as fontes que podem ter análise, a ficha e o sal de cada fonte
/// (<see cref="Fichas"/>), as perguntas da ficha, as unidades do medidor, os pastos longe da água e as frases da tela.
/// </summary>
public sealed record QualidadeAguaDto(DateOnly Hoje, bool SoLeitura, IReadOnlyList<AnaliseAgua> Analises, IReadOnlyList<FonteDeAguaDto> Fontes, Guid Envio,
    IReadOnlyList<FonteNaQualidadeDto> Fichas, IReadOnlyList<PerguntaFichaDto> Perguntas, IReadOnlyList<OpcaoDto> Unidades, LongeDaAguaDto Longe,
    TextosQualidadeDto Textos, IReadOnlyList<LinkDto> Referencias);

/// <summary>Uma resposta da escolha: o valor que vai no pedido e o texto.</summary>
public sealed record OpcaoDto(string Valor, string Texto);

/// <summary>Uma pergunta da ficha. <see cref="SoRepresa"/>: só aparece na represa; <see cref="SoComBebedouro"/>: some com "não tem bebedouro".</summary>
public sealed record PerguntaFichaDto(string Chave, string Texto, bool SoRepresa, bool SoComBebedouro, IReadOnlyList<OpcaoDto> Opcoes);

/// <summary>Um aviso da ficha: o que está errado, o que fazer e por quê. <see cref="Urgente"/>: resolver hoje.</summary>
public sealed record AvisoDaFonteDto(string Codigo, string Titulo, string OQueFazer, string Porque, bool Urgente);

/// <summary>A última ficha da fonte: o dia, as respostas (chave da pergunta → valor) e os avisos (vazio: nada a corrigir).</summary>
public sealed record FichaDaFonteDto(DateOnly Data, IReadOnlyDictionary<string, string> Respostas, IReadOnlyList<AvisoDaFonteDto> Avisos);

/// <summary>
/// Uma medida do sal: a leitura como o aparelho mostra ("1.200 µS/cm"), a faixa (código e texto), o que ela quer dizer
/// para o gado e, quando cabe, a troca aos poucos e os lotes que pedem mais cuidado.
/// </summary>
public sealed record SalDaFonteDto(long Id, DateOnly Data, string Leitura, SeloDto Faixa, string Texto, string? AosPoucos, string? Cuidado);

/// <summary>
/// Uma fonte na tela Qualidade da água ("r:{área}" ou "e:{estrutura}"): o selo da ficha para a lista
/// (<see cref="Situacao"/>: sem_ficha, em_dia, cuidar, urgente), a última ficha, as medidas do sal (a mais nova primeiro)
/// e os lotes que bebem nela.
/// </summary>
public sealed record FonteNaQualidadeDto(string Valor, string Nome, bool Represa, SeloDto Situacao, FichaDaFonteDto? Ficha,
    IReadOnlyList<SalDaFonteDto> Medidas, string? BebemAqui);

/// <summary>Um pasto com parte longe da água: a frase pronta.</summary>
public sealed record PastoLongeDto(Guid Area, string Linha);

/// <summary>
/// Pastos longe da água. <see cref="Resumo"/>: a linha curta da lista. Sem pasto longe, <see cref="Situacao"/> diz por
/// quê (nenhuma água no mapa ou todos perto);
/// com pasto longe, vêm o que fazer e o porquê. <see cref="Conta"/>: de onde sai a conta.
/// </summary>
public sealed record LongeDaAguaDto(string Titulo, string Resumo, string? Situacao, IReadOnlyList<PastoLongeDto> Pastos, string? OQueFazer, string? Porque,
    string? Conta);

/// <summary>As frases fixas da tela. <see cref="FichaDe"/> tem {data} (o front escreve por extenso).</summary>
public sealed record TextosQualidadeDto(string Subtitulo, string FichaTitulo, string FichaResponder, string FichaDe, string FichaTudoCerto,
    string SalTitulo, string SalSemMedida, string SalSemMedidaCurta, string SalComoMedir, string ReferenciasTitulo);

/// <summary>Um documento de onde a orientação vem.</summary>
public sealed record LinkDto(string Titulo, string Link);

/// <summary>Uma área no "Mapa para enviar": nome, tamanho em tarefas, tipo e onde vai o rótulo.</summary>
public sealed record AreaNoMapaParaEnviarDto(Guid Id, string Nome, string Tamanho, string Tipo, string TipoNome, JsonNode? Geometria,
    RotuloNoMapaDto? Rotulo);

public sealed record RotuloNoMapaDto(double Lon, double Lat, double Raio);

/// <summary>"Mapa para enviar": a fazenda como está dividida hoje, para a imagem e o PDF montados no aparelho.</summary>
public sealed record MapaParaEnviarDto(string Fazenda, string Subtitulo, string Data, JsonNode? Contorno, IReadOnlyList<AreaNoMapaParaEnviarDto> Areas,
    string NomeDoArquivo);
