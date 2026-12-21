using Rebrota.Core.Dominio;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Uma fazenda na área técnica: o município, o dono, o tamanho (só com o desenho; sem ele, "Falta o KML") e se o produtor a
/// cadastrou e falta conferir. <see cref="Tarefas"/> e <see cref="AreaHa"/>: o tamanho do desenho em número, para somar
/// (nulos sem desenho).
/// </summary>
public sealed record FazendaNaAdminDto(Guid Id, string Nome, string Municipio, string Uf, Guid DonoId, string? DonoNome, bool TemDesenho, string? Tamanho,
    bool AConferir, string Link, decimal? Tarefas, decimal? AreaHa);

/// <summary>Uma divisão de área que o produtor fez e espera a conferência do desenho.</summary>
public sealed record DivisaoAguardandoDto(Guid Id, Guid FazendaId, string FazendaNome, string Original, string NomeA, string NomeB, DateOnly Data,
    string UsuarioNome, string Link);

/// <summary>Um motivo de recusa do servidor ao "Terminar cerca" e quantas vezes.</summary>
public sealed record RecusaDaCercaDto(string Motivo, int Vezes);

/// <summary>
/// Os toques em "Terminar cerca" dos últimos 30 dias, de todas as fazendas (a meta: menos de 0,3 erro por cerca salva):
/// as cercas salvas, os erros por cerca, as barradas no celular (por motivo) e as recusadas no servidor.
/// </summary>
public sealed record TentativasDaCercaDto(int Salvas, decimal? ErrosPorCerca, bool AcimaDaMeta, int Barradas, int Recusadas, int BarradaFim, int BarradaInicio,
    int BarradaNo, int BarradaPoucos, IReadOnlyList<RecusaDaCercaDto> Recusas);

/// <summary>Um acesso para escolher como dono: nome e login (celular formatado ou e-mail).</summary>
public sealed record PessoaParaEscolherDto(Guid Id, string Nome, string Login);

/// <summary>
/// A área técnica (porta do <c>Admin/Index</c>): as fazendas, os donos para o cadastro de uma nova (os acessos ativos), as
/// divisões esperando a conferência e as tentativas de cerca (nulas sem nenhuma nos últimos 30 dias).
/// </summary>
public sealed record FazendasDaAdminDto(IReadOnlyList<FazendaNaAdminDto> Fazendas, IReadOnlyList<PessoaParaEscolherDto> Donos,
    IReadOnlyList<DivisaoAguardandoDto> Divisoes, TentativasDaCercaDto? Tentativas);

/// <summary>Uma fazenda que o acesso usa: como dono (<c>papel</c> nulo) ou na equipe.</summary>
public sealed record FazendaDoAcessoDto(Guid FazendaId, string Fazenda, PapelEquipe? Papel, string Link);

/// <summary>Um acesso na área técnica: perfil, situação, se troca a senha no próximo acesso, o último acesso e as fazendas que usa. <see cref="Eu"/>: o próprio (não muda perfil nem desativa).</summary>
public sealed record AcessoNaAdminDto(Guid Id, string Nome, string Login, Perfil Perfil, string PerfilNome, bool Ativo, bool TrocarSenha, string? UltimoAcesso,
    IReadOnlyList<FazendaDoAcessoDto> Fazendas, bool Eu);

/// <summary>Um pedido de acesso do "Criar meu acesso": em análise ou recusado, quando pediu, quando foi decidido e o que cria.</summary>
public sealed record PedidoDeAcessoDto(Guid Id, string Nome, string Login, AcessoConta Acesso, string PedidoEm, string? DecididoEm, IReadOnlyList<string> Cria);

/// <summary>Um perfil para escolher: o valor e o nome.</summary>
public sealed record PerfilParaEscolherDto(Perfil Perfil, string Nome);

/// <summary>Os acessos (porta do <c>Admin/Usuarios</c>): os pedidos de acesso no alto, os acessos com as fazendas e os perfis (o suporte não aparece).</summary>
public sealed record AcessosDaAdminDto(IReadOnlyList<PedidoDeAcessoDto> Pedidos, IReadOnlyList<AcessoNaAdminDto> Acessos, IReadOnlyList<PerfilParaEscolherDto> Perfis);

