using System.Globalization;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Api.Tests;

/// <summary>
/// Uma fazenda com um pouco de tudo, para chamar as rotas com dado de verdade: dois pastos, um lote de corte pesado, um
/// lote de leite, uma represa e chuva. Cada área migrada acrescenta aqui o que as rotas dela leem.
/// </summary>
public sealed class Cenario
{
    public required Guid Dono { get; init; }
    public required string LoginDono { get; init; }
    public required Guid Fazenda { get; init; }
    public required Guid Pasto { get; init; }
    public required Guid Caatinga { get; init; }
    public required Guid Lote { get; init; }
    public required Guid LoteLeite { get; init; }
    public required Guid Represa { get; init; }
    /// <summary>Um animal do lote de corte (brinco 101), pesado na balança.</summary>
    public required Guid Animal { get; init; }
    /// <summary>O leite de anteontem do lote de leite.</summary>
    public required long Leite { get; init; }
    /// <summary>Uma venda do leite.</summary>
    public required long VendaLeite { get; init; }
    /// <summary>Um "Isso bate?" do dono no pasto, com foto.</summary>
    public required long Retorno { get; init; }
    /// <summary>Uma medida da altura do capim no pasto, com foto.</summary>
    public required long MedidaCapim { get; init; }
    /// <summary>Uma vacina no lote de leite, com a próxima dose marcada e carência.</summary>
    public required long Saude { get; init; }
    /// <summary>Um remédio guardado na fazenda.</summary>
    public required long Remedio { get; init; }
    /// <summary>Uma compra de ração "Boi Forte" (1.000 kg por R$ 2.000).</summary>
    public required long Compra { get; init; }
    /// <summary>Uma reserva de palma no campo (40 t).</summary>
    public required long Reserva { get; init; }
    /// <summary>Um protocolo de adaptação "Ração da engorda" (duas semanas).</summary>
    public required long Protocolo { get; init; }
    /// <summary>Um custo fixo de energia (R$ 300 todo mês desde dois meses atrás).</summary>
    public required long Custo { get; init; }
    /// <summary>Uma despesa de remédio do lote de corte (R$ 80, três dias atrás).</summary>
    public required long Despesa { get; init; }
    /// <summary>Uma ida à fazenda de carro pelo caminho salvo (R$ 60, ontem).</summary>
    public required long Ida { get; init; }
    /// <summary>Um caminho salvo da ida à fazenda ("Sede do município", 25 km).</summary>
    public required long Caminho { get; init; }
    /// <summary>Dez cochos de 0,85 m no pasto, com um problema em aberto (dois rachados, com foto).</summary>
    public required long Estrutura { get; init; }
    /// <summary>O problema dos cochos, com foto.</summary>
    public required long Ocorrencia { get; init; }
    /// <summary>Um trator da fazenda.</summary>
    public required long Equipamento { get; init; }
    /// <summary>Uma balança nova planejada em "Melhorias e obras", com uma foto.</summary>
    public required long Melhoria { get; init; }
    /// <summary>Um curral novo em "Melhorias e obras", com a planta do projeto já lida (a leitura de exemplo).</summary>
    public required long ObraDeCurral { get; init; }
    /// <summary>A foto da balança.</summary>
    public required long FotoDaObra { get; init; }
    /// <summary>Um curral vazio de 20 m × 10 m, com 15 m de cocho e 10 m × 5 m de sombra, bebendo na represa.</summary>
    public required Guid Curral { get; init; }
    /// <summary>O milho moído do catálogo, adicionado aos alimentos do confinamento, com o preço de R$ 1,20 o quilo.</summary>
    public required long Alimento { get; init; }
    /// <summary>Uma engorda planejada dos garrotes no curral da sede: entra hoje com 280 kg, sai com 400 kg, só milho na terminação.</summary>
    public required Guid Engorda { get; init; }
    /// <summary>Um relatório do CAR que um técnico mandou ao dono, aceito nesta fazenda.</summary>
    public required long RelatorioCar { get; init; }
    /// <summary>Um agente de crédito que o dono deixou ver os dados da fazenda (as partes de sempre, por 90 dias).</summary>
    public required long AutorizacaoDados { get; init; }
    public required DateOnly Hoje { get; init; }

