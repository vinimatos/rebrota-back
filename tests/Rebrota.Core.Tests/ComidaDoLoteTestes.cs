using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>
/// As perguntas de um toque sobre a comida do lote e a conta do suplemento com a troca combinada. O caso do produtor:
/// o lote Bezerros come proteico-energético; o lote Garrotes come um resto de ração e vai passar para o proteico.
/// </summary>
public sealed class ComidaDoLoteTestes
{
    private static readonly DateOnly Hoje = new(2026, 12, 20);
    private static readonly Guid Bezerros = Guid.NewGuid();
    private static readonly Guid Garrotes = Guid.NewGuid();
    private static readonly ServicoComidaDoLote Regra = new();

    private static readonly Suplemento Proteico = new(1, TipoSuplemento.ProteicoEnergetico, null, 1m, 3m, Hoje.AddDays(-10), null);
    private static readonly Suplemento Racao = new(2, TipoSuplemento.Racao, null, 2m, null, Hoje.AddDays(-30), null);

    private static LoteParaAComida Lote(Guid id, string nome, int animais, bool soPasto = false, params Suplemento[] come) =>
        new(id, nome, animais, come, soPasto);

    private static IReadOnlyList<LoteParaAComida> Fazenda(bool soPasto = false, params Suplemento[] garrotesCome) =>
        [Lote(Bezerros, "Bezerros", 20, false, Proteico), Lote(Garrotes, "Garrotes", 30, soPasto, garrotesCome)];

    private static TrocaDeComida Troca(DateOnly perguntar, bool recusada = false, DateOnly? feita = null) =>
        new(10, Garrotes, Racao.Id, recusada ? null : TipoSuplemento.ProteicoEnergetico, null, recusada ? null : 1m, 3m, null, perguntar, feita);

    private static SituacaoEstoque Estoque(TipoSuplemento tipo, decimal saldo, decimal porDia, NivelEstoque nivel = NivelEstoque.Bom) =>
        new(new ProdutoRacao(tipo, null), saldo, porDia, porDia > 0 ? Hoje.AddDays((int)Math.Floor(saldo / porDia)) : null, null, nivel, null, "");

    [Fact]
    public void Lote_sem_nada_lancado_ganha_a_pergunta_com_o_suplemento_do_outro_lote_de_um_toque()
    {
        var perguntas = Regra.Perguntas(Fazenda(), [], [], Hoje);

        var p = Assert.Single(perguntas);
        Assert.Equal(TipoPerguntaComida.OQueCome, p.Tipo);
        Assert.Equal(Garrotes, p.LoteId);
        Assert.Equal("O que o lote Garrotes come no cocho hoje?", p.Pergunta);
        Assert.Collection(p.Opcoes,
            o =>
            {
                Assert.Equal(ServicoComidaDoLote.Respostas.Igual, o.Resposta);
                Assert.Equal(Proteico.Id, o.SuplementoId);
                Assert.StartsWith("Proteico", o.Texto);
                Assert.EndsWith(", o mesmo do lote Bezerros", o.Texto);
            },
            o => Assert.Equal(ServicoComidaDoLote.Respostas.Outra, o.Resposta),
            o => Assert.Equal(ServicoComidaDoLote.Respostas.SoPasto, o.Resposta));
    }

    [Fact]
    public void Lote_so_no_pasto_nao_e_perguntado()
    {
        Assert.Empty(Regra.Perguntas(Fazenda(soPasto: true), [], [], Hoje));
    }

    [Fact]
    public void Lote_na_racao_e_perguntado_se_passa_para_o_proteico_e_o_do_proteico_nao_e_perguntado_ao_contrario()
    {
        var perguntas = Regra.Perguntas(Fazenda(false, Racao), [], [], Hoje);

        var p = Assert.Single(perguntas);
        Assert.Equal(TipoPerguntaComida.Troca, p.Tipo);
        Assert.Equal(Garrotes, p.LoteId);
        Assert.Equal(Racao.Id, p.DepoisDe);
        Assert.Equal("O lote Garrotes come ração agora. Quando acabar, ele passa para outra comida?", p.Pergunta);
        Assert.Equal([ServicoComidaDoLote.Respostas.Trocar, ServicoComidaDoLote.Respostas.NaoTrocar], p.Opcoes.Select(o => o.Resposta));
        Assert.Equal(Proteico.Id, p.Opcoes[0].SuplementoId);
        Assert.Equal("Não, continua com ração", p.Opcoes[1].Texto);
    }

