# Cotações pelo job local (contrato com o banco)

O script de cotações (Python) roda no computador, junto do job, e grava **direto no banco**, como o job do satélite:
não chama a API. Conexão: a mesma da aplicação, em `ConnectionStrings__Rebrota` (`conexao_da_aplicacao()` de
`pipeline/carregar_sigmine.py` já lê). Uma transação por rodada: falhou no meio, nada fica pela metade.

São dois destinos, cada um com o seu arquivo:

| O que o script gera | Tabela | O que aparece no app |
|---|---|---|
| Preço do dia em cada praça (`cotacoes_diarias_boi_gordo_ba.json`) | `cotacao_arroba` (a mesma da SEAGRI-BA) | "Arroba do boi gordo na sua região", "Outras praças perto", "Como o preço andou" (12 meses da praça), a conta dos lotes e os avisos do mercado |
| Média de cada mês no estado (`historico_mensal`) | `media_mensal_estado` (migração 0119) | "Média da Bahia desde 2017" no Mercado do boi |

## 1. Preço do dia por praça → `cotacao_arroba`

Cada item de `registros` vira uma linha:

| No JSON | Coluna | Como |
|---|---|---|
| — | `categoria` | `'boi_gordo'` |
| — | `unidade` | `'arroba'` |
| `praca` | `praca` | sem espaço nas pontas |
| `praca` | `praca_chave` | `chave_praca(praca)` (abaixo): é ela que junta a praça com o ponto no mapa e com as outras fontes |
| `uf` | `uf` | duas letras, maiúsculas |
| `data_cotacao` | `data` | o dia da cotação, não o da coleta |
| `preco_arroba` | `preco` | reais por arroba |
| — | `origem` | `'automatica'` (sem `usuario_id`) |
| — | `fonte` | `'Agrolink'`, **sempre escrito igual**: o índice que evita repetir usa a fonte |
| `fonte` (do topo) | `url` | o endereço da página |

`variacao_pct`, `variacao_texto`, `coletado_em` e `repetida_no_dia` não são gravados: a tela calcula a variação pelo
histórico ("R$ 12 acima de um mês atrás").

```python
import unicodedata

def chave_praca(praca: str) -> str:
    """A mesma regra de ServicoCotacao.ChavePraca: sem acento, minúsculas, só letras e números, um espaço entre as palavras."""
    sem_acento = "".join(c for c in unicodedata.normalize("NFD", praca) if unicodedata.category(c) != "Mn").lower()
    return " ".join("".join(c if ("a" <= c <= "z" or "0" <= c <= "9") else " " for c in sem_acento).split())
```

```sql
INSERT INTO cotacao_arroba (categoria, unidade, praca, praca_chave, uf, data, preco, origem, fonte, url)
VALUES ('boi_gordo', 'arroba', %(praca)s, %(chave)s, %(uf)s, %(data)s, %(preco)s, 'automatica', 'Agrolink', %(url)s)
ON CONFLICT (fonte, uf, praca_chave, categoria, unidade, data) WHERE origem = 'automatica' DO NOTHING;
```

Rodar de novo no mesmo dia não duplica nada (`DO NOTHING`). O banco recusa preço zero ou negativo, UF inválida e
praça com menos de 2 letras.

**Antes de gravar, o script confere** (o mesmo cuidado do "Ler de prints", que deixa essas linhas para a pessoa decidir):

- **Praça repetida no dia com preços diferentes:** não grava nenhuma das duas e avisa no log. No arquivo de
  21/12/2026, Eunápolis veio duas vezes (R$ 384 e R$ 388, as duas com `repetida_no_dia: true`); com o `DO NOTHING`,
  ficaria a que chegasse primeiro, por acaso. Repetida com o mesmo preço: grava uma vez.
- **Dia depois de hoje** (no fuso da Bahia): não grava.
- **Preço mais de 15% longe do último da mesma praça:** não grava e avisa, para alguém conferir e lançar pelo
  "Lançar o dia", se estiver certo.

**Praça nova** (sem ponto em `praca_localizacao`): entra, mas fica sem distância até a área técnica marcar o ponto
(Cotações → ponto da praça). Enquanto isso, para uma fazenda sem praça com ponto no raio, uma praça sem ponto do
mesmo estado pode virar "a da sua região". Marque o ponto das praças novas logo depois da primeira rodada.

### Sem o banco: mandar o arquivo no "Lançar o dia"

O mesmo JSON pode ir pela tela, em vez de o script gravar: Área técnica → Cotações → "Lançar o dia" → "Mandar o
arquivo" (`POST api/v1/admin/cotacoes/dia/arquivo?categoria=BoiGordo`, campo `arquivo`, até 1 MB; `fonte`, a do
formulário, vazia vale `Agrolink`). A regra está em `ArquivoDeCotacoes`, no Core:

- **Grava na hora, sem conferência**, cada registro com praça, UF, dia (até amanhã) e preço (R$ 50 a R$ 2.000 por
  arroba), como lançamento à mão de quem mandou (`origem = 'manual'`, com `usuario_id`), com o endereço do topo em `url`.
  Ao contrário do script, não segura o preço mais de 15% longe do último: quem manda o arquivo já decidiu.
- **O dia de amanhã entra** (a coleta das 23h já traz a cotação com o dia seguinte): fica guardado e só vale, para o
  produtor e para as contas, quando o dia chega. Depois de amanhã, não entra. O "Lançar o dia" aceita o mesmo.
- **Só a praça repetida no dia com preços diferentes não entra:** volta no formulário, uma linha por preço,
  desmarcadas; a pessoa marca a certa e lança. O resto já ficou gravado.
- **O que já está no sistema com o mesmo preço não entra de novo** (venha do script, de outro arquivo ou do
  formulário), e o mesmo arquivo mandado de novo não duplica (o código de envio sai do conteúdo do arquivo).
- O registro com problema fica de fora e é citado no resumo ("Itabuna (preço)"). O arquivo de outra categoria
  (o `produto` diz "vaca", "novilha" ou "magro") é recusado na aba do boi gordo.

## 2. Média de cada mês no estado → `media_mensal_estado`

Uma linha por estado, categoria e mês. A média do mês corrente muda até o mês fechar, então aqui é
`DO UPDATE`:

```sql
INSERT INTO media_mensal_estado (uf, categoria, ano, mes, preco, fonte)
VALUES (%(uf)s, 'boi_gordo', %(ano)s, %(mes)s, %(preco)s, 'Agrolink')
ON CONFLICT (uf, categoria, ano, mes) DO UPDATE
  SET preco = EXCLUDED.preco, fonte = EXCLUDED.fonte, atualizado_em = now()
  WHERE (media_mensal_estado.preco, media_mensal_estado.fonte) IS DISTINCT FROM (EXCLUDED.preco, EXCLUDED.fonte);
```

A migração 0119 já trouxe a Bahia de janeiro de 2017 a dezembro de 2026. O app mostra o bloco com 24 meses ou mais
do estado da fazenda e nunca mostra mês que ainda não chegou. `media_anual` do JSON não é gravada: o app calcula a
média de cada ano pelos meses (e confere com a da fonte no teste `MercadoNoBancoTestes`).
