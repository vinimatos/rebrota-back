-- Venda animal por animal (fase A1 de docs/compra-venda-e-custo-da-arroba.md): o produtor marca os brincos que vão, cada
-- um com o seu peso, e combina a forma do preço (arroba de carcaça, arroba viva, por cabeça ou por quilo), o funrural, a
-- comissão, o frete e as parcelas. A conta é do Core (ServicoVendaPorAnimal); aqui fica o que foi combinado.
--
-- 1. venda ganha o combinado. Nula a forma: a venda pelo lote de antes (quantidade e peso médio), sem nada disso.
--    Na venda animal por animal, valor é o que o produtor recebe (o bruto menos funrural, comissão e frete) e
--    valor_bruto, o que o comprador pagou pelos animais.
-- 2. venda_animal: os brincos de cada venda, com o peso que valeu e o valor de cada um. Um animal só é vendido uma vez.
-- 3. A venda dá saída nos animais (saiu_em, 'vendido'), na mesma transação do repositório.
-- 4. Venda com animais não se cancela por enquanto (não há tela para isso, e cancelar teria de devolver os brincos).
--
-- Para desfazer (antes de haver vendas assim em produção):
--   DROP TABLE venda_animal; DROP FUNCTION venda_animal_conferir, venda_com_animais_nao_cancela;
--   ALTER TABLE venda DROP CONSTRAINT ck_venda_combinado, DROP COLUMN forma_preco, DROP COLUMN rendimento_pct,
--     DROP COLUMN funrural_pct, DROP COLUMN comissao_pct, DROP COLUMN frete, DROP COLUMN valor_bruto, DROP COLUMN parcelas,
--     DROP COLUMN primeira_parcela;

-- 1. O combinado da venda ------------------------------------------------------------------------------------------------
ALTER TABLE venda
  ADD COLUMN forma_preco      text          CHECK (forma_preco IN ('arroba_carcaca', 'arroba_viva', 'cabeca', 'quilo')),
  -- Só na arroba de carcaça: quanto do peso vivo vira carcaça
  ADD COLUMN rendimento_pct   numeric(4, 1) CHECK (rendimento_pct BETWEEN 40 AND 65),
  ADD COLUMN funrural_pct     numeric(4, 2) CHECK (funrural_pct BETWEEN 0 AND 5),
  ADD COLUMN comissao_pct     numeric(4, 2) CHECK (comissao_pct BETWEEN 0 AND 10),
  ADD COLUMN frete            numeric(12, 2) CHECK (frete >= 0 AND frete <= 10000000),
  ADD COLUMN valor_bruto      numeric(14, 2) CHECK (valor_bruto > 0),
  -- Uma parcela: à vista, no dia da venda
  ADD COLUMN parcelas         smallint      CHECK (parcelas BETWEEN 1 AND 12),
  ADD COLUMN primeira_parcela date;

ALTER TABLE venda ADD CONSTRAINT ck_venda_combinado CHECK (
  (forma_preco IS NULL AND rendimento_pct IS NULL AND funrural_pct IS NULL AND comissao_pct IS NULL AND frete IS NULL
     AND valor_bruto IS NULL AND parcelas IS NULL AND primeira_parcela IS NULL)
  OR (forma_preco IS NOT NULL AND funrural_pct IS NOT NULL AND comissao_pct IS NOT NULL AND frete IS NOT NULL
     AND valor_bruto IS NOT NULL AND parcelas IS NOT NULL
     AND (forma_preco = 'arroba_carcaca') = (rendimento_pct IS NOT NULL)
     AND valor <= valor_bruto
     AND (parcelas = 1 OR (primeira_parcela IS NOT NULL AND primeira_parcela >= data))));

-- 2. Os brincos da venda -------------------------------------------------------------------------------------------------
CREATE TABLE venda_animal (
  venda_id   bigint        NOT NULL REFERENCES venda (id) ON DELETE CASCADE,
  animal_id  uuid          NOT NULL REFERENCES animal (id) ON DELETE CASCADE,
  -- O peso que valeu nesta venda (nulo só na venda por cabeça sem peso)
  peso_kg    numeric(6, 1) CHECK (peso_kg IS NULL OR peso_kg BETWEEN 20 AND 1500),
  valor      numeric(14, 2) NOT NULL CHECK (valor >= 0),
  PRIMARY KEY (venda_id, animal_id)
);
CREATE UNIQUE INDEX ux_venda_animal_animal ON venda_animal (animal_id);

-- O animal é do lote da venda, e a venda é animal por animal
CREATE FUNCTION venda_animal_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM venda v JOIN animal a ON a.lote_id = v.lote_id AND a.fazenda_id = v.fazenda_id
                 WHERE v.id = NEW.venda_id AND a.id = NEW.animal_id AND v.forma_preco IS NOT NULL) THEN
    RAISE EXCEPTION 'O animal % não é do lote da venda %', NEW.animal_id, NEW.venda_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_venda_animal_conferir BEFORE INSERT OR UPDATE ON venda_animal FOR EACH ROW EXECUTE FUNCTION venda_animal_conferir();

-- 4. Venda com animais não se cancela -----------------------------------------------------------------------------------
CREATE FUNCTION venda_com_animais_nao_cancela() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.cancelado_em IS NOT NULL AND OLD.cancelado_em IS NULL AND EXISTS (SELECT 1 FROM venda_animal WHERE venda_id = OLD.id) THEN
    RAISE EXCEPTION 'A venda animal por animal não se cancela';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_venda_com_animais_nao_cancela BEFORE UPDATE OF cancelado_em ON venda FOR EACH ROW
  EXECUTE FUNCTION venda_com_animais_nao_cancela();
