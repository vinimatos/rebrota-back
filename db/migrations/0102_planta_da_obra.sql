-- A planta do projeto na obra de curral: o produtor manda a foto ou o PDF da planta baixa, o servidor lê em segundo
-- plano (as medidas viram um desenho com recintos, cercas, porteiras e equipamentos), confere as contas e mostra para
-- o produtor conferir antes de pôr no mapa. Fica guardada com a obra.
--
-- Uma planta valendo por obra: mandar outra troca (a anterior fica, com trocada_em). Não se apaga.
--   situacao: lendo (na fila), lida (esperando a conferência), falhou (falha diz por quê), conferida ("Está certo").
--   leitura: o JSON da leitura (esquema em src/Rebrota.Api/Infrastructure/Planta/esquema-planta.json).
--   tentativas: quantas vezes a leitura foi tentada (falha passageira tenta de novo, até 3).
--
-- Para desfazer (antes de haver plantas em produção): DROP TABLE melhoria_planta;

CREATE TABLE melhoria_planta (
  id            bigint      GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
  melhoria_id   bigint      NOT NULL REFERENCES melhoria (id) ON DELETE CASCADE,
  fazenda_id    uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  tipo          text        NOT NULL CHECK (tipo IN ('image/jpeg', 'image/png', 'image/webp', 'application/pdf')),
  conteudo      bytea       NOT NULL CHECK (octet_length(conteudo) BETWEEN 1 AND 20971520),
  nome_arquivo  text        CHECK (nome_arquivo IS NULL OR length(nome_arquivo) BETWEEN 1 AND 200),
  situacao      text        NOT NULL DEFAULT 'lendo' CHECK (situacao IN ('lendo', 'lida', 'falhou', 'conferida')),
  falha         text        CHECK (falha IS NULL OR falha IN ('nao_entendida', 'indisponivel', 'recusada')),
  leitura       jsonb,
  tentativas    int         NOT NULL DEFAULT 0 CHECK (tentativas >= 0),
  modelo        text,
  usuario_id    uuid        NOT NULL REFERENCES usuario (id),
  envio         uuid,
  criado_em     timestamptz NOT NULL DEFAULT now(),
  lida_em       timestamptz,
  conferida_em  timestamptz,
  conferida_por uuid        REFERENCES usuario (id),
  trocada_em    timestamptz,
  CHECK ((situacao IN ('lida', 'conferida')) = (leitura IS NOT NULL)),
  CHECK ((situacao = 'falhou') = (falha IS NOT NULL))
);
CREATE UNIQUE INDEX ux_melhoria_planta_valendo ON melhoria_planta (melhoria_id) WHERE trocada_em IS NULL;
CREATE UNIQUE INDEX ux_melhoria_planta_envio ON melhoria_planta (melhoria_id, envio) WHERE envio IS NOT NULL;
CREATE INDEX ix_melhoria_planta_lendo ON melhoria_planta (id) WHERE situacao = 'lendo' AND trocada_em IS NULL;
CREATE TRIGGER tg_melhoria_planta_conferir BEFORE INSERT OR UPDATE ON melhoria_planta
  FOR EACH ROW EXECUTE FUNCTION melhoria_filha_da_fazenda();
CREATE TRIGGER tg_melhoria_planta_nao_apaga BEFORE DELETE ON melhoria_planta FOR EACH ROW EXECUTE FUNCTION lancamento_nao_apaga();