    public static async Task<Cenario> MontarAsync(ApiDeTeste api)
    {
        var (dono, login) = await api.PessoaAsync();
        var (fazenda, pasto, caatinga) = await api.FazendaAsync(dono);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Bahia")).DateTime);
        var gado = new RepositorioGado(api.Fabrica);
        var lote = await gado.CriarAsync(fazenda, "Garrotes", CategoriaLote.Garrote, 30, 280, pasto, hoje.AddDays(-60));
        await gado.RegistrarPesagemAsync(lote, hoje.AddDays(-30), 290, 30, dono);
        await gado.RegistrarPesagemAsync(lote, hoje.AddDays(-1), 305, 30, dono);
        var loteLeite = await gado.CriarAsync(fazenda, "Vacas de leite", CategoriaLote.Vaca, 12, 420, caatinga, hoje.AddDays(-30), FinalidadeLote.Leite);
        var repositorioLeite = new RepositorioLeite(api.Fabrica);
        await repositorioLeite.LancarAsync(fazenda, loteLeite, hoje.AddDays(-2), 96, 12, dono);
        var leite = (await repositorioLeite.DoDiaAsync(loteLeite, hoje.AddDays(-2)))!.Id;
        await repositorioLeite.LancarVendaAsync(fazenda, hoje.AddDays(-1), 900, 2250, "Laticínio da serra", dono);
        var vendaLeite = (await repositorioLeite.VendasAsync(fazenda))[0].Venda.Id;
        var animais = new RepositorioAnimais(api.Fabrica);
        var animal = await animais.CriarAsync(fazenda, lote, "101", SexoAnimal.Macho, "Nelore", hoje.AddYears(-2), dono)
            ?? throw new InvalidOperationException("Animal não gravou.");
        await animais.PesarAsync(fazenda, animal, hoje.AddDays(-1), 310, MetodoPesagem.Balanca, dono);
        var saude = new RepositorioSaude(api.Fabrica);
        await saude.RegistrarAsync(fazenda, loteLeite, TipoSaude.Vacina, hoje.AddDays(-5), "Aftosa", "5 ml", 30, 150, null, hoje.AddDays(20), dono,
            carenciaDias: 30);
        var evento = (await saude.EventosAsync(fazenda))[0].Id;
        await saude.RegistrarRemedioAsync(fazenda, "Ivermectina", "1 frasco", hoje.AddDays(10), dono);
        var remedio = (await saude.RemediosAsync(fazenda))[0].Id;
        var estoque = new RepositorioEstoque(api.Fabrica);
        await estoque.RegistrarCompraAsync(fazenda, new ProdutoRacao(TipoSuplemento.Racao, "Boi Forte"), 1000, 2000, hoje.AddDays(-7), dono);
        var compra = (await estoque.MovimentosAsync(fazenda)).Single(m => m.Tipo == TipoMovimento.Compra).Id;
        var campo = new RepositorioVendaEComida(api.Fabrica);
        await campo.CriarReservaAsync(fazenda, TipoReserva.Palma, "Palmal da sede", null, 40, hoje.AddDays(-30), dono);
        var reserva = (await campo.ReservasAsync(fazenda))[0].Id;
        var protocolo = await new RepositorioProtocolo(api.Fabrica).CriarAsync(fazenda, "Ração da engorda", FaseProtocolo.Engorda,
            [new SemanaProtocolo(1, 0.3m, 0.5m), new SemanaProtocolo(2, 0.8m, 0.8m)], dono) ?? throw new InvalidOperationException("Protocolo não gravou.");
        var custos = new RepositorioCustos(api.Fabrica);
        await custos.LancarAsync(fazenda, CategoriaCusto.Energia, "Conta de luz", 300, new DateOnly(hoje.Year, hoje.Month, 1).AddMonths(-2), true, dono);
        var custo = (await custos.LancamentosAsync(fazenda))[0].Custo.Id;
        var despesas = new RepositorioDespesas(api.Fabrica);
        await despesas.LancarAsync(fazenda, CategoriaDespesa.Medicamentos, "Vermífugo", 80, hoje.AddDays(-3), lote, dono);
        var caminho = await new RepositorioDeslocamento(api.Fabrica).SalvarTrajetoAsync(fazenda, "Sede do município", 25, dono);
        await despesas.LancarViagemAsync(fazenda, new ViagemPronta(60, new Viagem(MeioDaViagem.Carro, TrajetoId: caminho.Id, Origem: caminho.Origem, Km: 50,
            ValorDeclarado: true), null), hoje.AddDays(-1), dono, null);
        var lancadas = await despesas.ListarAsync(fazenda);
        var despesa = lancadas.Single(d => !d.Despesa.EhDeslocamento).Despesa.Id;
        var ida = lancadas.Single(d => d.Despesa.EhDeslocamento).Despesa.Id;
        var manutencao = new RepositorioManutencao(api.Fabrica);
        var estrutura = await manutencao.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos do pasto", pasto, null, null, dono,
            medidas: new MedidasEstrutura(10, 0.85m));
        await manutencao.RegistrarOcorrenciaAsync(fazenda, estrutura, TipoOcorrencia.Problema, hoje.AddDays(-2), "Dois rachados", null, null,
            new FotoRetorno("image/jpeg", FotoDeTeste), dono, quantidade: 2);
        var ocorrencia = (await manutencao.OcorrenciasAsync(fazenda))[0].Id;
        var equipamento = await new RepositorioDeslocamento(api.Fabrica).CadastrarEquipamentoAsync(fazenda, "Trator", TipoEquipamento.Trator, Combustivel.Diesel,
            8, dono) ?? throw new InvalidOperationException("Equipamento não gravou.");
        var melhorias = new RepositorioMelhorias(api.Fabrica);
        var melhoria = await melhorias.CriarAsync(fazenda, TipoMelhoria.Balanca, "Balança nova", dono, null);
        await melhorias.GuardarFotoAsync(fazenda, melhoria, new FotoRetorno("image/jpeg", FotoDeTeste), "Onde vai ficar", dono, null);
        var fotoDaObra = (await melhorias.FotosAsync(fazenda, melhoria))[0].Id;
        var obraDeCurral = await melhorias.CriarAsync(fazenda, TipoMelhoria.Curral, "Curral novo", dono, null);
        var plantas = new RepositorioPlantas(api.Fabrica);
        var planta = await plantas.GuardarAsync(fazenda, obraDeCurral, "image/jpeg", FotoDeTeste, "planta.jpg", dono, null)
            ?? throw new InvalidOperationException("Planta não gravou.");
        await plantas.LidaAsync(planta.Id, LeitorDePlantaDeTeste.Exemplo, "leitor-de-teste");
        var represa = Guid.NewGuid();
        await new RepositorioAgua(api.Fabrica).CadastrarAsync(fazenda, represa, "Represa do meio", pasto, 1500, 2.5m, 70, hoje.AddDays(-3), dono);
        await new RepositorioChuva(api.Fabrica).GravarChuvaAsync(fazenda, "chirps_v3_sat",
            [new ChuvaDia(hoje.AddDays(-20), 12), new ChuvaDia(hoje.AddDays(-10), 25.5)]);
        await new RepositorioChuva(api.Fabrica).GravarPluviometroAsync(fazenda, hoje.AddDays(-10), 22);
        var retornos = new RepositorioRetornos(api.Fabrica);
        var retorno = await retornos.ResponderAsync(pasto, dono, hoje, RespostaRetorno.NaoBate);
        await retornos.ComplementarAsync(retorno, pasto, dono, "O capim está mais alto.", new FotoRetorno("image/jpeg", FotoDeTeste));
        var medida = await new RepositorioCapim(api.Fabrica).RegistrarMedidaAsync(pasto, hoje.AddDays(-1), AlturaCapim.Joelho, lote,
            new FotoRetorno("image/jpeg", FotoDeTeste), dono) ?? throw new InvalidOperationException("Medida do capim não gravou.");
        var curral = await new RepositorioCurrais(api.Fabrica).CadastrarAsync(fazenda,
            new CurralNovo("Curral da sede", 20, 10, 15, false, 10, 5, represa, null, null), dono);
        var ingredientes = new RepositorioIngredientes(api.Fabrica);
        var alimento = (await ingredientes.AdicionarDoCatalogoAsync(fazenda, "milho_moido", dono, null)).Id
            ?? throw new InvalidOperationException("Alimento não entrou.");
        await ingredientes.GravarPrecoAsync(fazenda, alimento, 1.2m, hoje.AddDays(-5), dono, null);
        var engorda = (await new RepositorioCiclos(api.Fabrica).CadastrarAsync(fazenda,
                new DadosCiclo("Garrotes no curral", lote, curral, ModalidadeCiclo.Terminacao, CategoriaCotacao.BoiGordo, 30, 280, hoje, 1.2m, 400, null,
                    null, null, null, null),
                [new FaseDoCiclo(FaseDieta.Terminacao, null, [new ItemDaFase(alimento, 100)])], dono)).Id
            ?? throw new InvalidOperationException("Engorda não entrou.");
        var (tecnico, _) = await api.PessoaAsync(Perfil.Tecnico);
        var (agente, _) = await api.PessoaAsync(Perfil.Credito);
        var consulta = await new RepositorioConsultaCar(api.Fabrica).GravarAsync(tecnico,
            new ImovelSicar("BA-2917706-1A2B3C4D5E6F7A8B9C0D1E2F3A4B5C6D", "AT", null, 25, "Jacobina", 2917706, 0.4m, "IRU", null, null,
                """{"type":"Polygon","coordinates":[[[-40.0,-12.0],[-39.99,-12.0],[-39.99,-11.99],[-40.0,-11.99],[-40.0,-12.0]]]}""", "{}"),
            Bioma.Caatinga, new SituacoesConsulta(SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, SituacaoFonte.Ok, 2019), [], [],
            new ComplementoConsulta());
        var envios = new RepositorioEnvioCar(api.Fabrica);
        await envios.EnviarAsync(consulta, tecnico, Guid.NewGuid(), dono, null);
        var relatorioCar = (await envios.DaConsultaAsync(consulta)).Single().Id;
        if (!await envios.AceitarAsync(relatorioCar, dono, fazenda)) throw new InvalidOperationException("Relatório do CAR não foi aceito.");
        var autorizacao = await new RepositorioAutorizacaoDados(api.Fabrica).AutorizarAsync(dono, fazenda, agente, ServicoAutorizacaoDados.PartesPadrao,
            ServicoAutorizacaoDados.ValidaAte(hoje), Guid.NewGuid());
        return new Cenario
        {
            Dono = dono, LoginDono = login, Fazenda = fazenda, Pasto = pasto, Caatinga = caatinga, Lote = lote, LoteLeite = loteLeite,
            Leite = leite, VendaLeite = vendaLeite, Animal = animal, Saude = evento, Remedio = remedio, Compra = compra, Reserva = reserva, Protocolo = protocolo,
            Custo = custo, Despesa = despesa, Ida = ida, Caminho = caminho.Id, Estrutura = estrutura,
            Ocorrencia = ocorrencia, Equipamento = equipamento, Melhoria = melhoria, ObraDeCurral = obraDeCurral,
            FotoDaObra = fotoDaObra, Curral = curral, Alimento = alimento, Engorda = engorda, RelatorioCar = relatorioCar, AutorizacaoDados = autorizacao, Represa = represa, Retorno = retorno, MedidaCapim = medida, Hoje = hoje,
        };
    }

    /// <summary>Os primeiros bytes de um JPEG: basta para a foto ir e voltar.</summary>
    public static readonly byte[] FotoDeTeste = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];

    /// <summary>O valor de cada parâmetro de rota nas rotas de leitura.</summary>
    public string Valor(string parametro) => parametro switch
    {
        "fazendaId" => Fazenda.ToString(),
        "areaId" => Pasto.ToString(),
        "loteId" => Lote.ToString(),
        "loteLeiteId" => LoteLeite.ToString(),
        "lancamentoId" => Leite.ToString(CultureInfo.InvariantCulture),
        "vendaLeiteId" => VendaLeite.ToString(CultureInfo.InvariantCulture),
        "represaId" => Represa.ToString(),
        "animalId" => Animal.ToString(),
        "eventoId" => Saude.ToString(CultureInfo.InvariantCulture),
        "remedioId" => Remedio.ToString(CultureInfo.InvariantCulture),
        "tipo" => "compra",
        "movimentoId" => Compra.ToString(CultureInfo.InvariantCulture),
        "reservaId" => Reserva.ToString(CultureInfo.InvariantCulture),
        "protocoloId" => Protocolo.ToString(CultureInfo.InvariantCulture),
        "custoId" => Custo.ToString(CultureInfo.InvariantCulture),
        "despesaId" => Despesa.ToString(CultureInfo.InvariantCulture),
        "idaId" => Ida.ToString(CultureInfo.InvariantCulture),
        "caminhoId" => Caminho.ToString(CultureInfo.InvariantCulture),
        "estruturaId" => Estrutura.ToString(CultureInfo.InvariantCulture),
        "ocorrenciaId" => Ocorrencia.ToString(CultureInfo.InvariantCulture),
        "equipamentoId" => Equipamento.ToString(CultureInfo.InvariantCulture),
        "melhoriaId" => Melhoria.ToString(CultureInfo.InvariantCulture),
        "obraDeCurralId" => ObraDeCurral.ToString(CultureInfo.InvariantCulture),
        "fotoDaObraId" => FotoDaObra.ToString(CultureInfo.InvariantCulture),
        "curralId" => Curral.ToString(),
        "cicloId" => Engorda.ToString(),
        "envioId" => RelatorioCar.ToString(CultureInfo.InvariantCulture),
        "autorizacaoId" => AutorizacaoDados.ToString(CultureInfo.InvariantCulture),
        "documento" => "car",
        "alimentoId" => Alimento.ToString(CultureInfo.InvariantCulture),
        "data" => Hoje.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        "retornoId" => Retorno.ToString(CultureInfo.InvariantCulture),
        "fotoId" => MedidaCapim.ToString(CultureInfo.InvariantCulture),
        "de" => "medida",
        "analiseId" or "modeloId" or "membroId" or "conferenciaId" or "estacaoId" or "exameId" or "vedacaoId" or "pesagemId" or "escoreId" or "suplementoId" or "itemId" or "medidaId" or "cenarioId" or "precoId" => "1",
        "chave" => CatalogoParametros.Todos[0].Chave,
        "divisaoId" => Guid.Empty.ToString(),
        "passo" => "pesagem",
        _ => throw new InvalidOperationException($"Parâmetro de rota sem valor no cenário: {parametro}. Acrescente em Cenario.Valor."),
    };
}
