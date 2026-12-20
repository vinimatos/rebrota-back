using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>Um acesso na lista do suporte: situação, quantas vezes errou a senha nas últimas 24 horas e o último acesso.</summary>
public sealed record AcessoNoSuporteDto(Guid Id, string Nome, string Login, Perfil Perfil, string PerfilNome, bool Suporte, SituacaoAcesso Situacao,
    string SituacaoNome, int Recusas24h, string? UltimoAcesso, string Link);

/// <summary>Um login digitado que não existe (últimos 7 dias): quantas tentativas e a última.</summary>
public sealed record LoginDesconhecidoDto(string Login, int Tentativas, string Ultima);

/// <summary>
/// O painel de suporte: o panorama do sistema, os acessos (quem precisa de ajuda primeiro: bloqueado, senha temporária,
/// quem errou a senha; desativados por último), os logins desconhecidos e se falta um administrador.
/// </summary>
public sealed record PainelDoSuporteDto(Panorama Panorama, string? UltimoProcessamento, IReadOnlyList<AcessoNoSuporteDto> Acessos,
    IReadOnlyList<LoginDesconhecidoDto> LoginsDesconhecidos, bool SemAdministrador, DateOnly Hoje);

/// <summary>Uma entrada no acesso: quando, o login digitado, o resultado, o IP e o aparelho.</summary>
public sealed record EntradaDoAcessoDto(string Quando, string Login, ResultadoAcesso Resultado, string? Ip, string? Navegador);

/// <summary>Uma fazenda que o acesso usa: a dele (sem papel) ou da equipe, com o papel e o id do vínculo para mudar ou tirar.</summary>
public sealed record FazendaDoAcessoNoSuporteDto(Guid FazendaId, string Nome, string Municipio, string Uf, long? AcessoId, PapelEquipe? Papel, string? Desde);

/// <summary>
/// Um acesso visto pelo suporte: situação, últimas 30 entradas, as fazendas que usa e, se pode entrar em equipe (só
/// produtor), as fazendas em que ainda pode entrar. <see cref="EhVoce"/>: as ações de socorro não valem para si.
/// </summary>
public sealed record AcessoDoSuporteDto(Guid Id, string Nome, string Login, Perfil Perfil, string PerfilNome, bool Ativo, bool Suporte, SituacaoAcesso Situacao,
    string SituacaoNome, int FalhasSeguidas, string? BloqueadoAte, bool TrocarSenha, string? UltimoAcesso, string CriadoEm, bool EhVoce,
    IReadOnlyList<EntradaDoAcessoDto> Entradas, IReadOnlyList<FazendaDoAcessoNoSuporteDto> Fazendas, bool PodeEntrarEmEquipe,
    IReadOnlyList<FazendaParaEscolherDto> ParaEntrar, ConvitesNoAcessoDto? Convites);

/// <summary>Uma fazenda para escolher em "Pôr na equipe de": o nome, o município, a UF e o dono.</summary>
public sealed record FazendaParaEscolherDto(Guid Id, string Nome, string Municipio, string Uf, string? DonoNome);

/// <summary>
/// Um convite na lista do suporte: os 4 últimos caracteres do código (o código mesmo só aparece ao gerar), para quem, o
/// e-mail a que está preso, os usos, a situação, até quando vale, quem gerou, quem já criou a conta com ele e se ainda
/// dá para revogar.
/// </summary>
public sealed record ConviteNoSuporteDto(long Id, string Final, string? Para, string? Email, int Usos, int UsosMaximos, SituacaoConvite Situacao,
    string SituacaoNome, string ExpiraEm, string CriadoEm, string CriadoPor, IReadOnlyList<string> UsadoPor, bool PodeRevogar);

/// <summary>
/// Os convites (os 200 mais novos), os limites do formulário de gerar (dias padrão e máximo e o máximo de usos) e
/// quantos convites o produtor e o administrador podem ter ao mesmo tempo (nulo = sem limite; até <c>LimiteMaximo</c>).
/// </summary>
public sealed record ConvitesDoSuporteDto(IReadOnlyList<ConviteNoSuporteDto> Convites, int DiasPadrao, int DiasMaximo, int UsosMaximo,
    int? LimiteProdutor, int? LimiteAdmin, int LimiteMaximo);

/// <summary>
/// O convite gerado: o aviso, o código (que aparece só nesta resposta: o banco guarda só o hash), o endereço da tela de
/// cadastro já com o código (<c>/cadastro?convite=...</c>, para o front completar com o domínio) e o convite na lista.
/// </summary>
public sealed record ConviteCriadoDto(AvisoDto Aviso, string Codigo, string Endereco, ConviteNoSuporteDto Convite);

/// <summary>O aviso da ação e a senha temporária, que aparece só nesta resposta.</summary>
public sealed record SenhaTemporariaDto(AvisoDto Aviso, string Senha);

/// <summary>Uma ação do suporte na trilha (só inclusão: o banco recusa alterar ou apagar).</summary>
public sealed record EventoDoSuporteDto(long Id, string Quando, string Autor, Guid? UsuarioId, string? UsuarioNome, string Descricao);

/// <summary>A trilha das ações do suporte, 50 por página.</summary>
public sealed record TrilhaDoSuporteDto(IReadOnlyList<EventoDoSuporteDto> Eventos, int Total, int Pagina, int TotalPaginas);

/// <summary>O andamento dos primeiros passos de uma fazenda: essenciais e recomendados prontos, o que falta, o próximo passo e o último acesso do dono.</summary>
public sealed record AndamentoNoSuporteDto(Guid FazendaId, string Fazenda, string? Dono, int EssenciaisProntos, int Essenciais, IReadOnlyList<string> Faltando,
    string? Proximo, int RecomendadosProntos, int Recomendados, string Preparo, string? UltimoAcessoDono, string Link);

/// <summary>As fazendas pelos primeiros passos: quem travou aparece primeiro.</summary>
public sealed record PrimeirosPassosDoSuporteDto(IReadOnlyList<AndamentoNoSuporteDto> Fazendas);
