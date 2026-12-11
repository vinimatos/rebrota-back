-- Confinamento (etapa 1): os números das contas e o preço da arroba.
--
-- 1. Parâmetros do confinamento: o catálogo (parametro_confinamento) traz cada número com a unidade, a faixa aceita, o
--    padrão e a fonte. Os padrões são os do documento "Gado Confinado no Semiárido Nordestino — Base técnica para a
--    aplicação"; a_validar marca os aproximados e os que o documento não traz (o zootecnista confere). O valor em uso
--    fica em parametro_confinamento_valor, com histórico: cada mudança é uma linha nova (nada se edita nem se apaga),
--    para a projeção de antes continuar explicável. Sem fazenda: o padrão do sistema (área técnica). Com fazenda: o
--    número daquela fazenda (valor nulo = voltar ao padrão do sistema). O banco recusa valor fora da faixa.
-- 2. Cotações (cotacao_arroba): o preço por praça, categoria e dia, com a fonte. Sem fazenda: referência pública (a
--    busca automática da SEAGRI-BA, o lançamento da área técnica ou as referências do documento). Com fazenda: o preço
--    que ofereceram ao produtor. Nada se apaga: a cotação errada sai com cancelado_em. A busca automática grava uma vez
--    só cada praça, categoria e dia (índice único), por mais que rode de novo.
-- 3. Buscas automáticas (cotacao_busca): cada rodada, com o que trouxe ou o motivo da falha ("fora do ar").
--
-- Para desfazer: DROP TABLE cotacao_busca, cotacao_arroba, parametro_confinamento_valor, parametro_confinamento;
--                DROP FUNCTION parametro_confinamento_valor_conferir, cotacao_arroba_so_cancelar, parametro_confinamento_imutavel.

-- 1. Parâmetros ------------------------------------------------------------------------------------------------------

CREATE TABLE parametro_confinamento (
  chave      text    PRIMARY KEY CHECK (chave ~ '^[a-z][a-z0-9_]*$'),
  grupo      text    NOT NULL CHECK (grupo IN ('instalacoes', 'nutricao', 'adaptacao', 'desempenho', 'economia', 'alertas')),
  nome       text    NOT NULL CHECK (length(btrim(nome)) BETWEEN 3 AND 120),
  unidade    text    NOT NULL CHECK (length(btrim(unidade)) BETWEEN 1 AND 40),
  padrao     numeric NOT NULL,
  minimo     numeric NOT NULL,
  maximo     numeric NOT NULL,
  fonte      text    NOT NULL CHECK (length(btrim(fonte)) BETWEEN 3 AND 300),
  a_validar  boolean NOT NULL,
  ordem      integer NOT NULL,
  CHECK (minimo <= padrao AND padrao <= maximo)
);

CREATE TABLE parametro_confinamento_valor (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  chave       text        NOT NULL REFERENCES parametro_confinamento (chave) ON DELETE RESTRICT,
  fazenda_id  uuid        REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Nulo só na fazenda: volta ao padrão do sistema
  valor       numeric,
  motivo      text        CHECK (motivo IS NULL OR length(btrim(motivo)) BETWEEN 1 AND 300),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now(),
  CHECK (valor IS NOT NULL OR fazenda_id IS NOT NULL)
);
-- O valor em uso é a linha mais nova de cada chave (do sistema ou da fazenda)
CREATE INDEX ix_parametro_valor ON parametro_confinamento_valor (chave, fazenda_id, criado_em DESC, id DESC);
CREATE INDEX ix_parametro_valor_fazenda ON parametro_confinamento_valor (fazenda_id) WHERE fazenda_id IS NOT NULL;

-- O valor fica dentro da faixa do catálogo
CREATE FUNCTION parametro_confinamento_valor_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE
  p parametro_confinamento;
BEGIN
  SELECT * INTO p FROM parametro_confinamento WHERE chave = NEW.chave;
  IF NEW.valor IS NOT NULL AND (NEW.valor < p.minimo OR NEW.valor > p.maximo) THEN
    RAISE EXCEPTION 'O valor % de % fica fora da faixa aceita (% a %)', NEW.valor, NEW.chave, p.minimo, p.maximo
      USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_parametro_valor_conferir BEFORE INSERT ON parametro_confinamento_valor
  FOR EACH ROW EXECUTE FUNCTION parametro_confinamento_valor_conferir();

