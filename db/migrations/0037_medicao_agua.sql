-- Histórico do nível das cisternas e caixas d'água (Fase A, entrega 1). Até aqui o nível ficava em estrutura.nivel_pct e
-- cada lançamento apagava o anterior: não dava para ver quanto a água baixou nem quem mediu. Agora cada medição é uma linha
-- de medicao_agua, que não se edita nem se apaga (lançou errado: lança de novo, a mais recente vale).
--
-- estrutura.nivel_pct e nivel_em continuam existindo e passam a ser só o resumo da medição mais recente, mantido pelo
-- gatilho abaixo: a conta da autonomia (ServicoAutonomia) lê as mesmas colunas de antes.
-- O nível que já estava gravado vira a primeira medição de cada fonte, sem autor (não se sabe quem mediu).
-- O envio (gerado no celular a cada tela aberta) faz o reenvio sem sinal não gravar a mesma medição duas vezes.
--
-- Para desfazer: DROP TABLE medicao_agua; DROP FUNCTION medicao_agua_conferir, medicao_agua_imutavel, medicao_agua_resumir;

CREATE TABLE medicao_agua (
  id            bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  fazenda_id    uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  estrutura_id  bigint      NOT NULL REFERENCES estrutura (id) ON DELETE CASCADE,
  -- Como estava, de 0 (vazia) a 100 (cheia)
  nivel_pct     smallint    NOT NULL CHECK (nivel_pct BETWEEN 0 AND 100),
  -- Dia em que o produtor viu (pode ser antes do envio, quando foi lançado sem sinal)
  data          date        NOT NULL,
  -- olhado: a olho, como o produtor vê; regua: com régua ou marca na parede
  metodo        text        NOT NULL DEFAULT 'olhado' CHECK (metodo IN ('olhado', 'regua')),
  -- Nulo só nas medições trazidas de antes do histórico
  usuario_id    uuid        REFERENCES usuario (id) ON DELETE RESTRICT,
  envio         uuid,
  criado_em     timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX ix_medicao_agua_estrutura ON medicao_agua (estrutura_id, data DESC, id DESC);
CREATE UNIQUE INDEX ux_medicao_agua_envio ON medicao_agua (fazenda_id, envio) WHERE envio IS NOT NULL;

-- Só cisterna e caixa d'água da mesma fazenda (poço e água encanada contam como fonte que não acaba)
CREATE FUNCTION medicao_agua_conferir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM estrutura WHERE id = NEW.estrutura_id AND fazenda_id = NEW.fazenda_id
                   AND tipo IN ('cisterna', 'caixa_dagua')) THEN
    RAISE EXCEPTION 'A estrutura % não é cisterna nem caixa d''água desta fazenda', NEW.estrutura_id USING ERRCODE = 'check_violation';
  END IF;
  RETURN NEW;
END $$;
CREATE TRIGGER tg_medicao_agua_conferir BEFORE INSERT ON medicao_agua
  FOR EACH ROW EXECUTE FUNCTION medicao_agua_conferir();

-- Medição não se edita nem se apaga: corrige-se lançando outra
CREATE FUNCTION medicao_agua_imutavel() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  RAISE EXCEPTION 'Medição da água não se edita nem se apaga: lance outra';
END $$;
CREATE TRIGGER tg_medicao_agua_imutavel BEFORE UPDATE OR DELETE ON medicao_agua
  FOR EACH ROW EXECUTE FUNCTION medicao_agua_imutavel();

-- O resumo na estrutura é sempre a medição mais recente (pelo dia; no mesmo dia, a última lançada), mesmo quando chega
-- depois uma medição de um dia anterior (enviada sem sinal)
CREATE FUNCTION medicao_agua_resumir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  UPDATE estrutura e SET nivel_pct = m.nivel_pct, nivel_em = m.data
  FROM (SELECT nivel_pct, data FROM medicao_agua WHERE estrutura_id = NEW.estrutura_id ORDER BY data DESC, id DESC LIMIT 1) m
  WHERE e.id = NEW.estrutura_id;
  RETURN NULL;
END $$;
CREATE TRIGGER tg_medicao_agua_resumir AFTER INSERT ON medicao_agua
  FOR EACH ROW EXECUTE FUNCTION medicao_agua_resumir();

-- O nível que já estava gravado vira a primeira medição
INSERT INTO medicao_agua (fazenda_id, estrutura_id, nivel_pct, data, metodo)
SELECT fazenda_id, id, nivel_pct, nivel_em, 'olhado'
FROM estrutura
WHERE nivel_pct IS NOT NULL AND nivel_em IS NOT NULL AND tipo IN ('cisterna', 'caixa_dagua');
