using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Application.Dto;

/// <summary>
/// Uma engorda no curral (o vaqueiro também vê, sem dinheiro): o dia, a etapa da comida, se o trato de hoje já foi
/// lançado e, para quem vê dinheiro, as duas primeiras linhas do plano e o link do plano.
/// </summary>
public sealed record EngordaNoCurralDto(Guid Id, string Nome, string? CurralNome, string Cabecas, int Dia, FaseDieta Fase, string DiaTexto, bool FeitoHoje,
    string FeitoTexto, IReadOnlyList<string> Resumo, string LinkTrato, string? LinkPlano);

/// <summary>Uma engorda planejada ou encerrada, com o resumo do plano e se o resultado de hoje sobra (nulo: sem conta).</summary>
public sealed record EngordaPlanejadaDto(CicloConfinamento Ciclo, IReadOnlyList<string> Resumo, bool? Sobra, string Link);

/// <summary>A tela do confinamento: os currais (capacidade, o gado dentro, a água), as engordas no curral e as planejadas.</summary>
public sealed record ConfinamentoDto(DateOnly Hoje, IReadOnlyList<CurralNaTela> Currais, IReadOnlyList<EngordaNoCurralDto> NoCurral,
    IReadOnlyList<EngordaPlanejadaDto> Planejadas, bool MostraNumeros, bool SoLeitura, string? EmNomeDe);

/// <summary>
/// O formulário do curral: o curral aberto (nulo: novo) e os campos como a tela mostra (metros com vírgula), a
/// <see cref="Versao"/> para corrigir ou o <see cref="Envio"/> para cadastrar, as fontes de água e o mapa da fazenda.
/// </summary>
public sealed record CurralFormDto(Curral? Atual, string? Nome, string? Comprimento, string? Largura, string? Cocho, bool CochoDoisLados,
    string? SombraComprimento, string? SombraLargura, string? Agua, string? Latitude, string? Longitude, DateTimeOffset? Versao, Guid? Envio,
    IReadOnlyList<FonteDoCurral> Fontes, MapaDaManutencaoDto Mapa, string DescricaoSemSinal, string Voltar);

/// <summary>Um número do confinamento: o do catálogo, o em uso na fazenda e o do sistema, e se a fazenda mudou.</summary>
public sealed record NumeroDoConfinamentoDto(ParametroConfinamento Parametro, decimal Valor, string ValorTexto, decimal DoSistema, string DoSistemaTexto,
    bool DaFazenda);

/// <summary>Os números de um grupo (instalações, nutrição...), na ordem do catálogo.</summary>
public sealed record GrupoDeNumerosDto(GrupoParametro Grupo, string Nome, IReadOnlyList<NumeroDoConfinamentoDto> Numeros);

/// <summary>Uma linha do histórico de um número: o valor (nulo: voltou ao do sistema), de quem, quando e por quê.</summary>
public sealed record HistoricoDoNumeroDto(decimal? Valor, string Texto, string? Motivo, string Onde, string Quando, string Usuario);

/// <summary>O número aberto para mudar: o valor como a tela mostra, a faixa aceita e o histórico dele.</summary>
public sealed record NumeroEmEdicaoDto(NumeroDoConfinamentoDto Numero, string Valor, string Faixa, IReadOnlyList<HistoricoDoNumeroDto> Historico);

/// <summary>Os números do confinamento desta fazenda (tela de gestão: o vaqueiro não abre).</summary>
public sealed record NumerosDoConfinamentoDto(IReadOnlyList<GrupoDeNumerosDto> Grupos, NumeroEmEdicaoDto? Editando, bool SoLeitura, string? EmNomeDe);

/// <summary>Um alimento da fazenda, com o preço em uso em palavras ("R$ 0,15 o quilo, da compra de 20 de novembro"; nulo: sem preço).</summary>
public sealed record AlimentoNaListaDto(IngredienteComPreco Alimento, string? Preco, string Link);

/// <summary>Os alimentos do confinamento e os do catálogo para adicionar; <see cref="Envio"/>: o id novo para "Adicionar da lista".</summary>
public sealed record AlimentosDto(IReadOnlyList<AlimentoNaListaDto> Alimentos, IReadOnlyList<IngredienteCatalogo> ParaAdicionar, Guid Envio,
    bool SoLeitura, string? EmNomeDe);

