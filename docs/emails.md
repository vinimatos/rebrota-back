# E-mails do Rebrota: o padrão

Todo e-mail que o Rebrota manda sai de `ModelosDeEmail` (API) com as frases de `emails` (e, para o estoque, de
`estoque`) no `frases.pt-BR.json`. O desenho é um só; cada e-mail escolhe as peças que usa.

## As peças, de cima para baixo

| Peça | Para quê | Obrigatória |
|---|---|---|
| Assunto | O que aconteceu, em poucas palavras | sim |
| Prévia | A linha que aparece na caixa de entrada depois do assunto (escondida no corpo) | sim |
| Marca | Ícone do app (PNG servido pelo front em `Email__EnderecoDoApp`) e o nome "Rebrota" em texto | sempre |
| Título | Uma frase curta, o assunto dito para a pessoa | sim |
| Subtítulo | Linha pequena de contexto (o nome da fazenda dos avisos e do convite) | não |
| Saudação | "Olá, {nome}!" com o primeiro nome; sem nome (o convite sem o nome de quem recebe), "Olá!" | sempre |
| Parágrafos | O que aconteceu e o que fazer | sim |
| Caixa em destaque | Um valor só, grande (o código de acesso), com legenda e validade. Valor com mais de 8 caracteres (o código do convite, 14 com os hífens) vai em letra menor e fonte de largura fixa, para caber em 320 px | não |
| Passos | O que fazer agora, numerado | não |
| Itens | Uma lista de avisos (título em negrito e a conta) | não |
| Alerta | Segurança: "se não foi você..." (caixa amarela) | não |
| Botão | Uma ação só, que abre a tela certa do app, com o endereço por extenso embaixo | não |
| Assinatura | "Um abraço, Equipe Rebrota" | sempre |
| Rodapé | Por que a pessoa recebe (e como parar, se pediu) e "não responda". O convite troca o rodapé de sempre ("porque tem uma conta") pelo seu: quem convidou e que é só ignorar | sempre |

## Regras

- **Código de acesso só no corpo.** Nunca no assunto nem na prévia: os dois aparecem na tela bloqueada do celular e na
  lista da caixa de entrada. A prévia tem um enchimento invisível para o leitor não completar com o corpo.
- **Um botão por e-mail**, no máximo, e só se leva a algum lugar. E-mail de segurança (código, bloqueio, troca de
  e-mail) não tem botão: a pessoa abre o app por conta própria.
- **Texto do produtor no `frases.pt-BR.json`**, sem sigla nem número técnico. O nome da pessoa e o da fazenda entram
  escapados.
- **Sempre a versão em texto puro**, na mesma ordem (leitores sem HTML, relógio, leitura em voz alta).
- **HTML de e-mail:** tabelas, estilo na própria tag, largura máxima de 560 px, fonte do sistema
  (`-apple-system`, Roboto, Arial). Nada de SVG, imagem embutida (base64) ou JavaScript: o Gmail bloqueia.
- **Celular primeiro (iOS e Android):** texto de 16 px, botão com 48 px de altura (acima dos 44 pt do iOS) e da
  largura toda no celular, `x-apple-disable-message-reformatting`, `format-detection` e o reset de
  `x-apple-data-detectors` (o iPhone não transforma o código em link de telefone).
- **Modo escuro:** `color-scheme` e `@media (prefers-color-scheme: dark)` (Mail do iPhone, Apple Mail). O Gmail inverte
  as cores sozinho.
- **Sem imagem, continua inteiro:** o nome "Rebrota" é texto; o ícone é enfeite (`alt=""`).

## E-mails de hoje

| E-mail | Quando | Peças além das fixas |
|---|---|---|
| Código de acesso | Entrar com e-mail (duas etapas) | caixa do código, nota, alerta |
| Pedido recebido | Pedido de acesso | — |
| Acesso aprovado | A área técnica aprova | passos, botão "Entrar no Rebrota" |
| Acesso parado | Tentativas erradas seguidas | alerta |
| E-mail trocado ou tirado | Para o e-mail antigo | alerta |
| Avisos do estoque | Aviso novo de estoque, para quem pediu | subtítulo (fazenda), itens, botão "Ver o estoque", como parar |
| Convite | Alguém manda um convite em "Convidar fazendeiros" | assunto com a fazenda (ou quem convidou), subtítulo (fazenda), caixa do código, nota, passos, botão "Criar meu acesso" (já com o código), rodapé próprio |

## E-mail novo

1. As frases em `emails` (assunto, prévia, título, texto) e as propriedades em `FrasesEmails`.
2. Um método em `ModelosDeEmail` que monta o `Corpo` com as peças que precisa.
3. Um caso em `EmailBrevoTestes.Todos` (o teste confere que todo e-mail segue o padrão).

As mesmas peças (título, texto, botão) servem para os modelos de mensagem do WhatsApp, quando ele chegar.
