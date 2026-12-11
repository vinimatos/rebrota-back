-- Protocolos de adaptação da ração: quanto dar em cada semana desde que o lote começou, em % do peso vivo (faixa
-- de pct_min a pct_max). A última semana vale "em diante". O produtor cadastra os dele (o app oferece os modelos
-- do Cássio); o "O que ele come" do lote pode seguir um protocolo, qualquer que seja o tipo de ração.

CREATE TABLE protocolo (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  nome        text        NOT NULL CHECK (length(btrim(nome)) BETWEEN 2 AND 60),
  fase        text        NOT NULL CHECK (fase IN ('recria', 'engorda', 'outra')),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX ux_protocolo_nome ON protocolo (fazenda_id, lower(btrim(nome)));

CREATE TABLE protocolo_semana (
  protocolo_id  bigint       NOT NULL REFERENCES protocolo (id) ON DELETE CASCADE,
  semana        integer      NOT NULL CHECK (semana BETWEEN 1 AND 12),
  pct_min       numeric(4, 2) NOT NULL CHECK (pct_min > 0 AND pct_min <= 5),
  pct_max       numeric(4, 2) NOT NULL CHECK (pct_max >= pct_min AND pct_max <= 5),
  PRIMARY KEY (protocolo_id, semana)
);

-- O que o lote come pode seguir um protocolo (da mesma fazenda do lote)
ALTER TABLE suplemento ADD COLUMN protocolo_id bigint REFERENCES protocolo (id) ON DELETE RESTRICT;

CREATE FUNCTION suplemento_protocolo_da_fazenda() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.protocolo_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM protocolo p JOIN lote l ON l.fazenda_id = p.fazenda_id WHERE p.id = NEW.protocolo_id AND l.id = NEW.lote_id) THEN
    RAISE EXCEPTION 'O protocolo precisa ser da fazenda do lote';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_suplemento_protocolo BEFORE INSERT ON suplemento FOR EACH ROW EXECUTE FUNCTION suplemento_protocolo_da_fazenda();

-- O registro do que o lote come continua só podendo ser encerrado: agora também sem trocar o protocolo
CREATE OR REPLACE FUNCTION suplemento_so_fechar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    IF apagando_o_lote(OLD.lote_id) THEN RETURN OLD; END IF;
    RAISE EXCEPTION 'O registro do que o lote come não pode ser apagado';
  END IF;
  IF OLD.ate IS NOT NULL OR NEW.ate IS NULL
     OR NEW.lote_id <> OLD.lote_id OR NEW.tipo <> OLD.tipo OR NEW.nome IS DISTINCT FROM OLD.nome
     OR NEW.kg_dia_por_animal <> OLD.kg_dia_por_animal OR NEW.preco_kg IS DISTINCT FROM OLD.preco_kg OR NEW.desde <> OLD.desde
     OR NEW.protocolo_id IS DISTINCT FROM OLD.protocolo_id THEN
    RAISE EXCEPTION 'O registro do que o lote come só pode ser encerrado, nunca editado';
  END IF;
  RETURN NEW;
END $$;
