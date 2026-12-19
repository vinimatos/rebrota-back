using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// Ajuste de lotação (item 2) e comida guardada (item 3): a demanda, os dias de pasto, a fração até a data-alvo, a faixa,
/// os avisos (data no passado, sem animais, pasto sem medida, lote sem peso ou no curral) e o descarte na frente.
/// </summary>
public sealed class AjusteLotacaoTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 8);
    /// <summary>
    /// Números redondos para a matemática da conta ficar fácil de conferir: consumo de 2,5% e fator de uso de 50% em todas
    /// as categorias e áreas (os padrões com fonte da Embrapa são testados em ParametrosPastoTestes).
    /// </summary>
    internal static readonly ParametrosPasto P = ParametrosPasto.Montar([
        .. CatalogoParametrosPasto.Categorias.Select((c, i) => new ValorParametroPasto(i + 1, CatalogoParametrosPasto.ChaveConsumo(c), 2.5m, null, "teste", DateTimeOffset.UnixEpoch)),
        .. CatalogoParametrosPasto.TiposComCapim.Select((t, i) => new ValorParametroPasto(100 + i, CatalogoParametrosPasto.ChaveUso(t), 50m, null, "teste", DateTimeOffset.UnixEpoch)),
    ]);

    // 10 bois de 400 kg: 10 × 400 × 2,5% = 100 kg de comida seca por dia
    private static LoteParaAjuste Bois(int cabecas = 10, decimal? peso = 400, bool curral = false, int improdutivos = 0, int abate = 0, string nome = "Bois") =>
        new(Guid.NewGuid(), nome, CategoriaLote.Boi, cabecas, peso, curral, improdutivos, abate);

    // 10 tarefas × 1.000 kg × 50% = 5.000 kg de capim que dá para usar
    private static PastoParaAjuste Pasto(decimal? kg = 1000, decimal tarefas = 10, TipoArea tipo = TipoArea.Pasto, string nome = "Manga") =>
        new(Guid.NewGuid(), nome, tipo, tarefas, kg);

    [Fact]
    public void Demanda_E_DiasDePasto_EmFaixa()
    {
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [], P, Hoje, null);
        Assert.Equal(100m, a.DemandaKgDia);
        Assert.Equal(5000m, a.CapimUtilKg);
        // 50 dias, com 25% para mais e para menos (para baixo, em dias inteiros)
        Assert.Equal(new Faixa(37, 62), a.DiasDePasto);
        Assert.Equal(new FaixaDeDatas(Hoje.AddDays(37), Hoje.AddDays(62)), a.AcabaOPasto);
        Assert.Null(a.Fracao);
        Assert.Empty(a.Problemas);
    }

    [Fact]
    public void Fracao_AteADataAlvo_AnimaisQueAguenta_E_Falta()
    {
        // 100 dias: precisa de 10.000 kg, tem 5.000 → metade (0,375 a 0,625)
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [], P, Hoje, Hoje.AddDays(100));
        Assert.Equal(100, a.DiasAteAlvo);
        Assert.Equal(new Faixa(0.375m, 0.625m), a.Fracao);
        Assert.Equal(new Faixa(3, 6), a.AnimaisQueAguenta);
        Assert.Equal(new Faixa(3750, 6250), a.FaltaKgSeco);
        Assert.False(a.Chega);
        // Pelo centro (0,5), sobram 5 dos 10
        Assert.Equal(5, Assert.Single(a.Sobras).Sobram);
    }

    [Fact]
    public void ComidaDeSobra_Chega_SemSobraNemFalta()
    {
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto(kg: 10000)], [], P, Hoje, Hoje.AddDays(100));
        Assert.True(a.Chega);
        Assert.Equal(new Faixa(10, 10), a.AnimaisQueAguenta);
        Assert.Equal(new Faixa(0, 0), a.FaltaKgSeco);
        Assert.Empty(a.Sobras);
    }

    [Fact]
    public void Reservas_DiasAMais_E_EfeitoNaFracao()
    {
        // Silagem: 3.000 kg × 31% = 930 kg seco = 9 dias a mais com 100 kg por dia
        var silagem = new ReservaParaAjuste(TipoSuplemento.Silagem, "Silagem", 3000, 31);
        Assert.Equal(930m, silagem.KgSeco);
        Assert.Equal(9, ServicoAjusteLotacao.DiasAMais(3000, 31, 100));
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [silagem], P, Hoje, Hoje.AddDays(100));
        Assert.Equal(9, Assert.Single(a.Reservas).DiasAMais);
        // Com a silagem: 5.930 kg ÷ 10.000 = 0,593 (só o pasto, 0,5)
        Assert.Equal(ServicoAjusteLotacao.EmFaixa(0.593m, 0.25m, inteiro: false), a.Fracao);
        Assert.Equal(new Faixa(0.375m, 0.625m), a.FracaoSoPasto);
        // Dias: 59,3 → 44 a 74
        Assert.Equal(new Faixa(44, 74), a.DiasComReservas);
    }

    [Fact]
    public void DiasAMais_SemDemanda_Zero()
    {
        Assert.Equal(0, ServicoAjusteLotacao.DiasAMais(3000, 31, 0));
        Assert.Equal(0, ServicoAjusteLotacao.DiasAMais(0, 31, 100));
    }

    [Fact]
    public void SoReservas_SemCapimMedido_ContaComAComidaGuardada()
    {
        var feno = new ReservaParaAjuste(TipoSuplemento.Feno, "Feno", 1000, 87.5m);
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto(kg: null)], [feno], P, Hoje, Hoje.AddDays(10));
        Assert.Contains(ProblemaDoAjuste.SemCapimMedido, a.Problemas);
        Assert.Null(a.DiasDePasto);
        Assert.Null(a.FracaoSoPasto);
        // 875 kg seco ÷ 100 = 8,75 dias → 6 a 10
        Assert.Equal(new Faixa(6, 10), a.DiasComReservas);
        Assert.NotNull(a.Fracao);
    }

    [Fact]
    public void Reservas_DoEstoque_PalmaSilagemFeno_ComAMateriaSecaDoCatalogo()
    {
        var ms = new Dictionary<string, decimal> { ["palma"] = 11, ["silagem_sorgo"] = 31, ["feno_buffel"] = 87.5m };
        SituacaoEstoque Estoque(TipoSuplemento tipo, decimal saldo) =>
            new(new ProdutoRacao(tipo, null), saldo, 0, null, null, NivelEstoque.Bom, null, "");
        var reservas = ServicoAjusteLotacao.Reservas(
            [Estoque(TipoSuplemento.Palma, 1000), Estoque(TipoSuplemento.Racao, 500), Estoque(TipoSuplemento.Feno, 0)], ms);
        var palma = Assert.Single(reservas);
        Assert.Equal(TipoSuplemento.Palma, palma.Tipo);
        Assert.Equal(110m, palma.KgSeco);
    }

    [Fact]
    public void Reservas_APalmaNoCampoEntraJunto_ComQuantoEDoCampo()
    {
        var ms = new Dictionary<string, decimal> { ["palma"] = 11 };
        // O estoque já soma o que resta no campo (20 t estimadas, 5 t cortadas): 15.000 kg do campo e 1.000 kg cortados
        var estoque = new SituacaoEstoque(new ProdutoRacao(TipoSuplemento.Palma, null), 16000, 0, null, null, NivelEstoque.Bom, null, "");
        var campo = new ReservaNoCampo(1, TipoReserva.Palma, "Palmal", null, null, 20, new(2026, 10, 1), 5000);
        var palma = Assert.Single(ServicoAjusteLotacao.Reservas([estoque], ms, [campo]));
        Assert.Equal((16000m, 1760m, 15000m), (palma.KgNatural, palma.KgSeco, palma.NoCampoKg));
        Assert.Equal(0m, Assert.Single(ServicoAjusteLotacao.Reservas([estoque], ms)).NoCampoKg);
    }

    [Fact]
    public void Demanda_SoDosLotesNoPastoComPeso()
    {
        var demanda = ServicoAjusteLotacao.Demanda([Bois(), Bois(curral: true), Bois(peso: null)], P);
        Assert.Equal(ServicoAjusteLotacao.Demanda([Bois()], P), demanda);
        Assert.True(demanda > 0);
    }

    [Fact]
    public void DataNoPassado_Avisa_SemFracao()
    {
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [], P, Hoje, Hoje);
        Assert.Contains(ProblemaDoAjuste.DataNoPassado, a.Problemas);
        Assert.Null(a.Fracao);
        Assert.Null(a.DiasAteAlvo);
        // Os dias de pasto continuam
        Assert.NotNull(a.DiasDePasto);
    }

    [Fact]
    public void SemAnimais_Avisa_SemConta()
    {
        var a = ServicoAjusteLotacao.Calcular([], [Pasto()], [], P, Hoje, Hoje.AddDays(30));
        Assert.Contains(ProblemaDoAjuste.SemAnimais, a.Problemas);
        Assert.Equal(0m, a.DemandaKgDia);
        Assert.Null(a.Fracao);
        Assert.Null(a.DiasDePasto);
    }

    [Fact]
    public void PastoSemMedida_FicaDeFora_ComAviso_NuncaZero()
    {
        var sem = Pasto(kg: null, nome: "Sem medida");
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto(), sem, Pasto(tipo: TipoArea.Represa, kg: null)], [], P, Hoje, null);
        Assert.Equal(sem, Assert.Single(a.PastosSemMedida));
        Assert.Single(a.PastosMedidos);
        Assert.Equal(5000m, a.CapimUtilKg);
        Assert.DoesNotContain(ProblemaDoAjuste.SemCapimMedido, a.Problemas);
    }

    [Fact]
    public void LoteSemPeso_E_NoCurral_FicamDeFora_ComAviso()
    {
        var semPeso = Bois(peso: null, nome: "Sem peso");
        var curral = Bois(curral: true, nome: "Curral");
        var a = ServicoAjusteLotacao.Calcular([Bois(), semPeso, curral], [Pasto()], [], P, Hoje, null);
        Assert.Equal(semPeso, Assert.Single(a.LotesSemPeso));
        Assert.Equal(curral, Assert.Single(a.LotesNoCurral));
        Assert.Equal(10, a.Cabecas);
        Assert.Equal(100m, a.DemandaKgDia);

        var soSemPeso = ServicoAjusteLotacao.Calcular([semPeso], [Pasto()], [], P, Hoje, null);
        Assert.Contains(ProblemaDoAjuste.SemPeso, soSemPeso.Problemas);
    }

    [Fact]
    public void Sobras_OsLotesComDescarteMarcadoVemPrimeiro()
    {
        var grande = Bois(cabecas: 40, nome: "A grande");
        var marcado = Bois(cabecas: 10, improdutivos: 2, nome: "Z marcado");
        var a = ServicoAjusteLotacao.Calcular([grande, marcado], [Pasto()], [], P, Hoje, Hoje.AddDays(100));
        Assert.Equal(["Z marcado", "A grande"], a.Sobras.Select(s => s.Lote.Nome));
        Assert.Equal(2, a.Improdutivos);
    }

    [Fact]
    public void Parametros_MudadosValemNaConta()
    {
        var p = ParametrosPasto.Montar([
            new ValorParametroPasto(1, CatalogoParametrosPasto.ChaveConsumo(CategoriaLote.Boi), 3m, null, "t", DateTimeOffset.UnixEpoch),
            new ValorParametroPasto(2, CatalogoParametrosPasto.ChaveUso(TipoArea.Pasto), 40m, null, "t", DateTimeOffset.UnixEpoch),
            new ValorParametroPasto(3, CatalogoParametrosPasto.ChaveMargem, 0m, null, "t", DateTimeOffset.UnixEpoch),
        ]);
        var a = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [], p, Hoje, null);
        Assert.Equal(120m, a.DemandaKgDia);
        Assert.Equal(4000m, a.CapimUtilKg);
        // Sem margem, a faixa vira um número só: 4.000 ÷ 120 = 33 dias
        Assert.Equal(new Faixa(33, 33), a.DiasDePasto);
    }

    [Fact]
    public void Resposta_DizerQuem_ExplicaOsAnimaisDaContaSemMudarAConta()
    {
        // 10 bois na conta; 5 no curral e 7 sem peso ficam de fora: o rebanho tem 22
        var a = ServicoAjusteLotacao.Calcular([Bois(), Bois(5, curral: true, nome: "Curral"), Bois(7, peso: null, nome: "Sem peso")], [Pasto()], [],
            P, Hoje, Hoje.AddDays(100));
        var tela = new ServicoTelaLotacao(Frases.Padrao);

        Assert.EndsWith("dos 10 animais que estão no pasto e têm peso (de 22 no rebanho).", tela.Resposta(a, dizerQuem: true).Frase);
        Assert.EndsWith("dos 10 animais.", tela.Resposta(a).Frase);
        Assert.Equal(tela.Resposta(a).Selo, tela.Resposta(a, dizerQuem: true).Selo);

        // Todos na conta: a frase não muda
        var todos = ServicoAjusteLotacao.Calcular([Bois()], [Pasto()], [], P, Hoje, Hoje.AddDays(100));
        Assert.Equal(tela.Resposta(todos).Frase, tela.Resposta(todos, dizerQuem: true).Frase);
    }
}