    [Fact]
    public void Troca_respondida_nao_e_perguntada_de_novo()
    {
        Assert.Empty(Regra.Perguntas(Fazenda(false, Racao), [Troca(Hoje, recusada: true)], [], Hoje));
        Assert.Empty(Regra.Perguntas(Fazenda(false, Racao), [Troca(Hoje.AddDays(7))], [], Hoje));
    }

    [Fact]
    public void Ja_passou_vem_quando_a_racao_acaba_pela_conta_e_nao_antes()
    {
        var troca = Troca(Hoje);
        Assert.Empty(Regra.Perguntas(Fazenda(false, Racao), [troca], [Estoque(TipoSuplemento.Racao, 600, 60)], Hoje));

        var p = Assert.Single(Regra.Perguntas(Fazenda(false, Racao), [troca], [Estoque(TipoSuplemento.Racao, 0, 60, NivelEstoque.Acabou)], Hoje));
        Assert.Equal(TipoPerguntaComida.Acabou, p.Tipo);
        Assert.Equal(troca.Id, p.TrocaId);
        Assert.StartsWith("O lote Garrotes já passou de ração para proteico", p.Pergunta);
        Assert.Equal("Pela conta do estoque, ração já deve ter acabado.", p.Ajuda);
        Assert.Equal([ServicoComidaDoLote.Respostas.Acabou, ServicoComidaDoLote.Respostas.AindaNao], p.Opcoes.Select(o => o.Resposta));
    }

    [Fact]
    public void Sem_o_estoque_da_racao_ja_passou_espera_a_data_combinada()
    {
        Assert.Empty(Regra.Perguntas(Fazenda(false, Racao), [Troca(Hoje.AddDays(1))], [], Hoje));
        var p = Assert.Single(Regra.Perguntas(Fazenda(false, Racao), [Troca(Hoje)], [], Hoje));
        Assert.Equal(TipoPerguntaComida.Acabou, p.Tipo);
    }

    [Fact]
    public void Troca_feita_ou_lote_ja_no_proteico_nao_pergunta_mais()
    {
        Assert.Empty(Regra.Perguntas(Fazenda(false, Proteico with { Id = 3 }), [Troca(Hoje)], [], Hoje));
        Assert.Empty(Regra.Perguntas(Fazenda(false, Proteico with { Id = 3 }), [Troca(Hoje, feita: Hoje)], [], Hoje));
    }

    [Fact]
    public void Primeira_pergunta_e_hoje_com_a_conta_da_racao_e_em_sete_dias_sem_ela()
    {
        Assert.Equal(Hoje, ServicoComidaDoLote.PrimeiraPergunta(Racao, [Estoque(TipoSuplemento.Racao, 600, 60)], Hoje));
        Assert.Equal(Hoje.AddDays(ServicoComidaDoLote.DiasParaPerguntarSemConta), ServicoComidaDoLote.PrimeiraPergunta(Racao, [], Hoje));
    }

    private static readonly IReadOnlyDictionary<Guid, (string Nome, int Quantidade)> Nomes =
        new Dictionary<Guid, (string, int)> { [Bezerros] = ("Bezerros", 20), [Garrotes] = ("Garrotes", 30) };

    private static readonly ConsumoRacao ConsumoProteico =
        new(new ProdutoRacao(TipoSuplemento.ProteicoEnergetico, null), 1m, 20, Hoje.AddDays(-10), null, Bezerros, Proteico.Id);

