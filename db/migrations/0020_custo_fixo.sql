-- Custos fixos da fazenda (vaqueiro, diesel, manutenção...): valor por mês. O que se repete (salário) vale todo mês
-- desde o mês de início até o mês em que o produtor parar (ate_mes). A divisão entre os lotes é pelo peso (UA),
-- na regra (ServicoCustos).

CREATE TABLE custo_fixo (
  id          bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  categoria   text        NOT NULL CHECK (categoria IN ('mao_de_obra', 'diesel', 'manutencao', 'energia', 'outros')),
  descricao   text        CHECK (descricao IS NULL OR length(btrim(descricao)) BETWEEN 1 AND 60),
  valor       numeric(12, 2) NOT NULL CHECK (valor > 0 AND valor <= 10000000),
  mes         date        NOT NULL CHECK (extract(day FROM mes) = 1),
  todo_mes    boolean     NOT NULL,
  -- Último mês em que vale (só no que se repete; nulo = continua)
  ate_mes     date        CHECK (ate_mes IS NULL OR (todo_mes AND extract(day FROM ate_mes) = 1 AND ate_mes >= mes)),
  usuario_id  uuid        NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  criado_em   timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_custo_fixo_fazenda ON custo_fixo (fazenda_id, mes DESC, id DESC);

-- Lançamento não se edita: a única mudança aceita é parar o que se repete (uma vez)
CREATE FUNCTION custo_fixo_so_parar() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF OLD.ate_mes IS NOT NULL OR NEW.ate_mes IS NULL OR NEW.fazenda_id <> OLD.fazenda_id OR NEW.categoria <> OLD.categoria
     OR NEW.descricao IS DISTINCT FROM OLD.descricao OR NEW.valor <> OLD.valor OR NEW.mes <> OLD.mes OR NEW.todo_mes <> OLD.todo_mes THEN
    RAISE EXCEPTION 'O custo fixo só pode ser parado, uma vez';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_custo_fixo_so_parar BEFORE UPDATE ON custo_fixo FOR EACH ROW EXECUTE FUNCTION custo_fixo_so_parar();
