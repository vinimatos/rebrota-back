# Cadastro só com código de convite

- **Status:** Padrão provisório (validade, usos e freio a confirmar com o responsável)
- **Data:** 2026-12-13

## Contexto

O Rebrota funciona só por convite. Até aqui, qualquer pessoa criava a conta em "Criar meu acesso" e ela nascia em
análise, esperando a área técnica aprovar (migration 0090). O responsável pediu que o cadastro só aconteça com um
código de convite gerado por ele (o suporte, "super admin"), conferido no front e no back, sem jeito de pular.

## Decisão

- **Convite** (`convite`, migration 0098): o suporte gera o código no painel de suporte (`POST api/v1/suporte/convites`).
  12 caracteres sem os que se confundem (sem 0/O e 1/I), em três grupos (`K7QM-4XTR-9PNC`), 60 bits ao acaso. No banco,
  só o SHA-256 do código normalizado e os 4 últimos caracteres para reconhecer na lista: o código aparece uma vez, na
  resposta de gerar (com o endereço `/cadastro?convite=...` para mandar à pessoa).
- **Regras:** vale 30 dias (1 a 365), cria 1 conta (1 a 100) e, com e-mail preenchido, só serve para aquele e-mail
  (cria uma conta só). Revogar é lógico (`POST .../convites/{id}/revogar`) e não apaga as contas já criadas. Gerar e
  revogar entram na trilha do suporte.
- **No banco:** `usos` nunca passa de `usos_maximos` (CHECK), só sobe, o código e quem gerou não mudam, a revogação não
  se desfaz e o convite não se apaga (gatilho `tg_convite_proteger`). A conta guarda o convite (`usuario.convite_id`).
- **Cadastro:** `POST api/v1/cadastro` exige o campo `convite`. O código é conferido e gasto na mesma transação que cria
  a conta, com o convite travado (`SELECT ... FOR UPDATE`): duas pessoas com o último uso ao mesmo tempo, só uma
  entra; código recusado ou login já usado não gastam o uso. Recusa vem no campo `convite` (não existe, usado,
  vencido, revogado) ou `login` (convite de outro e-mail).
- **O convite é a aprovação:** a conta nasce `aprovada`, com a decisão em nome de quem gerou o convite, e recebe o
  e-mail de acesso aprovado. A análise da área técnica continua valendo para os pedidos antigos em análise.
- **Tela:** `POST api/v1/cadastro/convite` (sem login) confere o código antes do resto, sem gastar, e devolve o e-mail
  quando o convite é preso a um. O front só mostra o formulário com o convite aceito, mas quem decide é o cadastro.
- **Freio:** 20 códigos tentados por IP por hora (conferir e cadastrar, `LimiteCadastro.Convite`), além do freio
  público por minuto e das 5 contas por IP por hora. Com 60 bits, adivinhar um código não é viável.

## Consequências

- Ninguém cria conta sem convite; o "Pedido recebido" (em análise) deixa de nascer pelo cadastro.
- O suporte precisa gerar o convite e mandar o código à pessoa (o Rebrota não manda o convite por e-mail).
- A validade padrão, o máximo de usos e o freio por IP ficam a confirmar com o responsável.
