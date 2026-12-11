-- Ida à fazenda (deslocamento / visitas): o gasto da viagem de quem não mora na fazenda entra nos gastos e no custo
-- da arroba. É uma despesa (categoria 'deslocamento'), com as mesmas regras dos lançamentos (0024/0025): corrige-se no
-- lugar, exclui-se de forma lógica, o rastro guarda o antes e o depois e o campo envio não deixa gravar duas vezes.
--
-- Só o dia e o valor são exigidos. O resto é opcional e fica guardado como foi usado na viagem (a "foto" da conta):
-- como foi (carro, moto, veículo da fazenda, outro), o caminho e os km, o consumo, o combustível e o preço do litro, o
-- desgaste por km, o pedágio, a alimentação e a conta feita. Mudar depois o caminho ou o equipamento não muda a
-- viagem lançada. O banco só confere que os números são válidos; não trava a viagem por faltar um dado.
--
-- 1. equipamento: os veículos e as máquinas da fazenda (trator, caminhonete...). Veículo particular não se cadastra.
--    Não se apaga: sai da lista (ativo = false).
-- 2. municipio: a sede de cada município (código do IBGE), para o ponto de saída do caminho. Fica vazia aqui; a carga
--    vem numa migration gerada por pipeline/gerar_municipios.py a partir da base do IBGE. Sem ela, a cidade de saída é
--    escrita à mão.
-- 3. trajeto: o caminho salvo da cidade até a fazenda, com os km de ida (digitados nesta fase). Os campos do mapa
--    (fase 2: rota calculada, ponto de chegada, porteira, pontos de passagem) já ficam previstos, vazios.
-- 4. despesa: a categoria nova e os campos da viagem.
--
-- Para desfazer (antes de haver viagens em produção):
--   DROP TRIGGER tg_despesa_viagem ON despesa; DROP FUNCTION despesa_viagem_da_fazenda;
--   ALTER TABLE despesa DROP CONSTRAINT ck_despesa_viagem, DROP COLUMN meio, DROP COLUMN equipamento_id,
--     DROP COLUMN trajeto_id, DROP COLUMN origem, DROP COLUMN km, DROP COLUMN so_ida, DROP COLUMN consumo_km_l,
--     DROP COLUMN combustivel, DROP COLUMN preco_litro, DROP COLUMN desgaste_km, DROP COLUMN pedagio,
--     DROP COLUMN alimentacao, DROP COLUMN custo_calculado, DROP COLUMN valor_declarado;
--   voltar o CHECK de categoria ao de 0067 e despesa_registrar_alteracao à de 0073;
--   ALTER TABLE fazenda DROP COLUMN porteira; DROP TABLE trajeto, municipio, equipamento.

-- 1. Equipamentos da fazenda -----------------------------------------------------------------------------------------

CREATE TABLE equipamento (
  id            bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id    uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome          text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 40),
  tipo          text        NOT NULL CHECK (tipo IN ('trator', 'caminhonete', 'moto', 'caminhao', 'forrageira', 'outro')),
  combustivel   text        CHECK (combustivel IN ('gasolina', 'etanol', 'diesel', 'outro')),
  -- km por litro (para a conta da viagem); opcional
  consumo_km_l  numeric(5, 1) CHECK (consumo_km_l > 0 AND consumo_km_l <= 100),
  ativo         boolean     NOT NULL DEFAULT true,
  usuario_id    uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em     timestamptz NOT NULL DEFAULT now(),
  atualizado_em timestamptz,
  atualizado_por uuid       REFERENCES usuario (id) ON DELETE RESTRICT
);
-- Dois com o mesmo nome na lista confundem a escolha
CREATE UNIQUE INDEX ux_equipamento_nome ON equipamento (fazenda_id, lower(btrim(nome))) WHERE ativo;
CREATE TRIGGER tg_equipamento_nao_apaga BEFORE DELETE ON equipamento FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- 2. Municípios (sede) -----------------------------------------------------------------------------------------------

CREATE TABLE municipio (
  codigo_ibge char(7)     PRIMARY KEY CHECK (codigo_ibge ~ '^[0-9]{7}$'),
  nome        text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 80),
  uf          char(2)     NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  -- A sede (a cidade), dentro do Brasil com folga, como em praca_localizacao (0070)
  sede        geometry(Point, 4674) NOT NULL CHECK (ST_Y(sede) BETWEEN -34 AND 6 AND ST_X(sede) BETWEEN -74 AND -28)
);
CREATE INDEX ix_municipio_uf ON municipio (uf, nome);

