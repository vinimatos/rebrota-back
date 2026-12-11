-- Animal individual, opcional (entrega 7). O lote continua sendo a unidade das contas (quantidade, peso médio, UA, água,
-- comida); o produtor pode, se quiser, cadastrar os animais do lote pelo brinco e pesar cada um. A média dos animais
-- pesados num dia vira a pesagem do lote só quando o produtor pede ("usar a média como pesagem do lote").
--
-- animal: brinco único na fazenda entre os ativos; sexo, raça e nascimento opcionais. Sai do cadastro com saiu_em e o
--   motivo (nunca se apaga), e pode mudar de lote dentro da mesma fazenda.
-- pesagem_animal: o peso de um animal num dia e como foi medido (balança, fita, estimado a olho). Não se edita nem se
--   apaga: lançou errado, lança uma correção (corrige_id), como na pesagem do lote. A estimativa nunca vira peso aferido.
-- O envio (código do formulário) faz o reenvio sem sinal não gravar duas vezes.
--
-- Para desfazer: DROP TABLE pesagem_animal; DROP TABLE animal; DROP FUNCTION animal_conferir, pesagem_animal_imutavel,
--                pesagem_animal_conferir;

CREATE TABLE animal (
  id            uuid        PRIMARY KEY DEFAULT gen_random_uuid(),
  fazenda_id    uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  -- Lote apagado de vez (só o suporte, cadastro de teste) leva os animais dele junto
  lote_id       uuid        NOT NULL REFERENCES lote (id) ON DELETE CASCADE,
  brinco        text        NOT NULL CHECK (brinco = btrim(brinco) AND length(brinco) BETWEEN 1 AND 30),
  sexo          text        CHECK (sexo IS NULL OR sexo IN ('macho', 'femea')),
  raca          text        CHECK (raca IS NULL OR length(btrim(raca)) BETWEEN 1 AND 60),
  nascimento    date,
  saiu_em       date,
  saida_motivo  text        CHECK (saida_motivo IS NULL OR saida_motivo IN ('vendido', 'morreu', 'outro')),
  usuario_id    uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  envio         uuid,
  criado_em     timestamptz NOT NULL DEFAULT now(),
  CHECK ((saiu_em IS NULL) = (saida_motivo IS NULL)),
  CHECK (nascimento IS NULL OR saiu_em IS NULL OR saiu_em >= nascimento)
);
CREATE UNIQUE INDEX ux_animal_brinco ON animal (fazenda_id, lower(brinco)) WHERE saiu_em IS NULL;
CREATE UNIQUE INDEX ux_animal_envio ON animal (fazenda_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_animal_lote ON animal (lote_id) WHERE saiu_em IS NULL;

-- O lote tem de ser da mesma fazenda
CREATE FUNCTION animal_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM lote WHERE id = NEW.lote_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O lote % não é da fazenda do animal', NEW.lote_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_animal_conferir BEFORE INSERT OR UPDATE OF lote_id, fazenda_id ON animal
  FOR EACH ROW EXECUTE FUNCTION animal_conferir();

CREATE TABLE pesagem_animal (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE RESTRICT,
  animal_id   uuid        NOT NULL REFERENCES animal (id) ON DELETE CASCADE,
  data        date        NOT NULL,
  peso_kg     numeric(6, 1) NOT NULL CHECK (peso_kg BETWEEN 1 AND 2000),
  metodo      text        NOT NULL CHECK (metodo IN ('balanca', 'fita', 'estimado')),
  -- A pesagem que esta corrige (a corrigida sai das contas e fica guardada)
  corrige_id  bigint      REFERENCES pesagem_animal (id) ON DELETE CASCADE,
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  envio       uuid,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_pesagem_animal ON pesagem_animal (animal_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_pesagem_animal_corrige ON pesagem_animal (corrige_id) WHERE corrige_id IS NOT NULL;
CREATE UNIQUE INDEX ux_pesagem_animal_envio ON pesagem_animal (fazenda_id, envio) WHERE envio IS NOT NULL;

-- O animal é da fazenda; a correção é do mesmo animal
CREATE FUNCTION pesagem_animal_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM animal WHERE id = NEW.animal_id AND fazenda_id = NEW.fazenda_id) THEN
    RAISE EXCEPTION 'O animal % não é desta fazenda', NEW.animal_id USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.corrige_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pesagem_animal WHERE id = NEW.corrige_id AND animal_id = NEW.animal_id) THEN
    RAISE EXCEPTION 'A pesagem corrigida não é do mesmo animal' USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_pesagem_animal_conferir BEFORE INSERT ON pesagem_animal
  FOR EACH ROW EXECUTE FUNCTION pesagem_animal_conferir();

-- Não se edita nem se apaga; a única exceção é o "apagar lote de vez" do suporte, que leva os animais do lote junto
CREATE FUNCTION pesagem_animal_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' AND coalesce(current_setting('rebrota.apagar_lote', true), '') <> '' THEN RETURN OLD; END IF;
  RAISE EXCEPTION 'Pesagem do animal não se edita nem se apaga: registre uma correção';
END $$;
CREATE TRIGGER tg_pesagem_animal_imutavel BEFORE UPDATE OR DELETE ON pesagem_animal
  FOR EACH ROW EXECUTE FUNCTION pesagem_animal_imutavel();