/// <summary>Uma execução do job do satélite (agendada ou pedida): quem pediu, o arquivo ou a fazenda, os horários, as imagens novas, os erros e a mensagem.</summary>
public sealed record ProcessamentoDto(long Id, OrigemProcessamento Origem, StatusProcessamento Status, string? PedidoPorNome, string? Arquivo, string? FazendaNome,
    string PedidoEm, string? Inicio, string? Fim, int ImagensNovas, int Erros, string? Mensagem);

/// <summary>
/// As execuções do job, 50 por página, e o "Processar agora": só quando o job roda num servidor e olha a fila
/// (<c>Processamento:JobLeFila</c>); <see cref="TemPedidoNaFila"/> quando já há um pendente.
/// </summary>
public sealed record ProcessamentosDto(IReadOnlyList<ProcessamentoDto> Itens, int Total, int Pagina, int TotalPaginas, bool JobLeFila, bool TemPedidoNaFila);

/// <summary>
/// Uma área na fazenda da área técnica: nome (o do produtor e o original do KML), tipo, tamanho, a área da planta como
/// digitada, ativa, reserva legal e se o satélite já lê. <see cref="TarefasArredondadas"/>: a calculada pelo desenho
/// arredondada, como no campo ("21"), a que vale com a planta em branco.
/// </summary>
public sealed record AreaNaAdminDto(Guid Id, string Nome, string NomeOriginal, TipoArea Tipo, bool Ativa, bool ReservaLegal, string Tarefas, string TarefasInformadas,
    bool LeituraLiberada, string TarefasArredondadas);

/// <summary>Uma fazenda vizinha já cadastrada que o desenho invade (de antes da trava do banco), com quanto.</summary>
public sealed record VizinhaInvadidaDto(string Nome, string Tarefas);

/// <summary>Quanto da fazenda está marcado como reserva legal e o mínimo da configuração.</summary>
public sealed record ReservaLegalNaAdminDto(decimal Percentual, bool AtingeMinimo, decimal Minimo);

/// <summary>Uma divisão de área feita pelo produtor no mapa: as duas partes, quem e quando, a aprovação (automática ou de quem) e se foi desfeita.</summary>
public sealed record DivisaoNaAdminDto(Guid Id, string Original, string NomeA, string TarefasA, string NomeB, string TarefasB, DateOnly Data, string UsuarioNome,
    bool Aprovada, string? AprovadaEm, string? AprovadaPorNome, bool AprovacaoAutomatica, long? ProcessamentoId, bool Desfeita, DateOnly? DesfeitaData);

/// <summary>Uma zona do script e a área dela.</summary>
public sealed record ZonaNaAdminDto(string Zona, string Area);

/// <summary>
/// As áreas que vão no KML para o <c>analisar_fazenda.py</c>, as que ficam de fora (esperando a aprovação da divisão,
/// nome repetido) e o link para baixar o KML (nulo enquanto a fazenda está "a conferir").
/// </summary>
public sealed record ZonasNaAdminDto(IReadOnlyList<ZonaNaAdminDto> Zonas, IReadOnlyList<string> AguardandoAprovacao, IReadOnlyList<string> NomesRepetidos, string? Kml);

/// <summary>A chuva já gravada para a fazenda: quantos dias, o primeiro e o último.</summary>
public sealed record ChuvaGravadaNaAdminDto(int Dias, DateOnly? Primeiro, DateOnly? Ultimo);

/// <summary>Uma fonte da previsão do tempo na fazenda: quando foi buscada, quantos dias, o acerto (dias conferidos, taxa e erro médio) e para que é usada.</summary>
public sealed record FonteDaPrevisaoNaAdminDto(string Fonte, string BuscadaEm, int Dias, int DiasConferidos, string Taxa, string ErroMedioMm, string Uso);

/// <summary>Um teste no passado de um modelo de previsão numa área, se ele passa no portão (só então aparece ao produtor) e o motivo.</summary>
public sealed record AvaliacaoNaAdminDto(string AreaNome, Rebrota.Core.Servicos.AvaliacaoParaGravar Avaliacao, bool Aprovado, string GravadoEm, string Motivo);

