-- Passagens do satélite sobre cada fazenda, com nuvem ou sem.
--
-- A tela mostra a foto boa mais recente (80% ou mais da área limpa). Na época de chuva o satélite passa e a nuvem cobre
-- a fazenda: a leitura fica inválida, ou nem existe (área sem nenhum pixel limpo, ou cena com mais de 60% de nuvem, que
-- o job nem baixa). Sem saber que o satélite passou, "Foto do satélite de 8 de dezembro (há 8 dias)" parece o sistema
-- parado. O job (pipeline/job_satelite.py) grava aqui cada cena Sentinel-2 que cobre a fazenda e que ele conferiu: lida
-- sem erro, já lida antes, ou com nuvem demais na cena inteira para valer a leitura. Cena que deu erro não entra (a
-- próxima rodada tenta de novo), para o aviso nunca culpar a nuvem por uma falha de leitura.
--
-- A aplicação junta as passagens depois da foto do topo no aviso "Nas passagens de 10 e 13 de dezembro, as nuvens
-- cobriram a fazenda." (LeituraDoPastoService.Resumir).
--
-- Para desfazer: DROP TABLE passagem_satelite;

CREATE TABLE passagem_satelite (
  fazenda_id  uuid        NOT NULL REFERENCES fazenda (id) ON DELETE CASCADE,
  -- Id da cena no catálogo STAC (o mesmo de imagem.cena_id); dois tiles no mesmo dia são duas linhas
  cena_id     text        NOT NULL,
  data        date        NOT NULL,
  satelite    text        NOT NULL,
  nuvem_cena  double precision CHECK (nuvem_cena BETWEEN 0 AND 100),
  criado_em   timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (fazenda_id, cena_id)
);

-- O aviso procura as passagens de uma fazenda depois de uma data
CREATE INDEX ix_passagem_satelite_data ON passagem_satelite (fazenda_id, data);
