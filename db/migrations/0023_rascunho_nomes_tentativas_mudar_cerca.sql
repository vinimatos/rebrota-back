-- O que faltava das cercas, pelo retorno do produtor:
--   rascunho_cerca  a cerca começada e não terminada fica guardada no sistema (continua em outro celular)
--   area_nome       cada troca de nome de pasto fica na história ("Área aberta 1 passou a se chamar Manga do riacho")
--   tentativa_cerca cada toque em "Terminar cerca": se passou, se o celular barrou (e por quê), se o servidor
--                   recusou e se a cerca foi salva. A área técnica vê quantos erros há por cerca salva.
--   cerca_mudada    "Mudar cerca de lugar": os dois pastos vizinhos dão lugar a dois novos, com a cerca nova entre
--                   eles (os antigos ficam desativados, com o histórico)

-- ------------------------------------------------------------------ rascunho_cerca
-- Um por área: quem continuar (o dono ou o suporte) pega do ponto onde parou. Some ao salvar a divisão,
-- ao tocar em Recomeçar ou quando a área deixa de existir no painel.
CREATE TABLE rascunho_cerca (
  area_id       uuid        PRIMARY KEY REFERENCES area (id) ON DELETE CASCADE,
  fazenda_id    uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- [[lon, lat], ...], como o mapa grava no formulário
  linha         jsonb       NOT NULL CHECK (jsonb_typeof(linha) = 'array' AND jsonb_array_length(linha) BETWEEN 1 AND 150),
  usuario_id    uuid        NOT NULL REFERENCES usuario (id) ON DELETE CASCADE,
  atualizado_em timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_rascunho_fazenda ON rascunho_cerca (fazenda_id);

-- ------------------------------------------------------------------ area_nome
CREATE TABLE area_nome (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  area_id     uuid        NOT NULL REFERENCES area (id) ON DELETE RESTRICT,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  nome_antigo text        NOT NULL,
  nome_novo   text        NOT NULL CHECK (nome_novo <> nome_antigo),
  data        date        NOT NULL,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_area_nome_fazenda ON area_nome (fazenda_id, data DESC);

-- ------------------------------------------------------------------ tentativa_cerca
-- barrada_*: o celular não deixou enviar (poucos pontos, nó na linha, começo ou ponta antes da cerca amarela);
-- recusada: o servidor não conseguiu cortar (motivo = o ResultadoCorte); conferida: foi para a conferência;
-- salva: a divisão (ou a mudança de cerca) foi gravada.
CREATE TABLE tentativa_cerca (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tela        text        NOT NULL CHECK (tela IN ('dividir', 'mudar')),
  resultado   text        NOT NULL CHECK (resultado IN ('barrada_poucos', 'barrada_no', 'barrada_inicio', 'barrada_fim',
                                                         'recusada', 'conferida', 'salva')),
  motivo      text,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_tentativa_cerca_quando ON tentativa_cerca (criado_em DESC);

-- ------------------------------------------------------------------ cerca_mudada
CREATE TABLE cerca_mudada (
  id                uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id        uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  -- Os dois pastos de antes (desativados) e os dois de agora; nova_a fica onde era a_id (mesmos lotes)
  area_a_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  area_b_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  nova_a_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  nova_b_id         uuid        NOT NULL UNIQUE REFERENCES area (id) ON DELETE RESTRICT,
  -- A cerca nova, já com as pontas prolongadas
  linha             geometry(LineString, 4674) NOT NULL,
  data              date        NOT NULL,
  usuario_id        uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  processamento_id  bigint      REFERENCES processamento (id) ON DELETE RESTRICT,
  criado_em         timestamptz NOT NULL DEFAULT now(),
  CHECK (area_a_id <> area_b_id AND nova_a_id <> nova_b_id
         AND nova_a_id NOT IN (area_a_id, area_b_id) AND nova_b_id NOT IN (area_a_id, area_b_id))
);
CREATE INDEX ix_cerca_mudada_fazenda ON cerca_mudada (fazenda_id, data DESC);

-- Os registros de história não mudam nem são apagados
CREATE FUNCTION historico_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Registro de histórico (%) não pode ser mudado nem apagado', TG_TABLE_NAME;
END $$;
CREATE TRIGGER tg_cerca_mudada_historico BEFORE UPDATE OR DELETE ON cerca_mudada
  FOR EACH ROW EXECUTE FUNCTION historico_imutavel();
CREATE TRIGGER tg_area_nome_historico BEFORE UPDATE OR DELETE ON area_nome
  FOR EACH ROW EXECUTE FUNCTION historico_imutavel();
