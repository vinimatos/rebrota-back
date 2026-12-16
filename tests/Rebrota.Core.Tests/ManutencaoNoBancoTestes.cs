using Dapper;
using Npgsql;
using Rebrota.Core.Dados;
using Rebrota.Core.Dominio;
using Rebrota.Core.Servicos;

namespace Rebrota.Core.Tests;

/// <summary>Manutenção no banco: ponto dentro da fazenda, envio repetido, foto e nada se apaga.</summary>
public sealed class ManutencaoNoBancoTestes(BancoDeTeste banco) : IClassFixture<BancoDeTeste>
{
    private RepositorioManutencao Repositorio => new(banco.Fabrica);

    private async Task<(Guid Usuario, Guid Fazenda)> CriarAsync()
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var usuario = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO usuario (nome, login, senha_hash, perfil) VALUES ('Cássio', @login, 'x', 'produtor') RETURNING id",
            new { login = Guid.NewGuid().ToString("N") });
        var fazenda = await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO fazenda (nome, municipio, uf, usuario_id, geom)
            VALUES ('Campo Formoso', 'Jacobina', 'BA', @usuario, ST_GeomFromText('MULTIPOLYGON(((-41.71 -12.51,-41.69 -12.51,-41.69 -12.49,-41.71 -12.49,-41.71 -12.51)))', 4674))
            RETURNING id
            """, new { usuario });
        return (usuario, fazenda);
    }

    [FatoComBanco]
    public async Task Estrutura_PontoDentroDaFazenda_EMesmoEnvioDevolveAMesma()
    {
        var (usuario, fazenda) = await CriarAsync();
        var envio = Guid.NewGuid();
        var id = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bomba, " Bomba do poço ", null, -12.50, -41.70, usuario, envio);
        Assert.Equal(id, await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bomba, "Bomba do poço", null, -12.50, -41.70, usuario, envio));
        var e = Assert.Single(await Repositorio.EstruturasAsync(fazenda));
        Assert.Equal(("Bomba do poço", -12.50, -41.70), (e.Nome, Math.Round(e.Latitude!.Value, 2), Math.Round(e.Longitude!.Value, 2)));
        // Longe da fazenda: o banco recusa
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cocho", null, -12.0, -41.0, usuario));
    }

    [FatoComBanco]
    public async Task Estrutura_Colchete_GravaEVolta()
    {
        var (usuario, fazenda) = await CriarAsync();
        await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Colchete, "Colchete da manga", null, null, null, usuario);
        var e = Assert.Single(await Repositorio.EstruturasAsync(fazenda));
        Assert.Equal((TipoEstrutura.Colchete, "Colchete da manga"), (e.Tipo, e.Nome));
    }

    [FatoComBanco]
    public async Task Estrutura_QuantidadeEMedidas_GravaCorrige_EBancoRecusaForaDoTipo()
    {
        var (usuario, fazenda) = await CriarAsync();
        var cocho = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos de tonel", null, null, null, usuario, null, new(12, 0.85m));
        var bomba = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bomba, "Bomba", null, null, null, usuario);
        var lista = await Repositorio.EstruturasAsync(fazenda);
        Assert.Equal((12, 10.2m), (lista.Single(e => e.Id == cocho).Quantidade, lista.Single(e => e.Id == cocho).MetrosDeCocho));
        // Sem medida: vale uma
        Assert.Equal(MedidasEstrutura.Uma, lista.Single(e => e.Id == bomba).Medidas);

        Assert.True(await Repositorio.AtualizarEstruturaAsync(fazenda, cocho, " Cochos de tonel novos ", new(34, 0.9m)));
        var corrigido = (await Repositorio.EstruturasAsync(fazenda)).Single(e => e.Id == cocho);
        Assert.Equal(("Cochos de tonel novos", 34, 30.6m), (corrigido.Nome, corrigido.Quantidade, corrigido.MetrosDeCocho));

        // O banco guarda a regra do tipo: bomba não se conta; comprimento só no cocho, litros só no bebedouro, metros só na cerca
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.AtualizarEstruturaAsync(fazenda, bomba, "Bomba", new(2)));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.AtualizarEstruturaAsync(fazenda, bomba, "Bomba", new(1, 1m)));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.AtualizarEstruturaAsync(fazenda, cocho, "Cochos", new(2, null, 500)));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.AtualizarEstruturaAsync(fazenda, cocho, "Cochos", new(2, null, null, 800)));
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.AtualizarEstruturaAsync(fazenda, cocho, "Cochos", new(0)));
        // Estrutura de outra fazenda ou tirada da lista não se corrige
        var (_, outra) = await CriarAsync();
        Assert.False(await Repositorio.AtualizarEstruturaAsync(outra, cocho, "Cochos", new(1)));
        await Repositorio.DesativarEstruturaAsync(fazenda, cocho, usuario);
        Assert.False(await Repositorio.AtualizarEstruturaAsync(fazenda, cocho, "Cochos", new(1)));
    }

    [FatoComBanco]
    public async Task Ocorrencia_ComFoto_EnvioRepetido_ENaoSeApaga()
    {
        var (usuario, fazenda) = await CriarAsync();
        var estrutura = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bebedouro, "Bebedouro", null, null, null, usuario);
        var envio = Guid.NewGuid();
        var dia = new DateOnly(2026, 11, 18);
        Assert.True(await Repositorio.RegistrarOcorrenciaAsync(fazenda, estrutura, TipoOcorrencia.Problema, dia, "Boia vazando", null, null,
            new FotoRetorno("image/jpeg", [1, 2, 3]), usuario, envio));
        Assert.False(await Repositorio.RegistrarOcorrenciaAsync(fazenda, estrutura, TipoOcorrencia.Problema, dia, "Boia vazando", null, null, null, usuario, envio));
        var o = Assert.Single(await Repositorio.OcorrenciasAsync(fazenda));
        Assert.True(o.TemFoto);
        Assert.Equal([1, 2, 3], (await Repositorio.FotoAsync(fazenda, o.Id))!.Conteudo);
        Assert.True(await Repositorio.ExcluirOcorrenciaAsync(fazenda, o.Id, usuario));
        Assert.Empty(await Repositorio.OcorrenciasAsync(fazenda));
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM ocorrencia_estrutura WHERE id = @id", new { id = o.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM estrutura WHERE id = @estrutura", new { estrutura }));
        Assert.True(await Repositorio.DesativarEstruturaAsync(fazenda, estrutura, usuario));
        Assert.Empty(await Repositorio.EstruturasAsync(fazenda));
    }

    [FatoComBanco]
    public async Task Medicao_GuardaHistorico_ResumoEhAMaisRecente_EnvioRepetidoNaoDuplica()
    {
        var (usuario, fazenda) = await CriarAsync();
        var cisterna = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cisterna, "Cisterna da casa", null, null, null, usuario);
        var envio = Guid.NewGuid();
        Assert.True(await Repositorio.SalvarAguaAsync(fazenda, cisterna, 16000, new MedicaoNova(100, new DateOnly(2026, 11, 1), MetodoMedicao.Olhado, usuario, null), []));
        Assert.True(await Repositorio.SalvarAguaAsync(fazenda, cisterna, 16000, new MedicaoNova(50, new DateOnly(2026, 11, 18), MetodoMedicao.Regua, usuario, envio), []));
        // O celular reenviou o mesmo formulário: não grava outra
        Assert.False(await Repositorio.SalvarAguaAsync(fazenda, cisterna, 16000, new MedicaoNova(50, new DateOnly(2026, 11, 18), MetodoMedicao.Regua, usuario, envio), []));
        // Chegou depois uma medição de um dia anterior (lançada sem sinal): entra no histórico, mas não vira a de hoje
        Assert.True(await Repositorio.SalvarAguaAsync(fazenda, cisterna, 16000, new MedicaoNova(75, new DateOnly(2026, 11, 10), MetodoMedicao.Olhado, usuario, null), []));
        // Só a capacidade e o fundo: nenhuma medição nova
        Assert.False(await Repositorio.SalvarAguaAsync(fazenda, cisterna, 18000, null, [], fundoPct: 10));

        var medicoes = await Repositorio.MedicoesAsync(fazenda, cisterna);
        Assert.Equal([50, 75, 100], medicoes.Select(m => m.NivelPct));
        Assert.Equal((MetodoMedicao.Regua, "Cássio"), (medicoes[0].Metodo, medicoes[0].Quem));
        var e = Assert.Single(await Repositorio.EstruturasAsync(fazenda));
        Assert.Equal((18000, 50, new DateOnly(2026, 11, 18), 10), (e.CapacidadeLitros!.Value, e.NivelPct!.Value, e.NivelEm!.Value, e.FundoPct!.Value));

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE medicao_agua SET nivel_pct = 10 WHERE estrutura_id = @cisterna", new { cisterna }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM medicao_agua WHERE estrutura_id = @cisterna", new { cisterna }));
    }

    [FatoComBanco]
    public async Task CarroPipa_ComNivelViraMedicao_EnvioRepetidoNaoDuplica_SoSeExclui()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, outra) = await CriarAsync();
        var cisterna = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cisterna, "Cisterna da casa", null, null, null, usuario);
        var poco = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Poco, "Poço", null, null, null, usuario);
        var envio = Guid.NewGuid();
        var pipa = new CarroPipaNovo(new DateOnly(2026, 11, 18), 16000, 350m, 100, usuario, envio);
        Assert.True(await Repositorio.RegistrarCarroPipaAsync(fazenda, cisterna, pipa));
        // O celular reenviou o mesmo formulário: nem o carro-pipa nem a medição entram de novo
        Assert.False(await Repositorio.RegistrarCarroPipaAsync(fazenda, cisterna, pipa));
        // Sem o nível de depois: só o carro-pipa
        Assert.True(await Repositorio.RegistrarCarroPipaAsync(fazenda, cisterna, new CarroPipaNovo(new DateOnly(2026, 11, 25), 8000, null, null, usuario, null)));

        var pipas = await Repositorio.CarrosPipaAsync(fazenda, cisterna);
        Assert.Equal([8000, 16000], pipas.Select(p => p.Litros));
        Assert.Equal((350m, "Cássio"), (pipas[1].Valor!.Value, pipas[1].Quem));
        var medicao = Assert.Single(await Repositorio.MedicoesAsync(fazenda, cisterna));
        Assert.Equal((100, new DateOnly(2026, 11, 18), MetodoMedicao.Olhado), (medicao.NivelPct, medicao.Data, medicao.Metodo));
        Assert.Equal(100, Assert.Single(await Repositorio.EstruturasAsync(fazenda), e => e.Id == cisterna).NivelPct);

        // Poço não se enche de carro-pipa; cisterna de outra fazenda: nada é gravado
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.RegistrarCarroPipaAsync(fazenda, poco, pipa with { Envio = null }));
        Assert.False(await Repositorio.RegistrarCarroPipaAsync(outra, cisterna, pipa with { Envio = null }));

        // Exclusão lógica, uma vez só; a medição que veio junto fica
        Assert.False(await Repositorio.ExcluirCarroPipaAsync(fazenda, poco, pipas[1].Id, usuario));
        Assert.True(await Repositorio.ExcluirCarroPipaAsync(fazenda, cisterna, pipas[1].Id, usuario));
        Assert.False(await Repositorio.ExcluirCarroPipaAsync(fazenda, cisterna, pipas[1].Id, usuario));
        Assert.Equal(8000, Assert.Single(await Repositorio.CarrosPipaAsync(fazenda)).Litros);
        Assert.Single(await Repositorio.MedicoesAsync(fazenda, cisterna));

        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE carro_pipa SET litros = 1000 WHERE estrutura_id = @cisterna", new { cisterna }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM carro_pipa WHERE estrutura_id = @cisterna", new { cisterna }));
    }

    [FatoComBanco]
    public async Task Medicao_SoEmCisternaOuCaixaDaguaDaMesmaFazenda()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, outra) = await CriarAsync();
        var poco = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Poco, "Poço", null, null, null, usuario);
        var caixa = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, usuario);
        var medicao = new MedicaoNova(25, new DateOnly(2026, 11, 18), MetodoMedicao.Olhado, usuario, null);
        await Assert.ThrowsAsync<PostgresException>(() => Repositorio.SalvarAguaAsync(fazenda, poco, null, medicao, []));
        // Estrutura de outra fazenda: nada é gravado
        Assert.False(await Repositorio.SalvarAguaAsync(outra, caixa, null, medicao, []));
        Assert.True(await Repositorio.SalvarAguaAsync(fazenda, caixa, null, medicao, []));
        Assert.Single(await Repositorio.MedicoesAsync(fazenda, caixa));
    }

    [FatoComBanco]
    public async Task Reserva_DaMesmaFazenda_ELimpaQuandoViraAPrincipal()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (outroUsuario, outra) = await CriarAsync();
        var caixa = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.CaixaDagua, "Caixa", null, null, null, usuario);
        var cisterna = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cisterna, "Cisterna", null, null, null, usuario);
        var bomba = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bomba, "Bomba", null, null, null, usuario);
        var deFora = await Repositorio.CriarEstruturaAsync(outra, TipoEstrutura.Cisterna, "Cisterna de lá", null, null, null, outroUsuario);
        await using var c = await banco.Fabrica.AbrirAsync();
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade, estrutura_agua_id) VALUES (@fazenda, 'Garrotes', 'garrote', 20, @caixa) RETURNING id",
            new { fazenda, caixa });
        var agua = new RepositorioAgua(banco.Fabrica);

        var naCaixa = new FonteDoLote(null, caixa);
        Assert.True(await agua.DefinirAguaDoLoteAsync(fazenda, lote, naCaixa, new FonteDoLote(null, cisterna)));
        Assert.Equal((null, cisterna), (await agua.ReservasAsync(fazenda))[lote]);
        // Bomba não é fonte de água; cisterna de outra fazenda também não serve
        await Assert.ThrowsAsync<PostgresException>(() => agua.DefinirAguaDoLoteAsync(fazenda, lote, naCaixa, new FonteDoLote(null, bomba)));
        await Assert.ThrowsAsync<PostgresException>(() => agua.DefinirAguaDoLoteAsync(fazenda, lote, naCaixa, new FonteDoLote(null, deFora)));
        // Lote de outra fazenda: nada muda
        Assert.False(await agua.DefinirAguaDoLoteAsync(outra, lote, naCaixa, new FonteDoLote(null, deFora)));
        // O lote passou a beber na cisterna (marcado na fonte): a reserva igual à principal some sozinha
        await Repositorio.SalvarAguaAsync(fazenda, cisterna, 16000, null, [lote]);
        Assert.Empty(await agua.ReservasAsync(fazenda));
    }

    [FatoComBanco]
    public async Task Animal_BrincoUnico_EnvioRepetido_PesagemNaoSeApaga_EApagarLoteLevaJunto()
    {
        var (usuario, fazenda) = await CriarAsync();
        await using var c = await banco.Fabrica.AbrirAsync();
        var lote = await c.ExecuteScalarAsync<Guid>(
            "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 20) RETURNING id", new { fazenda });
        var animais = new RepositorioAnimais(banco.Fabrica);
        var envio = Guid.NewGuid();
        var id = await animais.CriarAsync(fazenda, lote, " 0412 ", SexoAnimal.Femea, "nelore", new DateOnly(2023, 5, 1), usuario, envio);
        Assert.NotNull(id);
        Assert.Equal(id, await animais.CriarAsync(fazenda, lote, "0412", SexoAnimal.Femea, null, null, usuario, envio));
        // Mesmo brinco em outro animal ativo: recusado
        Assert.Null(await animais.CriarAsync(fazenda, lote, "0412", null, null, null, usuario));
        var animal = (await animais.ObterAsync(id!.Value))!;
        Assert.Equal(("0412", SexoAnimal.Femea, "nelore"), (animal.Brinco, animal.Sexo, animal.Raca));

        var pesou = Guid.NewGuid();
        Assert.True(await animais.PesarAsync(fazenda, id.Value, new DateOnly(2026, 11, 18), 400, MetodoPesagem.Balanca, usuario, envio: pesou));
        Assert.False(await animais.PesarAsync(fazenda, id.Value, new DateOnly(2026, 11, 18), 400, MetodoPesagem.Balanca, usuario, envio: pesou));
        var primeira = Assert.Single(await animais.PesagensAsync(id.Value));
        Assert.True(await animais.PesarAsync(fazenda, id.Value, new DateOnly(2026, 11, 18), 380, MetodoPesagem.Balanca, usuario, primeira.Id));
        Assert.Equal(380, Assert.Single(await animais.DoLoteAsync(lote)).Ultima!.PesoKg);
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM pesagem_animal WHERE animal_id = @id", new { id }));

        // Saiu: o brinco fica livre e ele some da lista do lote
        Assert.True(await animais.TirarAsync(fazenda, id.Value, new DateOnly(2026, 11, 19), SaidaAnimal.Vendido));
        Assert.Empty(await animais.DoLoteAsync(lote));
        Assert.NotNull(await animais.CriarAsync(fazenda, lote, "0412", null, null, null, usuario));

        // Apagar o lote de vez (suporte) leva os animais e as pesagens junto
        await c.ExecuteAsync("SELECT * FROM apagar_lote_de_vez(@lote)", new { lote });
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM animal WHERE fazenda_id = @fazenda", new { fazenda }));
    }

    // ----------------------------------------------------------------------------- etapa 2: mudança de pasto, gado nos pastos

    // Um pasto por faixa da fazenda (as áreas não podem ficar uma por cima da outra)
    private async Task<Guid> PastoAsync(Guid fazenda, string nome, string tipo = "pasto")
    {
        await using var c = await banco.Fabrica.AbrirAsync();
        var faixa = await c.ExecuteScalarAsync<int>("SELECT count(*) FROM area WHERE fazenda_id = @fazenda", new { fazenda });
        var (oeste, leste) = (-41.709 + faixa * 0.004, -41.709 + faixa * 0.004 + 0.003);
        return await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO area (fazenda_id, nome, nome_original, tipo, geom)
            VALUES (@fazenda, @nome, @nome, @tipo, ST_Multi(ST_MakeEnvelope(@oeste, -12.505, @leste, -12.500, 4674)))
            RETURNING id
            """, new { fazenda, nome, tipo, oeste, leste });
    }

    [FatoComBanco]
    public async Task Mudar_ParteParaGrupoNovo_DepoisJuntar_GuardaOHistorico_ENaoDuplica()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (represa, casa) = (await PastoAsync(fazenda, "Pasto da Represa"), await PastoAsync(fazenda, "Pasto da Casa"));
        var dia = new DateOnly(2026, 12, 2);
        var origem = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos de tonel", represa, -12.502, -41.702, usuario, null, new(34, 0.85m));

        // 12 vão para a casa, num grupo novo; o mesmo envio de novo não leva mais 12
        var envio = Guid.NewGuid();
        var r = await Repositorio.MudarAsync(fazenda, origem, 12, null, casa, "Cochos da casa", dia, usuario, envio);
        Assert.Equal(DesfechoMudanca.Feita, r.Desfecho);
        Assert.Equal(DesfechoMudanca.JaFeita, (await Repositorio.MudarAsync(fazenda, origem, 12, null, casa, "Cochos da casa", dia, usuario, envio)).Desfecho);
        var lista = await Repositorio.EstruturasAsync(fazenda);
        var novo = lista.Single(e => e.Id == r.ParaEstruturaId);
        Assert.Equal((22, 12, casa, 0.85m, (double?)null), (lista.Single(e => e.Id == origem).Quantidade, novo.Quantidade, novo.AreaId, novo.Medidas!.ComprimentoM, novo.Latitude));

        // Mais do que tem: recusa sem mexer
        Assert.Equal(DesfechoMudanca.NaoTemTantos, (await Repositorio.MudarAsync(fazenda, origem, 23, null, casa, "x", dia, usuario)).Desfecho);
        // Os 22 que sobraram juntam com os da casa: a origem sai da lista
        Assert.Equal(DesfechoMudanca.Feita, (await Repositorio.MudarAsync(fazenda, origem, 22, novo.Id, null, null, dia, usuario)).Desfecho);
        lista = await Repositorio.EstruturasAsync(fazenda);
        Assert.Equal(34, Assert.Single(lista).Quantidade);

        var mudancas = await Repositorio.MudancasAsync(fazenda, novo.Id);
        Assert.Equal(2, mudancas.Count);
        Assert.All(mudancas, m => Assert.Equal(("Pasto da Represa", "Pasto da Casa", "Cássio"), (m.DeArea, m.ParaArea, m.Quem)));
        // Não se edita nem se apaga
        await using var c = await banco.Fabrica.AbrirAsync();
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("UPDATE estrutura_mudanca SET quantidade = 1 WHERE para_estrutura_id = @id", new { id = novo.Id }));
        await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("DELETE FROM estrutura_mudanca WHERE para_estrutura_id = @id", new { id = novo.Id }));
    }

    [FatoComBanco]
    public async Task Mudar_GrupoTodo_MudaDePasto_EDestinoInvalidoNaoMexe()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (represa, casa, agua) = (await PastoAsync(fazenda, "Pasto da Represa"), await PastoAsync(fazenda, "Pasto da Casa"),
            await PastoAsync(fazenda, "Represa", "represa"));
        var dia = new DateOnly(2026, 12, 2);
        var cocho = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos", represa, -12.502, -41.702, usuario, null, new(10, 0.85m));
        var outro = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cocho de alvenaria", casa, null, null, usuario, null, new(1, 6m));

        // Medidas diferentes não juntam; pasto de outra fazenda também não
        Assert.Equal(DesfechoMudanca.DestinoInvalido, (await Repositorio.MudarAsync(fazenda, cocho, 10, outro, null, null, dia, usuario)).Desfecho);
        var (_, outraFazenda) = await CriarAsync();
        var deLa = await PastoAsync(outraFazenda, "Pasto de lá");
        Assert.Equal(DesfechoMudanca.DestinoInvalido, (await Repositorio.MudarAsync(fazenda, cocho, 10, null, deLa, "Cochos", dia, usuario)).Desfecho);
        Assert.Equal(10, (await Repositorio.EstruturasAsync(fazenda)).Single(e => e.Id == cocho).Quantidade);

        // Todos para a casa, grupo novo: o próprio cadastro muda de pasto, com o nome novo, e o ponto do pasto de antes sai
        var r = await Repositorio.MudarAsync(fazenda, cocho, 10, null, casa, "Cochos da casa", dia, usuario);
        Assert.Equal((DesfechoMudanca.Feita, cocho), (r.Desfecho, r.ParaEstruturaId));
        var e = (await Repositorio.EstruturasAsync(fazenda)).Single(x => x.Id == cocho);
        Assert.Equal(("Cochos da casa", casa, 10, (double?)null), (e.Nome, e.AreaId, e.Quantidade, e.Latitude));
        Assert.Equal(("Pasto da Represa", "Pasto da Casa"), (Assert.Single(await Repositorio.MudancasAsync(fazenda, cocho)).DeArea,
            (await Repositorio.MudancasAsync(fazenda, cocho))[0].ParaArea));
        _ = agua;
    }

    [FatoComBanco]
    public async Task GadoNosPastos_LotesAtivosComOQueComem_EOcorrenciaComQuantos()
    {
        var (usuario, fazenda) = await CriarAsync();
        var pasto = await PastoAsync(fazenda, "Pasto da Represa");
        await using (var c = await banco.Fabrica.AbrirAsync())
        {
            var lote = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Garrotes', 'garrote', 40) RETURNING id", new { fazenda });
            var semLugar = await c.ExecuteScalarAsync<Guid>(
                "INSERT INTO lote (fazenda_id, nome, categoria, quantidade) VALUES (@fazenda, 'Vacas', 'vaca', 15) RETURNING id", new { fazenda });
            await c.ExecuteAsync("INSERT INTO lote_local (lote_id, area_id, desde) VALUES (@lote, @pasto, '2026-11-01')", new { lote, pasto });
            await c.ExecuteAsync("""
                INSERT INTO suplemento (lote_id, tipo, kg_dia_por_animal, desde) VALUES (@lote, 'sal_mineral', 0.1, '2026-11-01'), (@lote, 'racao', 2, '2026-11-10');
                INSERT INTO suplemento (lote_id, tipo, kg_dia_por_animal, desde, ate) VALUES (@lote, 'palma', 5, '2026-10-01', '2026-10-20');
                """, new { lote });
            _ = semLugar;
        }
        var gado = Assert.Single(await Repositorio.GadoNosPastosAsync(fazenda));
        Assert.Equal((pasto, 40), (gado.AreaId, gado.Animais));
        // A palma parou: fica só o que está em uso
        Assert.Equal([TipoSuplemento.SalMineral, TipoSuplemento.Racao], gado.Comendo.Order());

        var cocho = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos", pasto, null, null, usuario, null, new(34, 0.85m));
        Assert.True(await Repositorio.RegistrarOcorrenciaAsync(fazenda, cocho, TipoOcorrencia.Problema, new DateOnly(2026, 12, 1), "Rachados", null, null, null,
            usuario, null, 3));
        Assert.Equal(3, Assert.Single(await Repositorio.OcorrenciasAsync(fazenda)).Quantidade);
    }

    [FatoComBanco]
    public async Task CompraDaEstrutura_LancaLigadaOuLigaAJaLancada_ComRastro()
    {
        var (usuario, fazenda) = await CriarAsync();
        var (_, outra) = await CriarAsync();
        var despesas = new RepositorioDespesas(banco.Fabrica);
        var cochos = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Cocho, "Cochos de tonel", null, null, null, usuario, null, new(34, 0.85m));
        var bomba = await Repositorio.CriarEstruturaAsync(fazenda, TipoEstrutura.Bomba, "Bomba", null, null, null, usuario);
        var deOutra = await Repositorio.CriarEstruturaAsync(outra, TipoEstrutura.Bomba, "Bomba", null, null, null, usuario);
        var dia = new DateOnly(2026, 11, 5);

        // Lançada no cadastro: já ligada
        Assert.True(await despesas.LancarAsync(fazenda, CategoriaDespesa.Compras, "Cochos de tonel (34)", 1020, dia, null, usuario, estruturaId: cochos));
        Assert.Equal(cochos, Assert.Single(await despesas.ValendoAsync(fazenda)).EstruturaId);
        // Estrutura de outra fazenda não liga
        await Assert.ThrowsAsync<PostgresException>(() => despesas.LancarAsync(fazenda, CategoriaDespesa.Compras, null, 10, dia, null, usuario, estruturaId: deOutra));

        // Lançada antes nas despesas, ligada depois ("é esta"): uma vez só, com o rastro
        await despesas.LancarAsync(fazenda, CategoriaDespesa.Compras, "Bomba nova", 800, dia, null, usuario);
        var solta = (await despesas.ValendoAsync(fazenda)).Single(d => d.EstruturaId is null);
        Assert.True(await despesas.LigarAEstruturaAsync(fazenda, solta.Id, bomba, usuario));
        Assert.False(await despesas.LigarAEstruturaAsync(fazenda, solta.Id, cochos, usuario));
        Assert.False(await despesas.LigarAEstruturaAsync(outra, solta.Id, deOutra, usuario));
        Assert.Equal(bomba, (await despesas.ObterAsync(fazenda, solta.Id))!.Despesa.EstruturaId);
        var ligacao = Assert.Single(await new RepositorioAlteracoes(banco.Fabrica).ListarAsync(fazenda, [RegistroAlterado.Despesa], solta.Id));
        Assert.Equal([new MudancaDeCampo("Compra da estrutura", "nenhuma", "Bomba")], ServicoAlteracoes.Mudancas(ligacao, dia));
    }
}
