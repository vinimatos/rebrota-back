-- Fonte de água reserva do lote (Fase A, entrega 3). O lote continua bebendo numa fonte principal (lote.represa_id ou
-- lote.estrutura_agua_id, como antes) e pode ter uma reserva: para onde ele vai quando a principal acabar. A conta da
-- autonomia passa a contar a reserva recebendo esse gado a partir do dia em que a principal acaba.
-- A reserva é uma represa ou uma fonte da manutenção (cisterna, caixa d'água, poço, água encanada), nunca as duas, e nunca a
-- mesma da principal: se o lote passar a beber na reserva como principal, a reserva é limpa sozinha.
--
-- Para desfazer: DROP TRIGGER tg_lote_reserva ON lote; DROP FUNCTION lote_conferir_reserva;
--                ALTER TABLE lote DROP COLUMN reserva_represa_id, DROP COLUMN reserva_estrutura_id;

ALTER TABLE lote
  ADD COLUMN reserva_represa_id   uuid   REFERENCES area (id) ON DELETE SET NULL,
  ADD COLUMN reserva_estrutura_id bigint REFERENCES estrutura (id) ON DELETE SET NULL,
  ADD CONSTRAINT ck_lote_uma_reserva CHECK (reserva_represa_id IS NULL OR reserva_estrutura_id IS NULL);

CREATE FUNCTION lote_conferir_reserva() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  -- A reserva que virou a principal deixa de ser reserva
  IF NEW.reserva_represa_id IS NOT NULL AND NEW.reserva_represa_id = NEW.represa_id THEN NEW.reserva_represa_id := NULL; END IF;
  IF NEW.reserva_estrutura_id IS NOT NULL AND NEW.reserva_estrutura_id = NEW.estrutura_agua_id THEN NEW.reserva_estrutura_id := NULL; END IF;
  IF NEW.reserva_represa_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM area a WHERE a.id = NEW.reserva_represa_id AND a.fazenda_id = NEW.fazenda_id AND a.tipo = 'represa' AND a.ativa) THEN
    RAISE EXCEPTION 'A represa reserva % não é desta fazenda', NEW.reserva_represa_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.reserva_estrutura_id IS NOT NULL AND NOT EXISTS (
       SELECT 1 FROM estrutura WHERE id = NEW.reserva_estrutura_id AND fazenda_id = NEW.fazenda_id
         AND tipo IN ('cisterna', 'caixa_dagua', 'poco', 'agua_encanada') AND cancelado_em IS NULL) THEN
    RAISE EXCEPTION 'A fonte reserva % não é desta fazenda ou não é fonte de água', NEW.reserva_estrutura_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_reserva BEFORE INSERT OR UPDATE OF represa_id, estrutura_agua_id, reserva_represa_id, reserva_estrutura_id ON lote
  FOR EACH ROW EXECUTE FUNCTION lote_conferir_reserva();