-- 3. Caminhos salvos -------------------------------------------------------------------------------------------------

CREATE TABLE trajeto (
  id                bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id        uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- De onde sai ("Senhor do Bonfim", "Casa da cidade")
  origem            text        NOT NULL CHECK (length(btrim(origem)) BETWEEN 2 AND 60),
  municipio_codigo  char(7)     REFERENCES municipio (codigo_ibge),
  km_ida            numeric(6, 1) NOT NULL CHECK (km_ida > 0 AND km_ida <= 3000),
  -- De onde vieram os km: digitados (fase 1), da rota calculada ou da linha reta (fase 2, quando a rota falha)
  km_origem         text        NOT NULL DEFAULT 'digitado' CHECK (km_origem IN ('digitado', 'rota', 'linha_reta')),
  -- Os km da rota calculada só valem depois que o produtor confere; os digitados já estão conferidos
  confirmado        boolean     NOT NULL DEFAULT true,
  -- Onde a viagem termina: ao chegar na área da fazenda (o padrão) ou na porteira marcada (fazenda.porteira)
  chegada           text        NOT NULL DEFAULT 'area' CHECK (chegada IN ('area', 'porteira')),
  -- Fase 2 (mapa do caminho), vazios por enquanto
  destino           geometry(Point, 4674),
  pontos_passagem   geometry(MultiPoint, 4674),
  km_estrada        numeric(6, 1) CHECK (km_estrada >= 0),
  km_trecho_final   numeric(6, 1) CHECK (km_trecho_final >= 0),
  trecho_final      geometry(LineString, 4674),
  rota              geometry(LineString, 4674),
  rota_fonte        text        CHECK (rota_fonte IN ('openrouteservice', 'linha_reta')),
  rota_calculada_em timestamptz,
  ativo             boolean     NOT NULL DEFAULT true,
  usuario_id        uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em         timestamptz NOT NULL DEFAULT now(),
  atualizado_em     timestamptz,
  atualizado_por    uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CONSTRAINT ck_trajeto_rota CHECK (km_origem <> 'rota' OR (rota IS NOT NULL AND rota_fonte = 'openrouteservice' AND rota_calculada_em IS NOT NULL))
);
CREATE UNIQUE INDEX ux_trajeto_origem ON trajeto (fazenda_id, lower(btrim(origem))) WHERE ativo;
CREATE TRIGGER tg_trajeto_nao_apaga BEFORE DELETE ON trajeto FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();

-- A porteira (fase 2): opcional; sem ela, a viagem termina ao chegar na área da fazenda
ALTER TABLE fazenda ADD COLUMN porteira geometry(Point, 4674);

-- 4. A viagem na despesa ---------------------------------------------------------------------------------------------

ALTER TABLE despesa DROP CONSTRAINT despesa_categoria_check;
ALTER TABLE despesa ADD CONSTRAINT despesa_categoria_check
  CHECK (categoria IN ('medicamentos', 'mao_de_obra', 'manutencao', 'combustivel', 'compras', 'outros', 'reposicao', 'frete', 'deslocamento'));

-- Sem ON DELETE: equipamento e caminho não se apagam (saem da lista); no apagar de vez da fazenda, saem juntos
ALTER TABLE despesa
  ADD COLUMN meio            text          CHECK (meio IN ('carro', 'moto', 'veiculo_fazenda', 'outro')),
  ADD COLUMN equipamento_id  bigint        REFERENCES equipamento (id),
  ADD COLUMN trajeto_id      bigint        REFERENCES trajeto (id),
  -- O nome do caminho como estava na viagem
  ADD COLUMN origem          text          CHECK (length(btrim(origem)) BETWEEN 2 AND 60),
  -- Os km que entraram na conta (ida e volta, ou só ida)
  ADD COLUMN km              numeric(7, 1) CHECK (km > 0 AND km <= 10000),
  ADD COLUMN so_ida          boolean,
  ADD COLUMN consumo_km_l    numeric(5, 1) CHECK (consumo_km_l > 0 AND consumo_km_l <= 100),
  ADD COLUMN combustivel     text          CHECK (combustivel IN ('gasolina', 'etanol', 'diesel', 'outro')),
  ADD COLUMN preco_litro     numeric(6, 2) CHECK (preco_litro > 0 AND preco_litro <= 100),
  ADD COLUMN desgaste_km     numeric(6, 2) CHECK (desgaste_km >= 0 AND desgaste_km <= 100),
  ADD COLUMN pedagio         numeric(10, 2) CHECK (pedagio >= 0 AND pedagio <= 100000),
  ADD COLUMN alimentacao     numeric(10, 2) CHECK (alimentacao >= 0 AND alimentacao <= 100000),
  -- A conta que o sistema fez (km ÷ consumo × preço + km × desgaste + pedágio + alimentação), quando houve
  ADD COLUMN custo_calculado numeric(12, 2) CHECK (custo_calculado >= 0),
  -- O valor é o que o produtor disse (recibo, "botei 200 de combustível"), e não a conta
  ADD COLUMN valor_declarado boolean,
  -- Os campos da viagem só nas despesas de deslocamento; o equipamento só quando foi com veículo da fazenda
  ADD CONSTRAINT ck_despesa_viagem CHECK (
    (categoria = 'deslocamento' OR num_nonnulls(meio, equipamento_id, trajeto_id, origem, km, so_ida, consumo_km_l, combustivel, preco_litro,
                                                 desgaste_km, pedagio, alimentacao, custo_calculado, valor_declarado) = 0)
    AND (equipamento_id IS NULL OR meio = 'veiculo_fazenda'));
