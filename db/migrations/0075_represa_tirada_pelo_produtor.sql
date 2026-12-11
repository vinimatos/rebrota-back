-- O produtor tira da lista a represa que não é represa (o satélite achou água onde não tem, uma baixada que só enche na
-- chuva) ou que ele não quer acompanhar: ela só sai da lista (ativa = false), nada se apaga (desenho, leituras, nível e
-- profundidade ficam), e volta quando ele quiser. Guarda quando e quem tirou, para a área técnica e o suporte saberem que
-- foi o produtor (a represa desligada pela área técnica não tem tirada_em e o produtor não a traz de volta).
-- A reimportação do satélite só troca o desenho (0013): a represa tirada continua fora da lista.
--
-- Para desfazer: DROP TRIGGER tg_area_tirada ON area; DROP FUNCTION area_limpar_tirada;
--                ALTER TABLE area DROP CONSTRAINT ck_area_tirada, DROP COLUMN tirada_em, DROP COLUMN tirada_por;

-- Sem ON DELETE: o usuário não se apaga enquanto houver o que ele fez (como em alteracao)
ALTER TABLE area ADD COLUMN tirada_em timestamptz, ADD COLUMN tirada_por uuid REFERENCES usuario (id);

-- Só represa é tirada, e a tirada está fora da lista; quando e quem andam juntos
ALTER TABLE area ADD CONSTRAINT ck_area_tirada CHECK (
  (tirada_em IS NULL) = (tirada_por IS NULL) AND (tirada_em IS NULL OR (tipo = 'represa' AND NOT ativa)));

-- Voltou para a lista (pelo produtor ou pela área técnica): deixa de ser "tirada"
CREATE FUNCTION area_limpar_tirada() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.ativa AND NOT OLD.ativa THEN
    NEW.tirada_em := NULL;
    NEW.tirada_por := NULL;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_area_tirada BEFORE UPDATE OF ativa ON area
  FOR EACH ROW EXECUTE FUNCTION area_limpar_tirada();
