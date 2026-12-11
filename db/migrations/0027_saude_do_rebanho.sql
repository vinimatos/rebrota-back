-- Saúde do rebanho (Entrega 2): o que foi feito em cada lote (vacina, vermífugo, tratamento, doença ou sintoma visto,
-- atendimento do veterinário, morte), a próxima dose (o calendário sanitário) e os remédios guardados, com a validade.
-- O app registra e lembra; não diagnostica nem indica remédio.
--
-- O custo de cada evento entra no relatório financeiro direto daqui (não vira despesa: não é lançado duas vezes).
-- A morte baixa a quantidade do lote na mesma transação (com o registro em lote_alteracao, como a edição do lote) ou,
-- se morreram todos, encerra o lote com o motivo "morreram". Por isso a morte não se exclui pelo app: corrige-se a
-- quantidade do lote. Os outros eventos e os remédios saem com exclusão lógica (cancelado_em), nunca DELETE.
--
-- Para desfazer: DROP TABLE evento_saude; DROP TABLE remedio.

CREATE TABLE evento_saude (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  lote_id        uuid        NOT NULL REFERENCES lote (id) ON DELETE RESTRICT,
  tipo           text        NOT NULL CHECK (tipo IN ('vacina', 'vermifugo', 'tratamento', 'doenca', 'veterinario', 'morte')),
  data           date        NOT NULL,
  -- Vacina, vermífugo ou remédio usado; na doença, o que foi visto; no veterinário, o motivo
  produto        text        CHECK (produto IS NULL OR length(btrim(produto)) BETWEEN 1 AND 80),
  dose           text        CHECK (dose IS NULL OR length(btrim(dose)) BETWEEN 1 AND 60),
  -- Quantos animais receberam (ou morreram, ou estavam doentes)
  animais        integer     CHECK (animais IS NULL OR animais BETWEEN 1 AND 100000),
  custo          numeric(12, 2) CHECK (custo IS NULL OR (custo >= 0 AND custo <= 100000000)),
  observacao     text        CHECK (observacao IS NULL OR char_length(observacao) <= 500),
  -- Quando repetir (reforço da vacina, segunda dose do vermífugo): o calendário sanitário
  proxima_dose   date,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK (proxima_dose IS NULL OR proxima_dose > data),
  CHECK (tipo <> 'morte' OR (animais IS NOT NULL AND proxima_dose IS NULL AND cancelado_em IS NULL)),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_evento_saude_fazenda ON evento_saude (fazenda_id, data DESC, id DESC);
CREATE INDEX ix_evento_saude_lote ON evento_saude (lote_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_evento_saude_envio ON evento_saude (lote_id, envio) WHERE envio IS NOT NULL;

-- O evento não se edita: a única mudança aceita é a exclusão lógica (e nunca da morte, que mexeu no lote)
CREATE FUNCTION evento_saude_so_cancelar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O registro de saúde não pode ser apagado: use a exclusão (cancelado_em)';
  END IF;
  IF OLD.cancelado_em IS NOT NULL OR NEW.cancelado_em IS NULL
     OR (to_jsonb(NEW) - 'cancelado_em' - 'cancelado_por') <> (to_jsonb(OLD) - 'cancelado_em' - 'cancelado_por') THEN
    RAISE EXCEPTION 'O registro de saúde só pode ser excluído, nunca editado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_evento_saude_historico BEFORE UPDATE OR DELETE ON evento_saude
  FOR EACH ROW EXECUTE FUNCTION evento_saude_so_cancelar();

-- O lote tem de ser da mesma fazenda
CREATE FUNCTION evento_saude_conferir_lote() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM lote WHERE id = NEW.lote_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote % não é da fazenda %', NEW.lote_id, NEW.fazenda_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_evento_saude_lote BEFORE INSERT ON evento_saude
  FOR EACH ROW EXECUTE FUNCTION evento_saude_conferir_lote();

-- ------------------------------------------------------------------ remedio
-- Remédios e vacinas guardados na fazenda, com a validade. "Acabou" ou "joguei fora" sai da lista (cancelado_em).
CREATE TABLE remedio (
  id             bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome           text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 1 AND 80),
  -- Em palavras do produtor: "2 frascos de 50 ml", "meia caixa"
  quantidade     text        CHECK (quantidade IS NULL OR length(btrim(quantidade)) BETWEEN 1 AND 60),
  validade       date,
  usuario_id     uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em      timestamptz NOT NULL DEFAULT now(),
  envio          uuid,
  cancelado_em   timestamptz,
  cancelado_por  uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_remedio_fazenda ON remedio (fazenda_id) WHERE cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_remedio_envio ON remedio (fazenda_id, envio) WHERE envio IS NOT NULL;