    private static readonly ConsumoRacao ConsumoRacao =
        new(new ProdutoRacao(TipoSuplemento.Racao, null), 2m, 30, Hoje.AddDays(-30), null, Garrotes, Racao.Id);

    [Fact]
    public void Garrotes_entram_no_proteico_quando_a_racao_acaba_e_a_conta_junta_os_dois_lotes()
    {
        // 1.000 kg de proteico: 20 kg/dia só com os Bezerros (50 dias). A ração acaba em 10 dias; dali em diante, 20 + 30 kg/dia.
        IReadOnlyList<SituacaoEstoque> estoque = [Estoque(TipoSuplemento.ProteicoEnergetico, 1000, 20), Estoque(TipoSuplemento.Racao, 600, 60)];

        var p = Assert.Single(ServicoComidaDoLote.Projecoes(estoque, [ConsumoProteico, ConsumoRacao], [Troca(Hoje)], Nomes, Hoje, _ => 1.0));

        Assert.Equal(["Bezerros"], p.ComemHoje);
        Assert.Equal(["Garrotes"], p.Lotes);
        Assert.Equal(10 + 800 / 50, p.Dias);
        Assert.Equal(Hoje.AddDays(26), p.Ate);
        Assert.StartsWith("Só com o lote Bezerros. Com o lote Garrotes comendo também: cerca de 26 dias, até ", Regra.Frase(p, Hoje));
        Assert.Equal("com o lote Garrotes também, cerca de 26 dias", Regra.FraseCurta(p));
    }

    [Fact]
    public void Na_linha_da_racao_a_frase_diz_para_onde_os_garrotes_vao()
    {
        IReadOnlyList<SituacaoEstoque> estoque = [Estoque(TipoSuplemento.ProteicoEnergetico, 1000, 20), Estoque(TipoSuplemento.Racao, 600, 60)];
        var p = Assert.Single(ServicoComidaDoLote.Projecoes(estoque, [ConsumoProteico, ConsumoRacao], [Troca(Hoje)], Nomes, Hoje, _ => 1.0));
        var racao = new ProdutoRacao(TipoSuplemento.Racao, null).NomeNaTela;

        Assert.True(p.Deixam(racao));
        Assert.False(p.Deixam(p.Produto));
        Assert.Matches("^Quando acabar, o lote Garrotes passa para proteico.+, que dá cerca de 26 dias com ele comendo também, até .+\\.$",
            Regra.Frase(p, Hoje, racao));
        Assert.StartsWith("depois o lote Garrotes passa para proteico", Regra.FraseCurta(p, racao));
        Assert.StartsWith("Só com o lote Bezerros.", Regra.Frase(p, Hoje, p.Produto));
    }

    [Fact]
    public void Sem_a_conta_da_racao_os_garrotes_entram_hoje()
    {
        IReadOnlyList<SituacaoEstoque> estoque = [Estoque(TipoSuplemento.ProteicoEnergetico, 1000, 20)];
        var p = Assert.Single(ServicoComidaDoLote.Projecoes(estoque, [ConsumoProteico, ConsumoRacao], [Troca(Hoje)], Nomes, Hoje, _ => 1.0));
        Assert.Equal(20, p.Dias);
    }

    [Fact]
    public void Troca_recusada_feita_ou_proteico_sem_estoque_nao_muda_a_conta()
    {
        IReadOnlyList<SituacaoEstoque> estoque = [Estoque(TipoSuplemento.ProteicoEnergetico, 1000, 20)];
        Assert.Empty(ServicoComidaDoLote.Projecoes(estoque, [ConsumoProteico], [Troca(Hoje, recusada: true)], Nomes, Hoje, _ => 1.0));
        Assert.Empty(ServicoComidaDoLote.Projecoes(estoque, [ConsumoProteico], [Troca(Hoje, feita: Hoje)], Nomes, Hoje, _ => 1.0));
        Assert.Empty(ServicoComidaDoLote.Projecoes([], [ConsumoProteico], [Troca(Hoje)], Nomes, Hoje, _ => 1.0));
    }
}