/// <summary>Os parâmetros do pasto (item 1): os padrões do pedido, o valor mais novo vale, a faixa aceita.</summary>
public sealed class ParametrosPastoTestes
{
    [Fact]
    public void Padroes_DoPedido_E_AGestacaoQueOAppJaUsava()
    {
        var p = ParametrosPasto.Padrao;
        // Embrapa (migration 0092): gado 2,7% (12 kg de matéria seca por unidade animal de 450 kg), cabras e ovelhas 4,8%
        Assert.Equal(0.027m, p.Consumo(CategoriaLote.Vaca));
        Assert.Equal(0.027m, p.Consumo(CategoriaLote.Bezerro));
        Assert.Equal(0.048m, p.Consumo(CategoriaLote.Cabra));
        Assert.Equal(0.048m, p.Consumo(CategoriaLote.Borrego));
        // Misto e outros (migration 0093): a taxa da unidade animal, com fonte, mas ainda provisória
        Assert.Equal(0.027m, p.Consumo(CategoriaLote.Misto));
        Assert.Equal(0.027m, p.Consumo(CategoriaLote.Outro));
        Assert.Equal(0.45m, p.FatorUso(TipoArea.Pasto));
        Assert.Equal(0.5m, p.FatorUso(TipoArea.Piquete));
        Assert.Equal(0.6m, p.FatorUso(TipoArea.Caatinga));
        Assert.Equal(0m, p.FatorUso(TipoArea.Represa));
        Assert.Equal(ServicoReproducao.Gestacao, p.Gestacao(Especie.Bovino));
        Assert.Equal(150, p.Gestacao(Especie.Caprino));
        Assert.Equal(150, p.Gestacao(Especie.Ovino));
        Assert.Equal(0.25m, p.Margem);
        // As gestações têm a fonte da Embrapa; só a margem segue provisória e sem fonte; misto e outros e o capim pela altura
        // (braquiária do Cerrado, migration 0104) têm fonte e seguem provisórios
        var misto = new[] { CategoriaLote.Misto, CategoriaLote.Outro }.Select(CatalogoParametrosPasto.ChaveConsumo)
            .Append(CatalogoParametrosPasto.ChaveCapimPorCm).Append(CatalogoParametrosPasto.ChaveCapimBase).ToHashSet();
        Assert.All(CatalogoParametrosPasto.Todos, x => Assert.Equal(x.Fonte is null || misto.Contains(x.Chave), x.Provisorio));
        Assert.All(misto, c => Assert.Contains("Embrapa", CatalogoParametrosPasto.Achar(c)!.Fonte));
        Assert.Contains("Embrapa", CatalogoParametrosPasto.Achar(CatalogoParametrosPasto.ChaveUso(TipoArea.Caatinga))!.Fonte);
    }