-- O histórico não se edita; só sai junto com a fazenda
CREATE FUNCTION parametro_confinamento_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND OLD.fazenda_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) THEN
    RETURN OLD;
  END IF;
  RAISE EXCEPTION 'O histórico dos parâmetros do confinamento não se edita nem se apaga: grave um valor novo';
END $$;
CREATE TRIGGER tg_parametro_valor_imutavel BEFORE UPDATE OR DELETE ON parametro_confinamento_valor
  FOR EACH ROW EXECUTE FUNCTION parametro_confinamento_imutavel();

-- O catálogo, com os padrões do documento. A mesma lista está em CatalogoParametros (Core); um teste confere as duas.
INSERT INTO parametro_confinamento (chave, grupo, nome, unidade, padrao, minimo, maximo, fonte, a_validar, ordem) VALUES
-- Instalações
('area_m2_por_cabeca', 'instalacoes', 'Área do curral por cabeça (recomendada)', 'm²/cabeça', 12, 5, 60,
 'Embrapa (10 a 12 m² na seca); FGV Agroanalysis (12 a 14 m² para bem-estar)', false, 10),
('area_m2_minima_por_cabeca', 'instalacoes', 'Área mínima por cabeça (abaixo disso o app recusa)', 'm²/cabeça', 10, 5, 60,
 'Embrapa (10 m² na seca)', false, 20),
('cocho_cm_por_cabeca', 'instalacoes', 'Cocho por cabeça', 'cm/cabeça', 70, 20, 150, 'Embrapa', false, 30),
('sombra_m2_por_cabeca', 'instalacoes', 'Sombra mínima por cabeça', 'm²/cabeça', 2.5, 0.5, 10,
 'Literatura técnica (2,5 a 4 m², tela 80% ou telhado; aprox.)', true, 40),
('agua_litros_cabeca_dia', 'instalacoes', 'Água por cabeça por dia', 'L/cabeça/dia', 50, 20, 150, 'Embrapa', false, 50),
('agua_dias_reserva', 'instalacoes', 'Reserva de água do curral', 'dias', 3, 1, 30, 'Embrapa Pecuária Sul (no mínimo 3 dias)', false, 60),
('tratos_por_dia', 'instalacoes', 'Tratos por dia', 'tratos', 2, 1, 6, 'Embrapa (2 a 3 por dia)', false, 70),
-- Nutrição
('cms_pct_pv', 'nutricao', 'Consumo de matéria seca', '% do peso vivo', 2.3, 1, 4,
 'BR-CORTE/NRC (2,0 a 2,5%; cai com o calor e com o peso; aprox.)', true, 10),
('pb_min_pct', 'nutricao', 'Proteína bruta mínima (terminação)', '% da MS', 12, 3, 30, 'BR-CORTE/NRC (12 a 14%; aprox.)', true, 20),
('pb_max_pct', 'nutricao', 'Proteína bruta máxima (terminação)', '% da MS', 14, 3, 30, 'BR-CORTE/NRC (12 a 14%; aprox.)', true, 30),
('ndt_min_pct', 'nutricao', 'Energia (NDT) mínima (terminação)', '% da MS', 68, 30, 95,
 'BR-CORTE/NRC (68 a 75% para ganho de 1,2 a 1,6 kg; aprox.)', true, 40),
('ndt_max_pct', 'nutricao', 'Energia (NDT) máxima (terminação)', '% da MS', 75, 30, 95,
 'BR-CORTE/NRC (68 a 75% para ganho de 1,2 a 1,6 kg; aprox.)', true, 50),
('fdn_min_pct', 'nutricao', 'Fibra (FDN) mínima', '% da MS', 20, 5, 60, 'BR-CORTE/NRC (~20%, com volumoso picado; aprox.)', true, 60),
('ee_aviso_pct', 'nutricao', 'Gordura (extrato etéreo): aviso', '% da MS', 6, 1, 15, 'BR-CORTE/NRC (6 a 7%; aprox.)', true, 70),
('ee_max_pct', 'nutricao', 'Gordura (extrato etéreo): máximo', '% da MS', 7, 1, 15, 'BR-CORTE/NRC (6 a 7%; aprox.)', true, 80),
('volumoso_min_pct', 'nutricao', 'Volumoso mínimo na dieta', '% da MS', 20, 0, 100, 'Embrapa (de 80:20 a 20:80; faixas de 83:17 a 17:83)', true, 90),
('volumoso_max_pct', 'nutricao', 'Volumoso máximo na dieta', '% da MS', 80, 0, 100, 'Embrapa (de 80:20 a 20:80; faixas de 83:17 a 17:83)', true, 100),
('palma_max_pct', 'nutricao', 'Palma máxima', '% da MS', 40, 5, 80,
 'Redalyc (novilhas: até 40% da MS deu o melhor ganho); UESB (vacas de leite: 48%)', true, 110),
