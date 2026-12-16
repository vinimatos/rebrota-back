using MediatR;
using Rebrota.Api.Application.Dto;
using Rebrota.Api.Shared;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Commands;

/// <summary>Marca (ou desmarca) que a fazenda tem água salobra ou dessalinizador.</summary>
public sealed record MarcarAguaSalobraCommand(bool Salobra) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Não é represa? Tirar da lista" (nada se apaga; volta com <see cref="VoltarRepresaCommand"/>).</summary>
public sealed record TirarRepresaCommand(Guid RepresaId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A represa tirada volta para a lista, com tudo o que tinha.</summary>
public sealed record VoltarRepresaCommand(Guid RepresaId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Quando ela enche, quantos metros tem no meio?" (como a pessoa digitou: "2,5").</summary>
public sealed record ProfundidadeRepresaCommand(Guid RepresaId, string? Profundidade) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Quais lotes bebem na represa (os desmarcados saem dela).</summary>
public sealed record LotesDaRepresaCommand(Guid RepresaId, IReadOnlyList<Guid> Lotes) : IRequest<BaseResult<AvisoDto>>;

/// <summary>"Como está a água hoje?" da represa que o satélite não vê; o envio evita gravar duas vezes.</summary>
public sealed record NivelRepresaCommand(Guid RepresaId, int? Nivel, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>A represa do satélite está (ou não) coberta de plantas.</summary>
public sealed record CobertaRepresaCommand(Guid RepresaId, bool Coberta) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Tamanho quando cheia da represa cadastrada pelo produtor (em tarefas, como digitado; vazio apaga).</summary>
public sealed record TamanhoRepresaCommand(Guid RepresaId, string? Tamanho) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Cadastrar a represa que o satélite não vê. O <see cref="Envio"/> vira o id dela (reenvio não duplica).</summary>
public sealed record CadastrarRepresaCommand(string? Nome, Guid? Pasto, string? Tamanho, string? Profundidade, int? Nivel, Guid? Envio,
    string? Latitude, string? Longitude, bool SemPonto) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Marca o lugar certo da represa cadastrada; o pasto dela passa a ser o pasto onde o ponto cai.</summary>
public sealed record MarcarRepresaCommand(Guid RepresaId, string? Latitude, string? Longitude) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda uma análise de laboratório, como veio no laudo.</summary>
public sealed record RegistrarAnaliseAguaCommand(string? Fonte, DateOnly? Data, string? Laboratorio, string? Salinidade, string? Ph,
    string? Solidos, ConclusaoAgua? Conclusao, string? Observacao, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui uma análise (de forma lógica).</summary>
public sealed record ExcluirAnaliseAguaCommand(long AnaliseId) : IRequest<BaseResult<AvisoDto>>;

/// <summary>
/// A ficha da fonte no dia (uma por dia: a de novo no mesmo dia troca). <see cref="Respostas"/>: chave da pergunta →
/// valor da resposta ("gadoEntra" → "sim"); a que não veio fica sem resposta.
/// </summary>
public sealed record SalvarFichaFonteCommand(string? Fonte, DateOnly? Data, IReadOnlyDictionary<string, string?>? Respostas)
    : IRequest<BaseResult<AvisoDto>>;

/// <summary>Guarda a leitura do medidor de sal (como apareceu na tela: "1.200"), com a unidade.</summary>
public sealed record RegistrarMedidaSalCommand(string? Fonte, DateOnly? Data, string? Valor, string? Unidade, Guid? Envio) : IRequest<BaseResult<AvisoDto>>;

/// <summary>Exclui uma medida do sal (de forma lógica).</summary>
public sealed record ExcluirMedidaSalCommand(long MedidaId) : IRequest<BaseResult<AvisoDto>>;