/// <summary>As duas fontes da previsão não batem nesta semana: a chuva somada em cada uma (mm), a escolhida e a outra.</summary>
public sealed record NaoBatemNaAdminDto(int Perto, int Outra);

/// <summary>Quem usa a fazenda além do dono: o papel (gerente ou vaqueiro).</summary>
public sealed record MembroNaAdminDto(long Id, Guid UsuarioId, string Nome, string Login, PapelEquipe Papel);

/// <summary>
/// A fazenda na área técnica (porta do OnGet do <c>Admin/Fazenda</c>): os dados, o mapa da conferência (ativas em verde,
/// desativadas em cinza), as áreas, as vizinhas invadidas, a reserva legal, as divisões, as zonas do script, a chuva
/// gravada e a conferência dos últimos 13 meses, as fontes da previsão, os testes dos modelos, os donos e a equipe.
/// </summary>
public sealed record FazendaDaAdminDto(Guid Id, string Nome, string Municipio, string Uf, Guid DonoId, string? DonoNome, string? Tamanho, string TarefasInformadas,
    bool TemDesenho, string? CarCodigo, bool AConferir, System.Text.Json.Nodes.JsonObject Mapa, IReadOnlyList<AreaNaAdminDto> Areas,
    IReadOnlyList<VizinhaInvadidaDto> Invadidas, ReservaLegalNaAdminDto? ReservaLegal, IReadOnlyList<DivisaoNaAdminDto> Divisoes, ZonasNaAdminDto Zonas,
    ChuvaGravadaNaAdminDto? Chuva, IReadOnlyList<Rebrota.Core.Servicos.MesConferido> ConferenciaChuva, IReadOnlyList<FonteDaPrevisaoNaAdminDto> Previsao,
    bool MetConfigurado, IReadOnlyList<AvaliacaoNaAdminDto> Avaliacoes, IReadOnlyList<PessoaParaEscolherDto> Donos, IReadOnlyList<MembroNaAdminDto> Membros,
    IReadOnlyList<PessoaParaEscolherDto> ParaEquipe, string? TarefasCalculadas, string TarefasArredondadas, NaoBatemNaAdminDto? NaoBatem,
    RegrasDaPrevisaoDto Regras);

/// <summary>Uma aba da tabela do gado (a chave vai em <c>?tabela=</c>).</summary>
public sealed record AbaDoGadoDto(string Chave, string Titulo);

/// <summary>O gado de todas as fazendas numa das tabelas (os valores já em texto, como no CSV); a tela mostra até <see cref="LimiteNaTela"/> linhas.</summary>
public sealed record GadoDaAdminDto(IReadOnlyList<AbaDoGadoDto> Abas, string Tabela, IReadOnlyList<string> Colunas, IReadOnlyList<IReadOnlyList<string>> Linhas,
    int Total, int LimiteNaTela, string Csv);

/// <summary>Um alimento do catálogo: a composição média (como digitada no formulário), a fonte e quem corrigiu por último.</summary>
public sealed record AlimentoDoCatalogoDto(string Codigo, string Nome, ClasseIngrediente Classe, bool NaoUsual, string Ms, string Pb, string Ndt, string Fdn, string Ee,
    string Fonte, bool AValidar, string? AtualizadoEm, string? AtualizadoPor);

/// <summary>O catálogo de alimentos do confinamento, que as fazendas copiam com "Adicionar da lista".</summary>
public sealed record AlimentosDaAdminDto(IReadOnlyList<AlimentoDoCatalogoDto> Catalogo);

/// <summary>Uma leitura do satélite numa área (válida ou descartada).</summary>
public sealed record LeituraNaAdminDto(DateOnly Data, string Satelite, string CenaId, string Ndvi, string Ndti, string PctLimpa, bool Valida);

/// <summary>A faixa normal de um mês: os percentis e os anos usados (poucos anos: <see cref="PoucosAnos"/>).</summary>
public sealed record FaixaNaAdminDto(Indice Indice, int Mes, string Menor, string P25, string Mediana, string P75, string Maior, int AnosUsados,
    IReadOnlyList<int> Anos, bool PoucosAnos);

/// <summary>Um pulso de chuva conferido no satélite: quando começou, quanto choveu e quando verdejou (nulo: não verdejou).</summary>
public sealed record PulsoNaAdminDto(DateOnly Inicio, string Mm, DateOnly? Verdejou);