('fibroso_min_pct_com_palma', 'nutricao', 'Volumoso com fibra mínimo quando há palma', '% da MS', 10, 0, 60,
 'Sugestão do app: o documento só diz que é obrigatório (a validar)', true, 120),
('ureia_max_pct', 'nutricao', 'Ureia máxima na dieta', '% da MS', 1, 0, 3, 'UEM (1% da MS da dieta total)', false, 130),
('ureia_g_kg_pv_trato_max', 'nutricao', 'Ureia por trato: limite de segurança', 'g/kg de peso vivo', 0.44, 0.05, 2,
 'UEM (0,44 g/kg de peso vivo em jejum dá sinais clínicos)', false, 140),
('ureia_max_parcela_pb_pct', 'nutricao', 'Proteína vinda da ureia: máximo', '% da proteína', 33, 0, 100,
 'Sugestão do app (um terço da proteína; a validar)', true, 150),
('caroco_max_pct', 'nutricao', 'Caroço de algodão máximo', '% da MS', 15, 0, 40,
 'Documento ("limitar pelo teor de gordura, ~15% da MS"; lido como inclusão máxima)', true, 160),
('nao_usual_max_pct', 'nutricao', 'Alimentos não usuais: máximo', '% da MS', 20, 0, 100, 'Embrapa (até 20% da ração total)', false, 170),
('sobra_meta_min_pct', 'nutricao', 'Sobra no cocho: meta mínima', '% do fornecido', 2, 0, 30, 'Documento (2 a 5%; aprox.)', true, 180),
('sobra_meta_max_pct', 'nutricao', 'Sobra no cocho: meta máxima', '% do fornecido', 5, 0, 30, 'Documento (2 a 5%; aprox.)', true, 190),
-- Adaptação
('dias_recepcao', 'adaptacao', 'Recepção (só água e volumoso, sem concentrado nem ureia)', 'dias', 1, 0, 5,
 'Embrapa (primeiras 24 horas)', false, 10),
('dias_por_fase_adaptacao', 'adaptacao', 'Dias de cada fase da adaptação', 'dias', 5, 2, 15,
 'Documento (3 fases de 5 dias; Embrapa: 15 a 30 dias até o consumo firmar)', true, 20),
('concentrado_fase1_pct', 'adaptacao', 'Concentrado na fase 1 (teto: o da dieta final)', '% da MS', 40, 0, 100,
 'Documento (30 a 40%), subindo de 10 em 10 pontos para não disparar o alerta de acidose', true, 30),
('concentrado_fase2_pct', 'adaptacao', 'Concentrado na fase 2 (teto: o da dieta final)', '% da MS', 50, 0, 100,
 'Documento (45 a 50%), subindo de 10 em 10 pontos', true, 40),
('concentrado_fase3_pct', 'adaptacao', 'Concentrado na fase 3 (teto: o da dieta final)', '% da MS', 60, 0, 100,
 'Documento (55 a 60%), subindo de 10 em 10 pontos', true, 50),
('ureia_fase1_pct', 'adaptacao', 'Ureia na fase 1', '% da dose final', 33, 0, 100, 'Documento (um terço da dose final)', false, 60),
('ureia_fase2_pct', 'adaptacao', 'Ureia na fase 2', '% da dose final', 67, 0, 100, 'Documento (dois terços da dose final)', false, 70),
('ureia_fase3_pct', 'adaptacao', 'Ureia na fase 3', '% da dose final', 100, 0, 100, 'Documento (dose final)', false, 80),
('acidose_salto_max_pp', 'adaptacao', 'Subida de concentrado que vira alerta', 'pontos de %', 10, 1, 50,
 'Documento (mais de 10 pontos em menos de 4 dias)', true, 90),
