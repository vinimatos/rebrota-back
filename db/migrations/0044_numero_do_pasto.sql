-- Número fixo de cada pasto da fazenda (1, 2, 3...): é o que aparece no mapa e no cartão de "Meus pastos" e de
-- "O que mudou", e não muda com a ordem da lista nem com a foto nova do satélite.
-- Regra (gatilho): área nova ou reativada recebe o menor número livre entre as áreas ativas da fazenda. Como dividir,
-- juntar e mudar cerca desativam as áreas antigas antes de criar as novas, a primeira parte de uma divisão fica com o
-- número da área dividida, e o pasto juntado com o menor dos dois. Desfazer a divisão devolve o número de antes (se
-- ninguém o pegou). Área desativada guarda o número, mas não o prende. Represa não tem número (não entra na lista).
--
-- Para desfazer: DROP TRIGGER tg_area_numerar ON area; DROP FUNCTION area_numerar; DROP INDEX ux_area_numero;
--                ALTER TABLE area DROP COLUMN numero;

ALTER TABLE area ADD COLUMN numero smallint CHECK (numero IS NULL OR numero >= 1);

-- As áreas que já existem: pastos e piquetes em ordem de nome, a caatinga depois
WITH n AS (
  SELECT id, row_number() OVER (PARTITION BY fazenda_id ORDER BY tipo = 'caatinga', lower(nome), id) AS numero
  FROM area WHERE ativa AND tipo <> 'represa'
)
UPDATE area a SET numero = n.numero FROM n WHERE a.id = n.id;

CREATE UNIQUE INDEX ux_area_numero ON area (fazenda_id, numero) WHERE ativa AND numero IS NOT NULL;

CREATE FUNCTION area_numerar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.tipo = 'represa' THEN
    NEW.numero := NULL;
    RETURN NEW;
  END IF;
  IF NOT NEW.ativa THEN RETURN NEW; END IF;
  IF NEW.numero IS NULL OR EXISTS (
    SELECT 1 FROM area o WHERE o.fazenda_id = NEW.fazenda_id AND o.ativa AND o.numero = NEW.numero AND o.id <> NEW.id
  ) THEN
    -- Duas áreas novas ao mesmo tempo na mesma fazenda não pegam o mesmo número
    PERFORM pg_advisory_xact_lock(hashtext('area_numero:' || NEW.fazenda_id::text));
    SELECT min(g) INTO NEW.numero
    FROM generate_series(1, (SELECT count(*)::int + 1 FROM area WHERE fazenda_id = NEW.fazenda_id AND ativa)) g
    WHERE NOT EXISTS (
      SELECT 1 FROM area o WHERE o.fazenda_id = NEW.fazenda_id AND o.ativa AND o.numero = g AND o.id <> NEW.id
    );
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_numerar BEFORE INSERT OR UPDATE OF ativa, tipo, numero ON area
  FOR EACH ROW EXECUTE FUNCTION area_numerar();
