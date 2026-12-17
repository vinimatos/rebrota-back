# Capim pela altura

O produtor não sabe dizer quantos quilos de capim seco tem por tarefa. Ele sabe dizer até onde o capim chega
("na canela", "no joelho") e quanto do chão está coberto. O app pergunta isso e transforma em quilos. Os quilos do
técnico continuam valendo, num campo recolhido da lotação.

## Uma escala só no app (migration 0111)

Antes, duas telas pediam a altura do capim de jeitos diferentes: o "Medir o capim" do pasto (canela, joelho ou
cintura, só coleta) e o "Quanto capim tem em cada pasto" da lotação (rente ao chão a cintura, com cobertura e estado).
Na seca do sertão o capim muitas vezes não passa do tornozelo, e a tela do pasto não tinha resposta para isso. Agora:

- **Uma escala** (`AlturaCapim`): rente ao chão, tornozelo, canela, joelho, cintura, com as três perguntas abaixo,
  nas duas telas e com o mesmo componente no front (`MedidaDoCapim`, com o desenho da perna no lugar de centímetros).
- **Uma medida, dois usos**: gravar em qualquer das duas telas grava numa transação em `medida_capim` (o lembrete de
  15 dias e a calibração com os cortes, com o lote e a foto) e em `area_forragem` com origem `altura` (a conta da
  lotação). O mesmo `envio` grava uma vez só nas duas (`RepositorioCapim.RegistrarMedidaDoCapimAsync`).
- **Frases numa seção só** (`capim` em `frases.pt-BR.json`): rótulos, dicas de cada altura, erros.
- As medidas antigas do pasto (canela, joelho, cintura, sem cobertura nem estado) continuam valendo. A fila antiga do
  celular ("Joelho") é aceita na altura e pede a cobertura e o estado.
- "Tirar esta medida" na lotação tira só a de `area_forragem`; a de `medida_capim` fica (é histórico de coleta).

### Referências da Embrapa para a escala

- **Altura como medida da comida**: a Régua de Manejo de Pastagens da Embrapa usa a altura (em cm) como medida indireta
  da forragem disponível, com a régua em pé no chão; altura de entrada e de saída por capim, por exemplo mombaça 85 e
  45 cm, zuri 80 e 40 cm (Embrapa, Régua de manejo de pastagens, edição revisada:
  <https://www.infoteca.cnptia.embrapa.br/infoteca/bitstream/doc/1077406/1/Reguademanejodepastagens.pdf>; versão de
  2010: <https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/1176200/1/Regua-manejo-forrageiras-2010.pdf>). Na
  escala do app, a saída do mombaça cai no joelho e a entrada, na cintura; a da braquiária (Marandu), na canela.
- **Seca do Semiárido**: o capim-buffel com 10 a 15 cm de resíduo tem de 1.000 a 1.500 kg/ha de matéria seca (Embrapa
  Semiárido, Documentos 313, 2023): é o **tornozelo** da escala. Abaixo disso, o pasto rapado da seca é o **rente ao
  chão**, que a tela do pasto não tinha.