/// <summary>Um ponto do gráfico técnico (o NDTI só nas leituras válidas).</summary>
public sealed record PontoTecnicoDto(DateOnly X, double Ndvi, double? Ndti);

/// <summary>
/// Os números de uma área, só para o administrador: o que o produtor lê hoje, a resposta à chuva com a regra explicada,
/// as leituras de cada imagem (paginadas), a faixa normal por mês e o gráfico técnico.
/// </summary>
public sealed record AreaDaAdminDto(Guid Id, string Nome, TipoArea Tipo, string Tamanho, bool Ativa, Guid FazendaId, string FazendaNome, string LinkFazenda,
    SeloDto Selo, string FrasePrincipal, IReadOnlyList<string> Frases, string? Situacao, int PosicaoEntreAnos, int AnosComparados,
    string RegraDaChuva, int DiasDeChuva, Rebrota.Core.Servicos.RespostaAChuva? Resposta, IReadOnlyList<PulsoNaAdminDto> Pulsos,
    IReadOnlyList<LeituraNaAdminDto> Leituras, int Total, int Pagina, int TotalPaginas, IReadOnlyList<FaixaNaAdminDto> Faixas,
    IReadOnlyList<PontoTecnicoDto> Validas, IReadOnlyList<PontoTecnicoDto> Descartadas, RegraDoPulsoDto RegraDoPulso);

/// <summary>
/// A regra do pulso de chuva (<c>ServicoChuva</c>), para o texto da tela: a chuva mínima do dia (mm), os dias de estiagem
/// antes, os dias do pulso e quantos pulsos que verdejaram a área precisa para a previsão.
/// </summary>
public sealed record RegraDoPulsoDto(double ChuvaMinimaDoDia, int DiasDeEstiagem, int DiasDoPulso, int MinimoQueVerdejaram)
{
    public static RegraDoPulsoDto Atual { get; } = new(Rebrota.Core.Servicos.ServicoChuva.ChuvaMinimaDoDia, Rebrota.Core.Servicos.ServicoChuva.DiasDeEstiagem,
        Rebrota.Core.Servicos.ServicoChuva.DiasDoPulso, Rebrota.Core.Servicos.ServicoChuva.MinimoQueVerdejaram);
}

/// <summary>
/// As regras da previsão na fazenda, para o texto da tela: o portão do modelo (<c>PortaoDoModelo</c>: testes mínimos, a
/// parte do erro da referência e a faixa de cobertura, de 0 a 1), a chuva que molha (mm) e os dias para comparar as fontes.
/// </summary>
public sealed record RegrasDaPrevisaoDto(int MinimoTestes, double MelhoraMinima, double CoberturaMinima, double CoberturaMaxima, double ChuvaQueMolha,
    int DiasParaComparar)
{
    public static RegrasDaPrevisaoDto Atuais { get; } = new(Rebrota.Core.Servicos.PortaoDoModelo.MinimoTestes, Rebrota.Core.Servicos.PortaoDoModelo.MelhoraMinima,
        Rebrota.Core.Servicos.PortaoDoModelo.CoberturaMinima, Rebrota.Core.Servicos.PortaoDoModelo.CoberturaMaxima, Rebrota.Core.Servicos.ServicoChuva.ChuvaQueMolha,
        Rebrota.Core.Servicos.ServicoPrevisaoDoTempo.DiasParaComparar);
}

/// <summary>Uma mudança de parâmetro no histórico (nada se apaga): o valor ("padrão" quando voltou ao padrão), quando, quem e por quê.</summary>
public sealed record MudancaDeParametroDto(string Valor, string Em, string Usuario, string? Motivo, string? Fonte = null, bool? Provisorio = null);

/// <summary>
/// Um parâmetro das contas na área técnica: o valor que vale (como digitado no formulário), o padrão do documento técnico,
/// a faixa aceita, se mudou, se é aproximado (a validar ou provisório), a fonte e o histórico.
/// </summary>
public sealed record ParametroNaAdminDto(string Chave, string Grupo, string Nome, string Unidade, string Valor, string Padrao, string Faixa, bool Mudou,
    bool AConferir, string? Fonte, IReadOnlyList<MudancaDeParametroDto> Historico);

