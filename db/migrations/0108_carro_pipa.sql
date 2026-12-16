-- Carro-pipa que encheu uma cisterna ou caixa d'água (ficha da estrutura, na Manutenção).
--
-- Cada viagem é uma linha: o dia, quantos litros vieram e, para quem vê dinheiro, quanto custou. O custo entra nos
-- gastos da fazenda direto daqui, como o custo do conserto (não vira despesa: não é lançado duas vezes). Como a
-- cisterna ficou depois da viagem é uma medição do nível (medicao_agua), gravada junto quando o produtor informa.
--
-- Não se edita: lançou errado, exclui (cancelado_em) e lança de novo. O envio (gerado no celular a cada formulário
-- aberto) faz o reenvio sem sinal não gravar a mesma viagem duas vezes.
--
-- Para desfazer: DROP TABLE carro_pipa; DROP FUNCTION carro_pipa_conferir, carro_pipa_so_excluir;

CREATE TABLE carro_pipa (
  id             bigint         GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id     uuid           NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  estrutura_id   bigint         NOT NULL REFERENCES estrutura (id) ON DELETE CASCADE,
  -- Dia em que o carro-pipa encheu (pode ser antes do envio, quando foi lançado sem sinal)
  data           date           NOT NULL,
  -- Litros que vieram (somando as viagens do dia, se foi mais de uma)
  litros         integer        NOT NULL CHECK (litros BETWEEN 100 AND 1000000),
  -- Quanto custou; nulo: não informado (ou lançado por quem não vê dinheiro)
  valor          numeric(12, 2) CHECK (valor IS NULL OR (valor >= 0 AND valor <= 100000000)),
  usuario_id     uuid           NOT NULL REFERENCES usuario (id) ON DELETE RESTRICT,
  envio          uuid,
  criado_em      timestamptz    NOT NULL DEFAULT now(),
  cancelado_em   timestamptz,
  cancelado_por  uuid           REFERENCES usuario (id) ON DELETE RESTRICT,
  CHECK ((cancelado_em IS NULL) = (cancelado_por IS NULL))
);
CREATE INDEX ix_carro_pipa_estrutura ON carro_pipa (estrutura_id, data DESC, id DESC);
CREATE INDEX ix_carro_pipa_fazenda ON carro_pipa (fazenda_id, data DESC);
CREATE UNIQUE INDEX ux_carro_pipa_envio ON carro_pipa (fazenda_id, envio) WHERE envio IS NOT NULL;

-- Só cisterna e caixa d'água da mesma fazenda (poço e água encanada não se enchem de carro-pipa na conta)
CREATE FUNCTION carro_pipa_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM estrutura WHERE id = NEW.estrutura_id AND fazenda_id = NEW.fazenda_id
                   AND tipo IN ('cisterna', 'caixa_dagua')) THEN
    RAISE EXCEPTION 'A estrutura % não é cisterna nem caixa d''água desta fazenda', NEW.estrutura_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_carro_pipa_conferir BEFORE INSERT ON carro_pipa
  FOR EACH ROW EXECUTE FUNCTION carro_pipa_conferir();

-- Não se apaga nem se edita: só a exclusão lógica, uma vez
CREATE FUNCTION carro_pipa_so_excluir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF TG_OP = 'DELETE' THEN
    RAISE EXCEPTION 'O carro-pipa não pode ser apagado: use a exclusão (cancelado_em)';
  END IF;
  IF OLD.cancelado_em IS NOT NULL OR NEW.cancelado_em IS NULL
     OR (to_jsonb(NEW) - 'cancelado_em' - 'cancelado_por') <> (to_jsonb(OLD) - 'cancelado_em' - 'cancelado_por') THEN
    RAISE EXCEPTION 'O carro-pipa só pode ser excluído, nunca editado';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_carro_pipa_so_excluir BEFORE UPDATE OR DELETE ON carro_pipa
  FOR EACH ROW EXECUTE FUNCTION carro_pipa_so_excluir();