/// <summary>Um preço informado do alimento, com o preço e o dia em palavras.</summary>
public sealed record PrecoDoAlimentoDto(PrecoIngrediente Preco, string PrecoTexto, string Dia);

/// <summary>Um produto do estoque para ligar ao alimento: o valor ("tipo|nome") e o texto.</summary>
public sealed record ProdutoDoAlimentoDto(string Valor, string Texto);

/// <summary>
/// Um alimento: o da fazenda (nulo: novo) com o do catálogo de onde veio, o preço em uso, os preços informados e o
/// histórico; os campos como a tela mostra; a <see cref="Versao"/> para corrigir ou o <see cref="Envio"/> para cadastrar;
/// <see cref="EnvioPreco"/> para o preço. <see cref="SoConsulta"/>: só leitura ou excluído.
/// </summary>
public sealed record AlimentoDto(Ingrediente? Atual, IngredienteCatalogo? DoCatalogo, string Titulo, string? Preco, IReadOnlyList<PrecoDoAlimentoDto> Precos,
    IReadOnlyList<AlteracaoDto> Historico, IReadOnlyList<ProdutoDoAlimentoDto> Produtos, string? Nome, ClasseIngrediente? Classe, bool NaoUsual,
    string? Ms, string? Pb, string? Ndt, string? Fdn, string? Ee, string? Laudo, string? Produto, DateTimeOffset? Versao, Guid? Envio, Guid EnvioPreco,
    DateOnly DataPreco, bool SoConsulta, string Voltar, DateOnly Hoje);

/// <summary>Um alimento no formulário da dieta: o campo do endereço (<c>p{id}</c>) e a parte digitada.</summary>
public sealed record AlimentoDaDietaDto(IngredienteComPreco Alimento, string Campo, string? Parte);

/// <summary>Quanto vai no cocho, como o produtor vai ler: por cabeça, no lote e o custo do dia (nulo sem preço).</summary>
public sealed record NoCochoDto(string PorCabeca, string? NoLote, string? Custo);

/// <summary>
/// Conferir uma dieta (só consulta): os alimentos, o que foi digitado, a conferência (nula: sem o peso ainda), quanto vai
/// no cocho e o link da dieta-exemplo do documento (nulo: falta algum dos alimentos dela na fazenda).
/// </summary>
public sealed record DietaDto(IReadOnlyList<AlimentoDaDietaDto> Alimentos, string? Peso, string? Cabecas, ModoConferencia Modo,
    ConferenciaDieta? Resultado, NoCochoDto? NoCocho, string? LinkExemplo, bool SoLeitura, string? EmNomeDe, LimitesDaDietaDto Limites);

/// <summary>
/// As faixas da dieta nos números do confinamento da fazenda (<c>ParametrosDieta</c> do protótipo), para a "Composição"
/// e o "Quanto vai por dia": consumo em % do peso, proteína, energia, fibra, gordura, volumoso, palma, ureia, caroço e
/// alimentos não usuais (em % da MS, salvo a ureia por trato, em g/kg do peso vivo).
/// </summary>
public sealed record LimitesDaDietaDto(decimal CmsPctPv, decimal PbMinPct, decimal PbMaxPct, decimal NdtMinPct, decimal NdtMaxPct, decimal FdnMinPct,
    decimal EeAvisoPct, decimal EeMaxPct, decimal VolumosoMinPct, decimal VolumosoMaxPct, decimal PalmaMaxPct, decimal FibrosoMinPctComPalma,
    decimal UreiaMaxPct, decimal UreiaGKgPvTratoMax, decimal TratosPorDia, decimal UreiaMaxParcelaPbPct, decimal CarocoMaxPct, decimal NaoUsualMaxPct)
{
    public static LimitesDaDietaDto De(ParametrosConfinamento p) => new(p.CmsPctPv, p.PbMinPct, p.PbMaxPct, p.NdtMinPct, p.NdtMaxPct, p.FdnMinPct,
        p.EeAvisoPct, p.EeMaxPct, p.VolumosoMinPct, p.VolumosoMaxPct, p.PalmaMaxPct, p.FibrosoMinPctComPalma, p.UreiaMaxPct, p.UreiaGKgPvTratoMax,
        p.TratosPorDia, p.UreiaMaxParcelaPbPct, p.CarocoMaxPct, p.NaoUsualMaxPct);
}