- **Medir em vários pontos**: os trabalhos da Embrapa medem a altura em muitos pontos do piquete (100 por piquete em
  <https://www.alice.cnptia.embrapa.br/alice/bitstream/doc/1095585/1/AlturaMetodoIndiretoEstimativa.pdf>); por isso a
  ajuda pede para olhar o capim como um todo, não a moita mais alta nem o canto da aguada.

**Tudo aqui é provisório** até o responsável ou um técnico validar. Os dois números da Embrapa ficam nos parâmetros
do pasto (área técnica, grupo "estimativa"), com a fonte, e podem ser trocados lá. As faixas de centímetros e de
cobertura são do app e estão no Core (`ServicoCapimPelaAltura`).

## As três perguntas

| Pergunta | Respostas | Entra na conta? |
|---|---|---|
| Até onde o capim chega? | rente ao chão, tornozelo, canela, joelho, cintura | Sim (centímetros) |
| Quanto do chão o capim cobre? | pouco, metade, quase todo | Sim (fração do chão) |
| Como está o capim? | verde, metade seco, seco | Não: capim seco em pé ainda pesa. Fica gravado e aparece na frase |

## A conta

```
kg de capim seco por hectare onde há capim = base + kg por cm × altura em cm
kg por tarefa = kg/ha × parte do chão coberta × 0,4356 (uma tarefa = 4.356 m²), de 10 em 10
```

| Parâmetro | Padrão | Faixa aceita | Fonte |
|---|---|---|---|
| `capim_altura_kg_ha_cm` | 111 kg/ha por cm | 30 a 300 | Embrapa Cerrados, Boletim de Pesquisa 191 (Barioni et al., 2007), Tabela 2: altura = 0,009 × massa − 1,59 (R² 0,71), *Brachiaria brizantha* cv. Marandu |
| `capim_altura_kg_ha_base` | 177 kg/ha | 0 a 1.500 | Mesma regressão (1,59 ÷ 0,009) |

Conferência no Semiárido: o capim-buffel com 10 a 15 cm de resíduo tem de 1.000 a 1.500 kg/ha de matéria seca (Embrapa
Semiárido, Documentos 313, 2023, citando Oliveira et al., 1999), perto de 100 kg/ha por cm. O estrato herbáceo da
caatinga fica em 1.369 kg/ha de matéria seca em março e 452 em junho (Moreira et al., Pesquisa Agropecuária
Brasileira, 2006).

Faixas do app (de, até):

| Altura | cm | | Cobertura | parte do chão |
|---|---|---|---|---|
| Rente ao chão | 0 a 5 | | Pouco | 10% a 40% |
| Tornozelo | 5 a 15 | | Metade | 40% a 70% |
| Canela | 15 a 35 | | Quase todo | 70% a 100% |
| Joelho | 35 a 60 | | | |
| Cintura | 60 a 100 | | | |

## O resultado (kg de capim seco por tarefa, com os padrões)

A ponta de baixo é a que a conta usa, como na estimativa pela foto do satélite. A de cima aparece na frase
("De 320 kg a 1.240 kg por tarefa (a conta usa 320 kg)...").

| Altura | Pouco | Metade | Quase todo |
|---|---|---|---|
| Rente ao chão | 10 a 130 | 30 a 220 | 50 a 320 |
| Tornozelo | 30 a 320 | 130 a 560 | 220 a 800 |
| Canela | 80 a 710 | 320 a 1.240 | 560 a 1.770 |
| Joelho | 180 a 1.190 | 710 a 2.080 | 1.240 a 2.980 |
| Cintura | 300 a 1.960 | 1.190 a 3.440 | 2.080 a 4.910 |

## Para validar

- Os 111 e 177 vêm de braquiária no Cerrado. Capim nativo da caatinga e buffel podem pesar diferente por centímetro.
- As faixas são largas de propósito (na canela com metade do chão, de 320 a 1.240 kg). Com a ponta de baixo, a conta
  erra para o lado seguro: prefere dizer que a comida acaba antes.
- O estado não muda os quilos. Se o técnico quiser descontar o capim seco (menos valor de comida), entra como fator novo.
- A "Altura do capim" da tela do pasto já usa as mesmas perguntas e grava a medida da lotação (escala única, acima). O
  corte de 1 m² continua à parte, para calibrar mais tarde.

## Onde está

- Banco: `db/migrations/0104_capim_pela_altura.sql` (origem `altura` em `area_forragem`, com `altura`, `cobertura`,
  `estado` e `kg_ate`; o banco recusa a medida pela altura sem as quatro) e `0111_altura_do_capim_unica.sql`
  (`medida_capim` com as cinco alturas, a cobertura e o estado).
- Core: `ServicoCapimPelaAltura`, `RepositorioLotacao.RegistrarMedidaPelaAlturaAsync`, frases em `lotacao`.
- API: `POST api/v1/fazendas/{fazendaId}/lotacao/medidas` aceita `altura`, `cobertura` e `estado` (os valores do banco);
  com `kg` preenchido, vale a medida do técnico como antes. `POST api/v1/fazendas/{fazendaId}/areas/{areaId}/capim/medidas`
  (multipart) pede as mesmas três, com a foto opcional. As duas leem as respostas por `RespostasDoCapim.Ler`.