CREATE INDEX ix_despesa_trajeto ON despesa (trajeto_id) WHERE trajeto_id IS NOT NULL;
CREATE INDEX ix_despesa_equipamento ON despesa (equipamento_id) WHERE equipamento_id IS NOT NULL;

-- Ao ligar, o caminho e o equipamento são da mesma fazenda (a correção de uma viagem antiga continua aceita mesmo com
-- o caminho ou o equipamento fora da lista)
CREATE FUNCTION despesa_viagem_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.trajeto_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.trajeto_id IS DISTINCT FROM OLD.trajeto_id)
     AND NOT EXISTS (SELECT 1 FROM trajeto t WHERE t.id = NEW.trajeto_id AND t.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O caminho da viagem precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.equipamento_id IS NOT NULL AND (TG_OP = 'INSERT' OR NEW.equipamento_id IS DISTINCT FROM OLD.equipamento_id)
     AND NOT EXISTS (SELECT 1 FROM equipamento e WHERE e.id = NEW.equipamento_id AND e.fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O equipamento da viagem precisa ser da mesma fazenda' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_despesa_viagem BEFORE INSERT OR UPDATE OF trajeto_id, equipamento_id ON despesa
  FOR EACH ROW EXECUTE FUNCTION despesa_viagem_da_fazenda();

-- O rastro leva o nome do equipamento, como o do lote, da engorda e da estrutura; o número do caminho fica de fora (o
-- nome dele já está na coluna origem)
CREATE OR REPLACE FUNCTION despesa_registrar_alteracao() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  controle text[] := ARRAY['fazenda_id', 'usuario_id', 'criado_em', 'atualizado_em', 'atualizado_por', 'cancelado_em', 'cancelado_por', 'envio',
                           'ciclo_id', 'estrutura_id', 'equipamento_id', 'trajeto_id'];
  antes jsonb;
  depois jsonb;
  operacao text;
BEGIN
  IF despesa_solta_do_lote(OLD, NEW) THEN RETURN NULL; END IF;
  antes := to_jsonb(OLD) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = OLD.lote_id),
                                                          'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = OLD.ciclo_id),
                                                          'estrutura', (SELECT nome FROM estrutura WHERE id = OLD.estrutura_id),
                                                          'equipamento', (SELECT nome FROM equipamento WHERE id = OLD.equipamento_id));
  depois := to_jsonb(NEW) - controle || jsonb_build_object('lote', (SELECT nome FROM lote WHERE id = NEW.lote_id),
                                                           'engorda', (SELECT nome FROM ciclo_confinamento WHERE id = NEW.ciclo_id),
                                                           'estrutura', (SELECT nome FROM estrutura WHERE id = NEW.estrutura_id),
                                                           'equipamento', (SELECT nome FROM equipamento WHERE id = NEW.equipamento_id));
  IF NEW.cancelado_em IS NOT NULL THEN
    operacao := 'excluiu';
    depois := NULL;
  ELSIF antes = depois THEN
    RETURN NULL;
  ELSE
    operacao := 'corrigiu';
  END IF;
  INSERT INTO alteracao (fazenda_id, registro, registro_id, operacao, antes, depois, usuario_id)
  VALUES (NEW.fazenda_id, 'despesa', NEW.id, operacao, antes, depois, NEW.atualizado_por);
  RETURN NULL;
END $$;
