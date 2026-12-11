-- Vedação de pasto (diferimento): o produtor tira o gado de um pasto, piquete ou caatinga e deixa o capim acumular para
-- usar na seca. Fica aberta até ele liberar o pasto ou um lote entrar nele (o gatilho de lote_local libera sozinho).
-- Nada se apaga: lançado por engano sai com cancelado_em.
CREATE TABLE vedacao (
  id                 bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id         uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  area_id            uuid        NOT NULL REFERENCES area (id) ON DELETE RESTRICT,
  desde              date        NOT NULL,
  -- Por quantos dias o produtor pensa em deixar vedado (opcional)
  dias               integer     CHECK (dias IS NULL OR dias BETWEEN 1 AND 365),
  liberada_em        date,
  -- Liberada porque um lote entrou no pasto (pelo gatilho), e não pelo botão
  liberada_por_lote  boolean     NOT NULL DEFAULT false,
  usuario_id         uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em          timestamptz NOT NULL DEFAULT now(),
  envio              uuid,
  cancelado_em       timestamptz,
  cancelado_por      uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK (liberada_em IS NULL OR liberada_em >= desde),
  CHECK (NOT liberada_por_lote OR liberada_em IS NOT NULL),
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
-- Uma vedação aberta por área
CREATE UNIQUE INDEX ux_vedacao_aberta ON vedacao (area_id) WHERE liberada_em IS NULL AND cancelado_em IS NULL;
CREATE UNIQUE INDEX ux_vedacao_envio ON vedacao (area_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_vedacao_fazenda ON vedacao (fazenda_id) WHERE cancelado_em IS NULL;

-- A área é da fazenda e não é represa
CREATE FUNCTION vedacao_conferir_area() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM area a WHERE a.id = NEW.area_id AND a.fazenda_id = NEW.fazenda_id AND a.tipo <> 'represa') THEN
    RAISE EXCEPTION 'A área % não é um pasto, piquete ou caatinga da fazenda %', NEW.area_id, NEW.fazenda_id;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_vedacao_area BEFORE INSERT OR UPDATE OF area_id, fazenda_id ON vedacao
  FOR EACH ROW EXECUTE FUNCTION vedacao_conferir_area();

-- Lote entrou num pasto vedado: a vedação acaba no dia em que ele entrou (nunca antes do começo dela)
CREATE FUNCTION vedacao_liberar_pelo_lote() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.area_id IS NOT NULL THEN
    UPDATE vedacao SET liberada_em = GREATEST(NEW.desde, desde), liberada_por_lote = true
    WHERE area_id = NEW.area_id AND liberada_em IS NULL AND cancelado_em IS NULL;
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_lote_local_vedacao AFTER INSERT ON lote_local
  FOR EACH ROW EXECUTE FUNCTION vedacao_liberar_pelo_lote();