/// <summary>Os parâmetros do confinamento, por grupo e na ordem do catálogo.</summary>
public sealed record ConfinamentoDaAdminDto(IReadOnlyList<ParametroNaAdminDto> Parametros);

/// <summary>A matéria seca de um volumoso de reserva, só para ler (corrige-se em Alimentos).</summary>
public sealed record ReservaNaAdminDto(string Nome, string MsPct, bool AValidar, string Link);

/// <summary>Os parâmetros do pasto e do rebanho e, só para ler, a unidade animal (configuração) e a matéria seca das reservas.</summary>
public sealed record PastoDaAdminDto(IReadOnlyList<ParametroNaAdminDto> Parametros, string KgPorUa, IReadOnlyList<ReservaNaAdminDto> Reservas);

/// <summary>Uma semana de um modelo de protocolo: o percentual do peso vivo (o máximo nulo quando é igual ao mínimo).</summary>
public sealed record SemanaNaAdminDto(string Min, string? Max);

/// <summary>Um modelo de protocolo (com semanas) ou orientação (sem semanas) do catálogo, com os campos como no formulário.</summary>
public sealed record ModeloNaAdminDto(long Id, string Tipo, string Nome, string Fase, IReadOnlyList<string> Para, string ComoDar, string? Cuidados, string? AvisoRegiao,
    string Fonte, string? FonteLink, bool AValidar, string? Nota, bool Publicado, string Ordem, IReadOnlyList<SemanaNaAdminDto> Semanas, string? AtualizadoEm);

/// <summary>O catálogo de protocolos e orientações, inclusive os não publicados; o formulário aceita até <see cref="LinhasDeSemana"/> semanas.</summary>
public sealed record ProtocolosDaAdminDto(IReadOnlyList<ModeloNaAdminDto> Catalogo, int LinhasDeSemana);

/// <summary>Uma opção de lista: o código que vai no formulário e o texto.</summary>
public sealed record OpcaoNaAdminDto(string Codigo, string Texto);

/// <summary>Uma nota do clima: o fenômeno, o texto e a fonte, de quando a quando vale e para quais UFs (vazio: todas).</summary>
public sealed record NotaDoClimaDto(long Id, FenomenoClima Fenomeno, string FenomenoNome, string Texto, string Fonte, DateOnly Inicio, DateOnly? Fim,
    IReadOnlyList<string> Ufs, bool ValeHoje);

/// <summary>As notas do clima na região (as antigas ficam guardadas para o histórico) e os fenômenos para escolher.</summary>
public sealed record ClimaDaAdminDto(IReadOnlyList<NotaDoClimaDto> Notas, DateOnly Hoje, IReadOnlyList<OpcaoNaAdminDto> Fenomenos, int TamanhoMaximoTexto,
    int TamanhoMaximoFonte);

/// <summary>Uma cotação na área técnica: preço, unidade, praça, de onde veio e se ainda vale (a lançada à mão sai com "Excluir").</summary>
public sealed record CotacaoNaAdminDto(long Id, CategoriaCotacao Categoria, string CategoriaNome, string Preco, string Unidade, string Praca, string Uf, DateOnly Data,
    string Origem, string Fonte, string? Url, string? Usuario, bool Valendo, bool PodeExcluir);

/// <summary>Uma rodada da busca automática: quando, o período, o andamento, quantas leu e quantas eram novas, e o motivo da falha.</summary>
public sealed record BuscaNaAdminDto(string Inicio, string? Fim, DateOnly Desde, DateOnly Ate, StatusBuscaCotacao Status, int Lidas, int Novas, DateOnly? UltimaData,
    string? Mensagem, string? Usuario);

/// <summary>Uma fonte de busca automática: o código do "Buscar agora", o nome e as últimas rodadas.</summary>
public sealed record FonteDeCotacaoDto(string Codigo, string Nome, IReadOnlyList<BuscaNaAdminDto> Buscas);

/// <summary>Uma praça acompanhada sem cotação do boi gordo há dias, com o "Lançar cotação" já preenchido.</summary>
public sealed record PracaSemAtualizacaoDto(string Praca, string Uf, DateOnly? UltimaCotacao, int? DiasSemAtualizar, string LinkLancar);