('acidose_janela_dias', 'adaptacao', 'Janela da subida de concentrado', 'dias', 4, 1, 14, 'Documento (menos de 4 dias)', true, 100),
-- Desempenho
('gmd_max_terminacao', 'desempenho', 'Ganho máximo esperado: terminação', 'kg/dia', 1.6, 0, 3, 'Documento (1,2 a 1,6 kg; aprox.)', true, 10),
('gmd_max_seca', 'desempenho', 'Ganho máximo esperado: engorda de seca', 'kg/dia', 1.2, 0, 3, 'Documento (0,8 a 1,2 kg; aprox.)', true, 20),
('gmd_max_semiconfinamento', 'desempenho', 'Ganho máximo esperado: semiconfinamento', 'kg/dia', 1, 0, 3,
 'Documento (0,6 a 1,0 kg; aprox.)', true, 30),
('gmd_max_manutencao', 'desempenho', 'Ganho máximo esperado: manutenção na seca', 'kg/dia', 0.3, 0, 3,
 'Documento (0 a 0,3 kg; aprox.)', true, 40),
('fator_gmd_adaptacao', 'desempenho', 'Ganho na adaptação em relação ao planejado', 'vezes', 1, 0.2, 1.5,
 'Regra do app: o ganho planejado é a média do ciclo inteiro (1 = igual); a validar', true, 50),
('rc_entrada_pct', 'desempenho', 'Rendimento de carcaça na entrada', '%', 50, 40, 65, 'Documento (50% para boi magro; aprox.)', true, 60),
('rc_saida_pct', 'desempenho', 'Rendimento de carcaça na saída', '%', 54, 40, 65,
 'Documento (52 a 56% para zebuíno terminado no confinamento; aprox.)', true, 70),
('desconto_jejum_pct', 'desempenho', 'Desconto no peso de quem não pesou em jejum', '%', 0, 0, 10,
 'Sugestão do app (3 a 5% de enchimento; a validar). Zero: não desconta', true, 80),
('peso_abate_macho_min', 'desempenho', 'Peso de abate do macho: mínimo', 'kg', 450, 200, 900, 'Embrapa (estrutura média: 450 a 520 kg)', false, 90),
('peso_abate_macho_max', 'desempenho', 'Peso de abate do macho: máximo', 'kg', 520, 200, 900, 'Embrapa (estrutura média: 450 a 520 kg)', false, 100),
('peso_abate_femea_min', 'desempenho', 'Peso de abate da fêmea: mínimo', 'kg', 400, 200, 900, 'Embrapa (estrutura média: 400 a 475 kg)', false, 110),
('peso_abate_femea_max', 'desempenho', 'Peso de abate da fêmea: máximo', 'kg', 475, 200, 900, 'Embrapa (estrutura média: 400 a 475 kg)', false, 120),
('homogeneidade_pct', 'desempenho', 'Diferença de peso na entrada (para mais ou para menos)', '%', 10, 1, 50,
 'Documento (±10% no lote; aprox.)', true, 130),
('pesagem_intervalo_dias', 'desempenho', 'Pesar o lote a cada', 'dias', 30, 7, 90, 'Documento (28 a 30 dias; aprox.)', true, 140),
('gmd_intervalo_minimo_dias', 'desempenho', 'Menor intervalo entre pesagens para medir o ganho', 'dias', 14, 7, 60,
 'Mesma regra do resto do app (Gado:IntervaloMinimoPesagemDias)', false, 150),
('gmd_alerta_pct', 'desempenho', 'Ganho real abaixo de (do planejado)', '%', 85, 50, 100, 'Documento (85% do planejado)', true, 160),
-- Economia
('parcela_alimentacao_pct', 'economia', 'Parte da diária que é comida', '%', 80, 30, 100, 'Compre Rural/Scot (cerca de 80% da diária)', false, 10),
('mortalidade_pct', 'economia', 'Mortalidade esperada', '%', 0.5, 0, 10, 'Documento (abaixo de 0,5% em confinamento bem conduzido; aprox.)', true, 20),
('funrural_pct', 'economia', 'Funrural na venda', '% da venda', 1.5, 0, 5,
 'Pessoa física: 1,2% + 0,1% + 0,2% (Lei 13.606/2018). Depende do enquadramento: confirmar com o contador', true, 30),
