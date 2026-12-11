-- O lote pode beber em mais de uma água ao mesmo tempo (pasto aberto com duas represas, por exemplo). Só acréscimos.
--
-- A água de hoje continua em lote.represa_id ou lote.estrutura_agua_id, como sempre: tudo o que já lê essas colunas
-- continua igual. As outras águas onde o lote também bebe ficam em lote_agua_outra (represa ou fonte da manutenção).
-- Na conta de até quando a água dá, o que o lote bebe se divide em partes iguais entre as águas dele.
--
-- Regras no banco:
--   * a outra água é da mesma fazenda (represa, ou cisterna, caixa d'água, poço e água encanada não cancelados);
--   * a mesma água de hoje não entra de novo como outra; lote sem água de hoje: a outra vira a de hoje;
--   * a reserva (para onde vai se a água acabar) nunca é uma das águas de hoje: entrando como outra, a reserva é limpa;
--   * a água de hoje que sai (desmarcada na represa, por exemplo) dá lugar à primeira das outras, se houver.
--
-- Para desfazer: DROP TRIGGER tg_lote_agua_promover ON lote; DROP TABLE lote_agua_outra;
--                DROP FUNCTION lote_agua_promover, lote_agua_outra_conferir;

CREATE TABLE lote_agua_outra (
  id           bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  lote_id      uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  represa_id   uuid        REFERENCES area (id) ON DELETE CASCADE,
  estrutura_id bigint      REFERENCES estrutura (id) ON DELETE CASCADE,
  criado_em    timestamptz NOT NULL DEFAULT now(),
  CHECK ((represa_id IS NULL) <> (estrutura_id IS NULL))
);
CREATE UNIQUE INDEX ux_lote_agua_outra_represa ON lote_agua_outra (lote_id, represa_id) WHERE represa_id IS NOT NULL;
CREATE UNIQUE INDEX ux_lote_agua_outra_estrutura ON lote_agua_outra (lote_id, estrutura_id) WHERE estrutura_id IS NOT NULL;
CREATE INDEX ix_lote_agua_outra_represa ON lote_agua_outra (represa_id) WHERE represa_id IS NOT NULL;
CREATE INDEX ix_lote_agua_outra_estrutura ON lote_agua_outra (estrutura_id) WHERE estrutura_id IS NOT NULL;

CREATE FUNCTION lote_agua_outra_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE l lote%ROWTYPE;
BEGIN
  SELECT * INTO l FROM lote WHERE id = NEW.lote_id;
  IF NEW.represa_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM area a WHERE a.id = NEW.represa_id AND a.fazenda_id = l.fazenda_id AND a.tipo = 'represa' AND a.ativa) THEN
    RAISE EXCEPTION 'A represa % não é desta fazenda', NEW.represa_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.estrutura_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM estrutura WHERE id = NEW.estrutura_id AND fazenda_id = l.fazenda_id
         AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada') AND cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'A fonte % não é desta fazenda ou não é fonte de água', NEW.estrutura_id USING ERRCODE = 'check_violation';
  END IF;
  -- A mesma água de hoje não entra de novo
  IF NEW.represa_id = l.represa_id OR NEW.estrutura_id = l.estrutura_agua_id THEN RETURN NULL; END IF;
  -- A reserva que passa a ser água de hoje deixa de ser reserva
  IF NEW.represa_id = l.reserva_represa_id OR NEW.estrutura_id = l.reserva_estrutura_id THEN
    UPDATE lote SET reserva_represa_id = NULL, reserva_estrutura_id = NULL WHERE id = l.id;
  END IF;
  -- Lote sem água de hoje: esta vira a de hoje
  IF l.represa_id IS NULL AND l.estrutura_agua_id IS NULL THEN
    UPDATE lote SET represa_id = NEW.represa_id, estrutura_agua_id = NEW.estrutura_id WHERE id = l.id;
    RETURN NULL;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_agua_outra_conferir BEFORE INSERT ON lote_agua_outra
  FOR EACH ROW EXECUTE FUNCTION lote_agua_outra_conferir();

CREATE FUNCTION lote_agua_promover() RETURNS trigger LANGUAGE plpgsql AS $$
DECLARE o lote_agua_outra%ROWTYPE;
BEGIN
  -- A outra água que virou a de hoje sai das outras
  DELETE FROM lote_agua_outra WHERE lote_id = NEW.id AND (represa_id = NEW.represa_id OR estrutura_id = NEW.estrutura_agua_id);
  -- Sem a água de hoje: a primeira das outras toma o lugar
  IF NEW.represa_id IS NULL AND NEW.estrutura_agua_id IS NULL THEN
    SELECT * INTO o FROM lote_agua_outra WHERE lote_id = NEW.id ORDER BY id LIMIT 1;
    IF FOUND THEN
      DELETE FROM lote_agua_outra WHERE id = o.id;
      UPDATE lote SET represa_id = o.represa_id, estrutura_agua_id = o.estrutura_id WHERE id = NEW.id;
    END IF;
  END IF;
  RETURN NULL;
END $$;
CREATE TRIGGER tg_lote_agua_promover AFTER UPDATE OF represa_id, estrutura_agua_id ON lote
  FOR EACH ROW EXECUTE FUNCTION lote_agua_promover();
