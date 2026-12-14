using System.Text.Json.Nodes;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// O convite conferido: o código no formato de mostrar ("K7QM-4XTR-9PNC"), o e-mail a que ele está preso (a tela
/// preenche e trava o campo; nulo quando vale para qualquer e-mail) e a frase de "Convite aceito".
/// </summary>
public sealed record ConviteDoCadastroDto(string Codigo, string? Email, string Mensagem);

/// <summary>
/// A tela de cadastrar a fazenda pelo CAR: quantas fazendas do produtor esperam a conferência, se chegou ao limite (aí
/// a busca nem aparece, com a frase <see cref="Limite"/>), se já tem fazenda e a conversa com o suporte para quem tem o
/// desenho em arquivo (nula sem o número configurado em <c>Sistema:WhatsApp</c>).
/// </summary>
public sealed record CadastroDaFazendaDto(int AConferir, bool NoLimite, string Limite, bool TemFazenda, string? LinkSuporte);

/// <summary>Um CAR achado pelo GPS para o produtor escolher: o número, "Jacobina/BA · 329,5 tarefas · a 40 m de você" e a situação, se não está ativo.</summary>
public sealed record CandidatoDoCarDto(string Codigo, string Linha, string? Situacao, bool Dentro);

/// <summary>
/// O que a busca pelo número ou pelo GPS achou: o número, a prévia (o município, o tamanho e a situação em palavras), o
/// mapa para o Leaflet (<c>{ imovel, pontos }</c>, com o "Você está aqui" do GPS), os CARs para escolher (GPS com mais de
/// um), a recusa (fora do ar, não achou, cancelado, já cadastrado, muitas buscas) e se a busca guardada no celular sem
/// sinal deve continuar lá para tentar de novo (<see cref="Guardar"/>: o cadastro oficial não respondeu).
/// </summary>
public sealed record BuscaDoCarDto(string? Numero, PreviaFazendaCar? Previa, string? LinhaDaPrevia, string? SituacaoDaPrevia, JsonObject? Mapa,
    IReadOnlyList<CandidatoDoCarDto> Escolher, string? Recusa, bool Guardar);
