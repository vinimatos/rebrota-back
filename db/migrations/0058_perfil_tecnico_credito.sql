-- Perfil novo: técnico de campo e agente de crédito ao mesmo tempo ('tecnico_credito').
--
-- Quem acompanha a fazenda no campo muitas vezes é o mesmo que analisa o financiamento. Com este perfil a pessoa faz
-- tudo o que o técnico de campo faz (consulta por CAR, envio do relatório ao produtor) e tudo o que o agente de crédito
-- faz (pedir para ver os dados da fazenda e abrir o retrato com a autorização do dono). No login ela recebe os dois
-- papéis; aqui, o CHECK do perfil aceita o valor novo e o gatilho de inserção da autorização aceita os dois perfis de
-- crédito.
--
-- Para desfazer: UPDATE usuario SET perfil = 'credito' WHERE perfil = 'tecnico_credito'; voltar o CHECK de usuario.perfil
--                para ('produtor', 'admin', 'tecnico', 'credito') e a função autorizacao_dados_inserir à versão da 0057.

ALTER TABLE usuario DROP CONSTRAINT usuario_perfil_check;
ALTER TABLE usuario ADD CONSTRAINT usuario_perfil_check CHECK (perfil IN ('produtor', 'admin', 'tecnico', 'credito', 'tecnico_credito'));

CREATE OR REPLACE FUNCTION autorizacao_dados_inserir() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  -- O mesmo formulário de novo: o índice único recusa (ou o ON CONFLICT ignora) sem trocar a anterior por uma que não
  -- vai existir
  IF EXISTS (SELECT 1 FROM autorizacao_dados d WHERE d.pedido_por = NEW.pedido_por AND d.envio = NEW.envio) THEN
    RETURN NEW;
  END IF;
  IF NEW.recusado_em IS NOT NULL OR NEW.revogado_em IS NOT NULL OR NEW.substituida_por IS NOT NULL THEN
    RAISE EXCEPTION 'A autorização começa sem resposta' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.profissional_id AND u.perfil IN ('credito', 'tecnico_credito') AND u.ativo) THEN
    RAISE EXCEPTION 'Só o agente de crédito com acesso ativo vê os dados da fazenda' USING ERRCODE = 'check_violation';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM usuario u WHERE u.id = NEW.produtor_id AND u.perfil = 'produtor' AND u.ativo) THEN
    RAISE EXCEPTION 'Quem autoriza é um produtor com acesso ativo' USING ERRCODE = 'check_violation';
  END IF;
  IF NEW.consulta_id IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM consulta_car c WHERE c.id = NEW.consulta_id AND c.usuario_id = NEW.profissional_id) THEN
    RAISE EXCEPTION 'O pedido sai de uma consulta do próprio agente' USING ERRCODE = 'check_violation';
  END IF;

  IF NEW.pedido_por = 'profissional' THEN
    IF NEW.aceito_em IS NOT NULL THEN
      RAISE EXCEPTION 'O pedido do agente começa esperando a resposta do produtor' USING ERRCODE = 'check_violation';
    END IF;
    -- Pela fazenda: o destinatário é o dono, e o agente está na equipe dela ou já foi autorizado nela (renovação)
    IF NEW.fazenda_id IS NOT NULL THEN
      IF NOT EXISTS (SELECT 1 FROM fazenda f WHERE f.id = NEW.fazenda_id AND f.usuario_id = NEW.produtor_id) THEN
        RAISE EXCEPTION 'O pedido vai para o dono da fazenda' USING ERRCODE = 'check_violation';
      END IF;
      IF NOT EXISTS (SELECT 1 FROM fazenda_acesso a WHERE a.fazenda_id = NEW.fazenda_id AND a.usuario_id = NEW.profissional_id
                       AND a.removido_em IS NULL)
         AND NOT EXISTS (SELECT 1 FROM autorizacao_dados d WHERE d.fazenda_id = NEW.fazenda_id
                           AND d.profissional_id = NEW.profissional_id AND d.aceito_em IS NOT NULL) THEN
        RAISE EXCEPTION 'Pela fazenda, só quem está na equipe dela ou já foi autorizado nela' USING ERRCODE = 'check_violation';
      END IF;
    END IF;
  ELSE
    -- O produtor autoriza direto, pela fazenda dele
    IF NEW.consulta_id IS NOT NULL THEN
      RAISE EXCEPTION 'A autorização direta não sai de uma consulta' USING ERRCODE = 'check_violation';
    END IF;
    PERFORM autorizacao_dados_conferir_aceite(NEW);
    PERFORM autorizacao_dados_substituir(NEW);
  END IF;
  RETURN NEW;
END $$;