    [Fact]
    public void Montar_ValeOMaisNovo_ComFonteEProvisorio()
    {
        var chave = CatalogoParametrosPasto.ChaveMargem;
        var p = ParametrosPasto.Montar([
            new ValorParametroPasto(1, chave, 30m, null, "t", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            new ValorParametroPasto(2, chave, 20m, null, "t", new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), "Boletim", false),
        ]);
        Assert.Equal(0.2m, p.Margem);
        Assert.Equal("Boletim", p.Fonte(chave));
        Assert.False(p.Provisorio(chave));
        Assert.False(p.NoPadrao(chave));
        Assert.True(p.NoPadrao(CatalogoParametrosPasto.ChaveUso(TipoArea.Pasto)));
    }

    [Fact]
    public void ValidarValor_ForaDaFaixa()
    {
        var margem = CatalogoParametrosPasto.Achar(CatalogoParametrosPasto.ChaveMargem)!;
        Assert.Null(CatalogoParametrosPasto.ValidarValor(margem, 25));
        Assert.NotNull(CatalogoParametrosPasto.ValidarValor(margem, 81));
        Assert.NotNull(CatalogoParametrosPasto.ValidarValor(margem, -1));
    }
}

/// <summary>Nascimentos esperados pela estação de monta (item 5), com a gestação de cada espécie.</summary>
public sealed class NascimentosEsperadosTestes
{
    private static readonly EstacaoMonta Estacao = new(1, new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31));

    [Fact]
    public void PorEspecie_ComeçoEFimMaisAGestacao()
    {
        var n = ServicoReproducao.Nascimentos(Estacao, [CategoriaLote.Vaca, CategoriaLote.Novilha, CategoriaLote.Cabra, CategoriaLote.Boi],
            ParametrosPasto.Padrao);
        Assert.Equal(2, n.Count);
        var gado = n.Single(x => x.Especie == Especie.Bovino);
        Assert.Equal(288, gado.DiasDeGestacao);
        Assert.Equal(new DateOnly(2027, 10, 16), gado.De);
        Assert.Equal(new DateOnly(2028, 1, 13), gado.Ate);
        var cabras = n.Single(x => x.Especie == Especie.Caprino);
        Assert.Equal(new DateOnly(2027, 5, 31), cabras.De);
        Assert.Equal(new DateOnly(2027, 8, 28), cabras.Ate);
    }

    [Fact]
    public void Ovelhas_150Dias()
    {
        var n = Assert.Single(ServicoReproducao.Nascimentos(Estacao, [CategoriaLote.Ovelha, CategoriaLote.Carneiro], ParametrosPasto.Padrao));
        Assert.Equal(Especie.Ovino, n.Especie);
        Assert.Equal(Estacao.Inicio.AddDays(150), n.De);
        Assert.Equal(Estacao.Fim.AddDays(150), n.Ate);
    }

    [Fact]
    public void SemFemeasDeCria_Nada()
    {
        Assert.Empty(ServicoReproducao.Nascimentos(Estacao, [CategoriaLote.Boi, CategoriaLote.Bode, CategoriaLote.Misto], ParametrosPasto.Padrao));
    }

    [Fact]
    public void GestacaoMudada_MudaAData()
    {
        var p = ParametrosPasto.Montar([new ValorParametroPasto(1, CatalogoParametrosPasto.ChaveGestacao(Especie.Bovino), 290m, null, "t", DateTimeOffset.UnixEpoch)]);
        var n = Assert.Single(ServicoReproducao.Nascimentos(Estacao, [CategoriaLote.Vaca], p));
        Assert.Equal(Estacao.Inicio.AddDays(290), n.De);
    }

    [Fact]
    public void PartosPeloExame_SemParametro_ComOs288DaEmbrapa()
    {
        var exame = new DiagnosticoPrenhez(1, Guid.NewGuid(), 1, new DateOnly(2027, 5, 1), 10, 8, null, null, null);
        var partos = Assert.Single(ServicoReproducao.Partos(Estacao, [exame]));
        Assert.Equal(Estacao.Inicio.AddDays(288), partos.De);
        Assert.Equal(Estacao.Inicio.AddDays(290), Assert.Single(ServicoReproducao.Partos(Estacao, [exame], 290)).De);
    }
}