('comissao_pct', 'economia', 'Comissão na venda', '% da venda', 0, 0, 10, 'Informar (corretor, leiloeiro)', false, 40),
('juros_mes_pct', 'economia', 'Juros ao mês (dinheiro parado no gado e na comida)', '% ao mês', 0, 0, 10,
 'Informar (pergunta em aberto no documento)', false, 50),
('sanidade_reais_cabeca', 'economia', 'Sanidade por cabeça (previsão)', 'R$/cabeça', 0, 0, 5000, 'Informar', false, 60),
('frete_reais_cabeca', 'economia', 'Frete por cabeça (previsão)', 'R$/cabeça', 0, 0, 5000, 'Informar', false, 70),
('cenario_preco_pct', 'economia', 'Variação dos cenários de preço', '%', 10, 1, 50, 'Documento (preço de hoje, 10% a menos e 10% a mais)', false, 80),
('cotacao_validade_dias', 'economia', 'Cotação mais velha que isso: avisar', 'dias', 15, 1, 120, 'Regra do app', false, 90),
-- Alertas
('agua_dias_alerta', 'alertas', 'Água para menos de', 'dias', 15, 1, 90, 'Documento (15 dias; aprox.)', true, 10),
('estoque_dias_grave', 'alertas', 'Comida para menos de (grave)', 'dias', 7, 1, 60, 'Regra do app', false, 20),
('margem_grave_pct', 'alertas', 'Preço abaixo do equilíbrio que vira grave', '%', 10, 1, 50, 'Regra do app', false, 30),
('sinal_dias_seguidos', 'alertas', 'Sinal no cocho ou nas fezes por dias seguidos', 'dias', 2, 1, 10, 'Sugestão do app (a validar)', true, 40),
('cocho_nota_sobra_alta', 'alertas', 'Nota do cocho que é sobra alta (igual ou acima)', 'nota de 0 a 4', 3, 1, 4,
 'Sugestão do app (a validar)', true, 50),
('fezes_nota_mole', 'alertas', 'Nota das fezes que é mole (igual ou abaixo)', 'nota de 1 a 5', 2, 1, 5, 'Sugestão do app (a validar)', true, 60),
('ajuste_cocho_pct', 'alertas', 'Ajuste do trato pela leitura do cocho', '%', 5, 0, 20, 'Sugestão do app (a validar)', true, 70);

-- 2. Cotações --------------------------------------------------------------------------------------------------------