/// <summary>Uma praça com cotação pública e o ponto dela no mapa (a chave vai no formulário do ponto).</summary>
public sealed record PracaDaCotacaoDto(string Chave, string Praca, string Uf, double? Latitude, double? Longitude);

/// <summary>Um vencimento do boi gordo na bolsa, no último pregão gravado.</summary>
public sealed record VencimentoNaAdminDto(string Contrato, DateOnly Vencimento, DateOnly Pregao, string Ajuste);

/// <summary>O formulário de lançar cotação já preenchido (do "Lançar cotação" de uma praça, boi gordo por arroba do Agrolink).</summary>
public sealed record SugestaoDeCotacaoDto(CategoriaCotacao Categoria, UnidadeCotacao Unidade, string? Praca, string Uf, DateOnly Data, string? Fonte, Guid Envio,
    bool PracaPedida);

/// <summary>
/// As cotações na área técnica: as praças sem atualização, a mais nova de cada praça, as buscas automáticas, a curva da bolsa,
/// as praças com o ponto no mapa, o histórico (paginado) e o formulário de lançar.
/// </summary>
public sealed record CotacoesDaAdminDto(DateOnly Hoje, int ValidadeDias, IReadOnlyList<PracaSemAtualizacaoDto> SemAtualizacao, IReadOnlyList<CotacaoNaAdminDto> Ultimas,
    IReadOnlyList<FonteDeCotacaoDto> Fontes, IReadOnlyList<string> EstadosAgroDoc, IReadOnlyList<VencimentoNaAdminDto> Curva, IReadOnlyList<PracaDaCotacaoDto> Pracas,
    IReadOnlyList<CotacaoNaAdminDto> Historico, int Total, int Pagina, int TotalPaginas, SugestaoDeCotacaoDto Sugestao, IReadOnlyList<OpcaoNaAdminDto> Categorias,
    int DiasSemAtualizar);

/// <summary>
/// Uma praça no "Lançar o dia": o preço já preenchido com o último, se vai ser lançada e o último preço para conferir, com
/// o dia e a fonte dele. Vinda dos prints ("Ler de prints"): a variação como o print mostra ("▼ 2,4%"), o motivo de vir
/// desmarcada para conferir (<c>confira</c>), se estava no print (<c>doPrint</c>; falso: acompanhada, fora do print) e
/// se é praça que o sistema ainda não tem (<c>nova</c>: vem desmarcada, sem nada errado).
/// </summary>
public sealed record LinhaDoDiaDto(string? Praca, string Uf, string? Preco, bool Lancar, string? UltimoPreco, DateOnly? UltimaData, string? UltimaFonte,
    string? Variacao = null, string? Confira = null, bool DoPrint = false, bool Nova = false);

/// <summary>O que a leitura dos prints achou: o resumo ("Li 16 praças em 2 prints...") e, se houve, as linhas que não deu para ler.</summary>
public sealed record LeituraDosPrintsDto(string Resumo, string? Aviso);

/// <summary>
/// O que o arquivo de cotações deu, já gravado: o resumo ("27 cotações lançadas do arquivo."), o detalhe (o dia, as
/// repetidas, as que já estavam, as praças novas e o que ficou de fora e por quê), quantas foram lançadas e quantas
/// praças vieram repetidas com preços diferentes (zero: não sobrou nada a fazer).
/// </summary>
public sealed record ArquivoDoDiaDto(string Resumo, string? Detalhe, int Lancadas, int Repetidas);

/// <summary>
/// "Lançar o dia": as praças da categoria (preço por arroba) e a linha da "Outra praça" no fim, com a fonte de costume.
/// Vindo do arquivo (com <c>arquivo</c>): só as praças repetidas, uma linha por preço, desmarcadas para escolher.
/// </summary>
public sealed record CotacoesDoDiaDto(CategoriaCotacao Categoria, string CategoriaNome, DateOnly Data, string? Fonte, string? Endereco, Guid Envio,
    IReadOnlyList<LinhaDoDiaDto> Linhas, IReadOnlyList<OpcaoNaAdminDto> Categorias, DateOnly Hoje, LeituraDosPrintsDto? Leitura = null,
    ArquivoDoDiaDto? Arquivo = null);