CREATE TABLE cotacao_arroba (
  id                  bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  -- Preenchida: o preço que ofereceram ao produtor desta fazenda; nula: referência pública
  fazenda_id          uuid        REFERENCES fazenda (id) ON DELETE CASCADE,
  categoria           text        NOT NULL CHECK (categoria IN ('boi_gordo', 'vaca_gorda', 'novilha_gorda', 'boi_magro')),
  unidade             text        NOT NULL CHECK (unidade IN ('arroba', 'cabeca')),
  -- Peso do animal a que o preço por cabeça se refere (boi magro de 375 kg, por exemplo)
  peso_referencia_kg  numeric(6, 1) CHECK (peso_referencia_kg IS NULL OR peso_referencia_kg BETWEEN 50 AND 1500),
  praca               text        NOT NULL CHECK (length(btrim(praca)) BETWEEN 2 AND 80),
  -- A praça sem acento e em minúsculas (ServicoCotacao.ChavePraca): "Jequié" e "JEQUIE" são a mesma
  praca_chave         text        NOT NULL CHECK (praca_chave ~ '^[a-z0-9 ]+$'),
  uf                  char(2)     NOT NULL CHECK (uf ~ '^[A-Z]{2}$'),
  data                date        NOT NULL,
  preco               numeric(12, 2) NOT NULL CHECK (preco > 0 AND preco <= 100000),
  -- automatica: a busca da SEAGRI-BA; manual: lançada por alguém; documento: as referências da base técnica
  origem              text        NOT NULL CHECK (origem IN ('automatica', 'manual', 'documento')),
  fonte               text        NOT NULL CHECK (length(btrim(fonte)) BETWEEN 2 AND 200),
  url                 text        CHECK (url IS NULL OR (length(url) <= 500 AND url ~ '^https?://')),
  usuario_id          uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em           timestamptz NOT NULL DEFAULT now(),
  envio               uuid,
  cancelado_em        timestamptz,
  cancelado_por       uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((unidade = 'cabeca') = (peso_referencia_kg IS NOT NULL)),
  CHECK ((origem = 'manual') = (usuario_id IS NOT NULL)),
  CHECK (fazenda_id IS NULL OR origem = 'manual'),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- A busca automática grava uma vez cada praça, categoria, unidade e dia da mesma fonte
CREATE UNIQUE INDEX ux_cotacao_automatica ON cotacao_arroba (fonte, uf, praca_chave, categoria, unidade, data) WHERE origem = 'automatica';
CREATE UNIQUE INDEX ux_cotacao_envio ON cotacao_arroba (usuario_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_cotacao_referencia ON cotacao_arroba (uf, categoria, data DESC) WHERE fazenda_id IS NULL AND cancelado_em IS NULL;
CREATE INDEX ix_cotacao_fazenda ON cotacao_arroba (fazenda_id, categoria, data DESC) WHERE fazenda_id IS NOT NULL AND cancelado_em IS NULL;

-- A cotação não se edita: a única mudança aceita é a exclusão lógica (e nunca da busca automática, que a fonte corrige)
CREATE FUNCTION cotacao_arroba_so_cancelar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF OLD.fazenda_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fazenda WHERE id = OLD.fazenda_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'A cotação não se apaga: use a exclusão (fica no histórico)';
  END IF;
  IF OLD.cancelado_em IS NOT NULL OR NEW.cancelado_em IS NULL OR OLD.origem = 'automatica'
     OR (to_jsonb(NEW) - 'cancelado_em' - 'cancelado_por') <> (to_jsonb(OLD) - 'cancelado_em' - 'cancelado_por') THEN
    RAISE EXCEPTION 'A cotação só pode ser excluída, nunca editada';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_cotacao_arroba_historico BEFORE UPDATE OR DELETE ON cotacao_arroba
  FOR EACH ROW EXECUTE FUNCTION cotacao_arroba_so_cancelar();

-- As referências de novembro de 2026 do documento (seção Economia), com a fonte e a data de cada uma
INSERT INTO cotacao_arroba (categoria, unidade, peso_referencia_kg, praca, praca_chave, uf, data, preco, origem, fonte, url) VALUES
('boi_gordo', 'arroba', NULL, 'Feira de Santana', 'feira de santana', 'BA', '2026-11-24', 410, 'documento',
 'Cooperfeira, pelo Jornal Grande Bahia', 'https://jornalgrandebahia.com.br/?p=1414462'),
('boi_gordo', 'arroba', NULL, 'Alagoinhas', 'alagoinhas', 'BA', '2026-11-19', 405, 'documento',
 'Agrolink', 'https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/ba'),
('boi_gordo', 'arroba', NULL, 'Itapetinga', 'itapetinga', 'BA', '2026-11-19', 385, 'documento',
 'Agrolink', 'https://www.agrolink.com.br/cotacoes/boi-gordo-15kg/ba'),
('boi_magro', 'cabeca', 375, 'São Paulo', 'sao paulo', 'SP', '2026-11-23', 5635, 'documento',
 'Scot Consultoria, pelo Compre Rural (Nelore de 375 kg)',
 'https://comprerural.com/boi-magro-a-r-56-mil-quanto-da-para-pagar-e-ainda-lucrar-no-confinamento-em-2027/');

-- 3. Buscas automáticas ----------------------------------------------------------------------------------------------

CREATE TABLE cotacao_busca (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fonte       text        NOT NULL CHECK (fonte IN ('seagri_ba')),
  inicio      timestamptz NOT NULL DEFAULT now(),
  fim         timestamptz,
  -- O período pedido à fonte
  desde       date        NOT NULL,
  ate         date        NOT NULL,
  status      text        NOT NULL CHECK (status IN ('executando', 'concluida', 'fora_do_ar')),
  lidas       integer     NOT NULL DEFAULT 0 CHECK (lidas >= 0),
  novas       integer     NOT NULL DEFAULT 0 CHECK (novas >= 0),
  -- A cotação mais nova que a fonte tinha
  ultima_data date,
  mensagem    text        CHECK (mensagem IS NULL OR length(mensagem) <= 1000),
  -- Quem pediu "Buscar agora" (nulo: a rodada do dia)
  usuario_id  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK (ate >= desde),
  CHECK ((status = 'executando') = (fim IS NULL))
);
CREATE INDEX ix_cotacao_busca ON cotacao_busca (fonte, inicio DESC);
