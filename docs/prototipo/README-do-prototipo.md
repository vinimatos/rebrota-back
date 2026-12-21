> **Cópia do README do protótipo** (`pasto-satelite`, monólito Razor Pages), guardada aqui como fonte das decisões de
> produto e das regras já validadas. Os caminhos (`src/PastoSatelite.Web/...`, `Pages/...`) são os do protótipo: na API
> eles viram rotas (ver `docs/migracao.md`). O contrato com o job Python continua valendo, com a variável
> `ConnectionStrings__Rebrota` no lugar de `ConnectionStrings__PastoSatelite`.

# Rebrota

Mostra ao produtor, no celular e em linguagem de campo, como está o pasto da fazenda comparado com os
anos anteriores. O script Python processa as imagens do Sentinel-2 (e, com `--landsat`, do Landsat 8 e 9,
postas na escala do Sentinel-2) e grava números no banco; a
aplicação web lê esses números e escreve as frases. Primeiro usuário: Cássio, Fazenda Campo Formoso.

Mesma base do sistema de frota: **ASP.NET Core Razor Pages (.NET 10)**, **PostgreSQL + PostGIS**
(no **Neon**) com **Dapper** e **DbUp**, **Tailwind CSS v4** (CLI standalone, sem Node.js). A diferença:
a regra de negócio fica numa biblioteca separada (`PastoSatelite.Core`) desde o início, para a API do
futuro só referenciar o Core.

Proposta de UX (navegação, visão geral, pastos, água, origem de cada dado e próximas etapas):
[`docs/ux-assistente-de-decisao.md`](docs/ux-assistente-de-decisao.md).

## Estrutura

```
src/PastoSatelite.Core/        regras e acesso a dados (reaproveitado pela API no futuro)
  Dominio/                     entidades, enums, SituacaoArea, datas por extenso, regras de login
  Servicos/                    LeituraDoPastoService (números → frases), ServicoAtencao (pontos de atenção), GraficosDoPasto, KmlImportService, ServicoPainel,
                               ResultadoDoScript (lê o serie_cenas.csv) e CalculoFaixaNormal
  Dados/                       repositórios Dapper (usuário, fazenda, área, leitura, faixa normal, processamento, retorno)
  Textos/frases.pt-BR.json     todas as frases da tela, editáveis sem mexer na regra
src/PastoSatelite.Web/         Razor Pages
  Pages/Conta/                 entrar (celular ou e-mail, "lembrar de mim" ligado), sair, trocar senha
  Pages/Fazenda/Index          visão geral: resumo, cartões de pasto/água/chuva/rebanho e "O que merece sua atenção?"
  Pages/Fazenda/Pastos         mapa (camadas, legenda) e um cartão por área (com "Isso bate?")
  Pages/Fazenda/Mudou          "O que mudou" (Evolução dos pastos): uma foto do satélite × outra, com a chuva entre elas, os
                               pastos em grupos (os mais secos primeiro, com o verde nas duas fotos), o gado em cada pasto e
                               o mapa com a barra de arrastar para comparar as duas fotos
                               (ServicoMudancaDoPasto; proposta em docs/proposta-o-que-mudou.md)
  Pages/Notificacoes/          sino do topo: foto nova, pasto descansado que ficou mais verde, pasto que não respondeu à
                               chuva, chuva forte e, uma vez por fazenda, "Mais fotos do seu pasto" quando chega a primeira
                               foto do Landsat (cartão no painel até o "Entendi"); geradas de hora em hora pelo
                               GeradorDeNotificacoes e na importação. Os avisos do mercado são só de quem pediu
                               (notificacao.usuario_id)
  Pages/Fazenda/Dividir        "Pôr cerca": marcar a cerca no mapa (ímã na cerca, lupa, traço que segue o dedo) e separar a área em duas;
                               a cerca começada fica guardada no sistema e cada "Terminar cerca" entra na medição da área técnica
  Pages/Fazenda/Juntar         "Tirar cerca": juntar dois pastos vizinhos (ou desfazer a divisão, se os dois são partes dela)
  Pages/Fazenda/Nomes          nomes dos pastos: trocar um ou todos de uma vez
  Pages/Fazenda/Mapa           mapa para enviar: imagem e PDF da fazenda dividida, montados no celular (wwwroot/js/mapa-imagem.js)
  Pages/Fazenda/MudarCerca     "Mudar cerca": arrastar a cerca entre dois pastos vizinhos para o lugar novo
  Pages/Fazenda/Medir          medir um pedaço da fazenda (tarefas, hectares, metros de cerca) sem gravar nada
  Pages/Fazenda/Agua           uma ficha por represa: água, até quando dura, mês a mês, profundidade e lotes
  Pages/Fazenda/NovaRepresa    cadastrar a represa que o satélite não vê (nome, pasto, nível, tamanho, fundura e ponto no mapa opcionais)
  Pages/Fazenda/MarcarRepresa  "Marcar no mapa" da represa cadastrada: leva a marca para o ponto e troca o pasto dela
  Pages/Mercado/               "Mercado do boi" (tela de dinheiro): a arroba do boi gordo na praça mais perto, um mês atrás, os
                               12 meses, o boi magro e os lotes de corte pela conta deles (ServicoMercado; plano em
                               docs/mercado-do-boi.md); a caixa "Avisos do mercado" (cada pessoa pede para si; regra em
                               ServicoAvisosDoMercado, rodada em AvisosDoMercado); "O boi na bolsa": o ajuste do boi gordo
                               por mês de entrega, lido de graça no Boletim Diário público da B3 junto com a busca da SEAGRI
                               (BuscaDoBoiNaBolsa, preco_futuro; regra em ServicoBoiNaBolsa; Cotacoes:BolsaLigada desliga); a média do
                               boi gordo por estado, da cotação pública da AgroDoc AI (BuscaDaAgroDoc, praça "Média de …" sem
                               ponto, com a atribuição; Cotacoes:AgroDocLigada desliga); "Em resumo":
                               o que importa hoje, escrito pelas regras (ServicoResumoDoMercado), também no Início
  Pages/Area/Detalhe           frases completas, "Este ano × ano normal", "{Mês} em cada ano", mapa, retornos
  Pages/Admin/                 área técnica: fazendas + KML + resultado do script, áreas, leituras e faixa normal, processamentos, usuários
  Pages/Suporte/               painel do suporte ("super root"): acessos, socorro, trilha e panorama do sistema
  Pages/Consulta/              consulta por CAR (técnico de campo e agente de crédito): pedido, consulta pela localização (ponto marcado
                               na fazenda, com ou sem sinal), minhas consultas, relatório, envio ao produtor, pedido para ver os dados
                               da fazenda, fazendas que autorizaram e o retrato da fazenda (agente de crédito)
  Pages/SemSinal/              "Guardado no celular": o que espera sinal e o que precisa corrigir (montada no celular)
  Pages/Saude/                 saúde do rebanho: registros por lote, próximas doses e remédios guardados
  Pages/Manutencao/            estruturas no mapa (problema, reparo, revisão) e fontes de água (cisterna, poço...)
  Pages/Melhorias/             melhorias e obras: o que o produtor quer construir (curral, balança, cerca...) planejado no mapa em
                               2D ou 3D, com como é hoje, orçamento, fotos e gastos; pronta, vira estrutura da manutenção
                               (a limpeza de represa com trator fica ligada à represa, que abre a obra, e não vira estrutura)
  Pages/Autonomia/             até quando a fazenda aguenta sem chuva: balanço por fonte e "se uma fonte secar"
  Pages/Simulador/             "E se...": vender, comprar, mudar o trato, segurar; dinheiro para atravessar
  wwwroot/sw.js                service worker: telas e arquivos guardados no celular, para abrir sem sinal
  wwwroot/js/fila.js           fila de lançamentos feitos sem sinal (IndexedDB do celular)
  wwwroot/js/sem-sinal.js      faixa "Sem sinal", envio da fila e telas guardadas de antemão
  wwwroot/js/mapa.js           Leaflet (fundo Esri World Imagery, com atribuição)
  wwwroot/js/graficos.js       Chart.js (dados embutidos na página, sem chamada extra)
  wwwroot/js/melhoria.js       editor do desenho da obra (Leaflet); modelo pronto de curral e material da obra
  wwwroot/js/melhoria-3d.js    vista 3D da obra (three.js, wwwroot/lib/three, baixado só ao escolher o 3D): mourões, tábuas,
                               porteiras, brete, tronco, balança... com as regras de MaterialDaObra.cs
tests/PastoSatelite.Core.Tests regras de frase (inclui o exemplo real da Campo Formoso), KML, gráficos, login
pipeline/                      scripts Python: satélite (analisar_fazenda.py, com landsat.py e harmonizar.py) e chuva do CHIRPS (chuva_chirps.py), por CSV
db/migrations/                 SQL versionado (DbUp aplica na inicialização da aplicação)
```

## Como rodar

Requisitos: [.NET SDK 10](https://dotnet.microsoft.com/download) e um PostgreSQL com PostGIS
(Docker local ou o Neon).

```bash
docker compose up -d                     # PostGIS local (pasto / pasto_dev)
cp src/PastoSatelite.Web/appsettings.Development.exemplo.json src/PastoSatelite.Web/appsettings.Development.json
dotnet run --project src/PastoSatelite.Web
```

Abre em `http://localhost:5180`. Na primeira execução as migrations são aplicadas e o primeiro
administrador é criado (em desenvolvimento, `admin@pasto.local` / `admin12345`, com troca de senha
obrigatória). Não há dados de exemplo.

O `appsettings.Development.json` é de cada máquina e fica fora do git (`.gitignore`): copie do
`appsettings.Development.exemplo.json` (banco do `docker compose`) e mude à vontade. Para apontar para o Neon, prefira a
variável `ConnectionStrings__PastoSatelite`, que vale mais que o arquivo.

| Comando | O que faz |
|---|---|
| `dotnet build` | Compila (avisos são erros) e gera `wwwroot/css/app.css` |
| `dotnet test` | Testes das regras do Core (os de banco rodam com `PASTO_TESTE_BANCO` apontando para um PostGIS, ex.: `Host=localhost;Username=pasto;Password=pasto_dev;Database=postgres`; cada rodada cria e apaga um banco próprio) |
| `dotnet publish src/PastoSatelite.Web -c Release` | Pacote para publicar (CSS minificado) |

### Banco no Neon

1. No Neon, crie o projeto na região **AWS US East (N. Virginia)**, a mesma do serviço no Render: cada
   consulta atravessa a rede entre os dois, e com o banco em São Paulo cada página ficaria centenas de
   milissegundos mais lenta.
2. Copie a *connection string* da conexão direta (no painel, com **Connection pooling** desligado; o
   endereço não tem `-pooler`). Com poucos usuários, o pool da própria aplicação basta.
3. Informe-a à aplicação pela variável de ambiente, **nunca** no `appsettings`:
   ```bash
   export ConnectionStrings__PastoSatelite='postgresql://usuario:senha@ep-xxx.us-east-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require'
   ```
   A URL do Neon é aceita como está (`sslmode` e `channel_binding` são respeitados); o formato
   `Host=…;Database=…` do Npgsql também funciona. O tempo de conexão é de 30 s porque o Neon desliga o
   banco parado e a primeira conexão depois disso demora a acordá-lo.

**Migrations:** não há nada para rodar à mão. Ao subir, a aplicação aplica os scripts de `db/migrations`
que ainda não rodaram naquele banco (DbUp, registro em `schemaversions`), inclusive a criação da
extensão `postgis`. Se um script falhar, a aplicação não sobe e o log mostra qual foi.

## Publicar no Render

O repositório traz o `Dockerfile` e o `render.yaml` (Blueprint). O banco fica no Neon.

1. Crie o banco no Neon (acima) e deixe a connection string à mão.
2. No Render: **New → Blueprint**, escolha este repositório (branch `main`) e confirme o serviço
   `pasto-satelite` (plano Starter, 512 MB, região Virginia).
3. O Render pede a `ConnectionStrings__PastoSatelite`: a connection string do Neon.
4. O primeiro deploy compila a imagem (baixa o Tailwind e gera o CSS), aplica as migrations no Neon e
   responde em `/saude`. Para conferir a conexão com o banco, abra `/saude/banco`.
5. Crie o seu acesso de suporte no **SQL Editor** do Neon, reaproveitando a senha da frota (os dois
   sistemas usam o mesmo hash de senha do ASP.NET). No banco da frota:
   ```sql
   SELECT nome, email, senha_hash FROM usuario WHERE lower(email) = 'voce@exemplo.com';
   ```
   No Neon, com os valores de lá:
   ```sql
   INSERT INTO usuario (nome, login, senha_hash, perfil, suporte)
   VALUES ('Seu nome', lower('voce@exemplo.com'), '<senha_hash da frota>', 'admin', true);
   ```
   Entre com o mesmo e-mail e senha da frota. O administrador da fazenda é criado em
   **Suporte → Novo acesso** (a senha temporária aparece na tela e é trocada no primeiro acesso).
   Alternativa sem SQL: definir `Sistema__AdministradorInicial__Login` e `__Senha` no Render antes do
   primeiro deploy (cria um administrador comum, que depois precisa do `UPDATE ... SET suporte = true`).
6. Cada push na `main` publica de novo.

Observações:

- A verificação de saúde (`/saude`) não consulta o banco, de propósito: o Render chama a cada poucos
  segundos e isso manteria o Neon sempre ligado (o Neon cobra pelo tempo ligado).
- Cookies e formulários usam chaves guardadas no banco (`chave_protecao`), então um novo deploy não
  derruba as sessões, nem o "lembrar de mim" do produtor.
- O GC roda no modo estação de trabalho (`DOTNET_gcServer=0`): no plano de 512 MB a aplicação ocupa
  cerca de 55 MB depois de subir.

**Serviços do relatório do CAR (item 29).** O Blueprint cria também `pasto-recortes` (Web Service gratuito, Python; a
web chega nele pelo endereço público `https://…onrender.com`, com a chave gerada pelo Render no cabeçalho `X-Chave`) e
`pasto-carga-sigmine` (cron semanal da base da ANM, só das UFs com fazenda cadastrada, que pede a `ConnectionStrings__PastoSatelite`, a mesma variável e a
mesma connection string da aplicação). Preencha no Render `ConsultaCar__AlertaEmail` e `ConsultaCar__AlertaSenha`
(conta do MapBiomas Alerta), `ConsultaCar__UrlRecortes` (o endereço público do `pasto-recortes`) e, depois de exportar
os mapas do MapBiomas, as variáveis `RECORTES_*` do `pasto-recortes` (passo a passo em `pipeline/LEIA-ME.md`). Sem elas,
cada seção diz que não foi possível consultar, e o resto do relatório sai normal.

**Previsão do tempo com duas fontes.** A aplicação busca a previsão da Open-Meteo (uma vez por dia, 16 dias) e, com
`Previsao__Contato` preenchida (um e-mail ou site de contato), também a do Instituto de Meteorologia da Noruega (MET
Norway, a mesma do Yr: mais detalhada, a cada 6 horas, uns 10 dias). Os termos do MET pedem que cada pedido diga quem é o
app e um contato; sem a variável, só a Open-Meteo é buscada. Nos primeiros dias, vale a que mais acertou a chuva da
fazenda (`ServicoPrevisaoDoTempo`); a área técnica mostra o acerto de cada uma na página da fazenda.

**Foto de satélite mais detalhada (opcional).** Os mapas usam a Esri no nível mais fundo que ela tem para o lugar. Para
uma fonte contratada (Google, Mapbox ou outra com endereço de quadrinhos `{z}/{x}/{y}`), preencha `Mapa__Satelite__Url`
(com a chave, se o endereço levar uma), `Mapa__Satelite__Atribuicao` (o crédito que o contrato pede) e
`Mapa__Satelite__Zoom` (o nível mais fundo dela, por padrão 20). Sem a `Url`, fica a Esri.

### Serviço de recortes à mão (quando a aplicação não veio do Blueprint)

O `rebrota-app` foi criado à mão no painel do Render, então o `render.yaml` não cria nem liga o `pasto-recortes`. O
serviço roda como **Web Service no plano gratuito** (o Private Service seria pago). Diferenças que isso traz:

- **Dorme depois de 15 minutos parado** e leva perto de um minuto para acordar. Por isso a aplicação espera o recorte
  até 55 s (`ConsultaCar__SegundosRecortes`; o teto do cliente HTTP é 60 s). Se acordar demorar mais, a primeira
  consulta depois de um tempo parado sai com "Não foi possível consultar o relevo agora" (nunca "nada encontrado"), e
  "Consultar de novo" resolve.
- **Fica público na internet.** Quem chama sem a chave recebe 401: `RECORTES_CHAVE` é obrigatória. Se a chave vazar,
  gere outra no painel e troque nos dois serviços.
- **CPU menor (0,1).** O relevo de um imóvel de 130 ha, que leva perto de 2 s numa máquina comum, leva mais aqui;
  confira no log que cabe nos 55 s.
- As horas gratuitas (750 por mês) são da conta inteira, somadas entre todos os serviços gratuitos.

Passo a passo no painel:

1. **New → Web Service**, escolha este repositório, branch `main`.
2. Nome `pasto-recortes`; **Language** Python 3; **Region** a mesma do `rebrota-app` (menos tempo de rede entre os
   dois); **Root Directory** `pipeline`.
3. **Build Command** `pip install -r requirements-recortes.txt`; **Start Command** `python servico_recortes.py`.
4. **Instance Type** Free. Em **Advanced**, **Health Check Path** `/saude`.
5. **Environment** do `pasto-recortes`:
   - `PYTHON_VERSION` = `3.12.8`;
   - `RECORTES_CHAVE` = uma chave longa e aleatória (ex.: a saída de `openssl rand -hex 32`). Só no painel, nunca no
     repositório;
   - não ponha `PORT`: no Web Service o Render define a porta e o script usa a que ele der;
   - uso do solo (cópia pública em COG do MapBiomas, Coleção 10, ver `pipeline/LEIA-ME.md`):
     `RECORTES_COBERTURA_URL` = `https://data.source.coop/tristangruppwri/mapbiomas/mapbiomas-brazil/mapbiomas_brazil_2024/mapbiomas_brazil_2024.tif`,
     `RECORTES_COBERTURA_ANO` = `2024` e `RECORTES_COBERTURA_REFERENCIA` = `MapBiomas Coleção 10`;
   - pastagem, quando houver mapa: `RECORTES_PASTAGEM_IDADE_URL`, `RECORTES_PASTAGEM_VIGOR_URL` (opcional),
     `RECORTES_PASTAGEM_ANO` e `RECORTES_PASTAGEM_REFERENCIA`. Sem elas a pastagem sai como "Não foi possível consultar
     … agora". Sem só o vigor, a pastagem sai com a idade e o relatório avisa que o vigor não está disponível nesta
     consulta.
   - opcionais, com padrão no script: `RECORTES_MAXIMO_HA` (50000), `RECORTES_DEM_URL` e `RECORTES_DEM_REFERENCIA`.
6. **Create Web Service**. No primeiro deploy, o log termina em `serviço de recortes na porta …`. Copie o endereço
   público no topo da página do serviço (`https://pasto-recortes-xxxx.onrender.com`) e confira
   `https://pasto-recortes-xxxx.onrender.com/saude`: deve responder `{"situacao":"ok"}`.
7. **Environment** do `rebrota-app`:
   - `ConsultaCar__UrlRecortes` = o endereço público, com `https://` (`https://pasto-recortes-xxxx.onrender.com`);
   - `ConsultaCar__ChaveRecortes` = o mesmo valor de `RECORTES_CHAVE`;
   - `ConsultaCar__SegundosRecortes` = `55` (dá tempo de o serviço acordar).
   Salve (o Render publica o `rebrota-app` de novo).
8. Confira com uma consulta por CAR (o imóvel de Camamu, BA): a seção Relevo aparece com altitude, declividade e mapa,
   a de uso do solo com as classes do mapa de 2024 (no imóvel de Camamu, perto de 90 ha de formação florestal), e o log
   do `pasto-recortes` mostra `/relevo ok em … s` e `/cobertura ok em … s`. Se o relatório disser "Não foi possível consultar o relevo
   agora":
   - logo depois de o serviço ter dormido, consulte de novo: pode ter sido o tempo de acordar;
   - se o log não tiver a linha `/relevo`, o pedido não chegou ou foi recusado: confira o endereço (com `https://`) e se
     `ConsultaCar__ChaveRecortes` é igual a `RECORTES_CHAVE` (chave diferente é recusada antes de registrar no log).

Para o serviço não dormir, dá para ter um monitor externo gratuito (UptimeRobot, cron-job.org) chamando `/saude` a cada
10 minutos. Um mês inteiro acordado são 744 horas: só cabe nas 750 gratuitas se este for o único serviço gratuito da
conta.

Primeiro administrador em produção: `Sistema__AdministradorInicial__Login` (celular ou e-mail),
`Sistema__AdministradorInicial__Senha` e, se quiser, `Sistema__AdministradorInicial__Nome`. Só vale com
o banco sem nenhum usuário.

### Acesso de suporte ("super root")

Como na frota, o responsável pela ferramenta usa um usuário marcado direto no banco:

```sql
BEGIN;
SET LOCAL rebrota.mudar_suporte = 'sim';  -- na API nova, sem esta linha o banco recusa (migração 0118)
UPDATE usuario SET suporte = true WHERE lower(login) = 'voce@exemplo.com';
COMMIT;
```

As sessões abertas desse usuário caem; entre de novo. Ele vê tudo (área técnica e o painel de todos os
produtores) e usa as telas do produtor com todos os botões (lançar, editar, remover), com o aviso "Usando
como …" no topo; o que ele grava fica com ele como autor e vai para a trilha do suporte, em nome do dono. O
administrador comum vê as telas do produtor só para leitura. O suporte também tem o **Painel de suporte** (`/suporte`): panorama do sistema (usuários, fazendas, leituras,
última foto, último processamento, tamanho do banco, versão do PostGIS e última migration), situação de
cada acesso (bloqueado, senha temporária, senhas erradas nas últimas 24 horas), logins digitados que não
existem, e as ações de socorro em cada acesso: desbloquear, gerar senha temporária, encerrar sessões em
todos os aparelhos, mudar perfil, desativar/reativar e criar acessos de qualquer perfil. Cada ação vai
para a **trilha do suporte**, que o banco não deixa alterar nem apagar. Cada entrada, saída e tentativa
recusada fica no histórico de acessos, com IP e navegador. O usuário de suporte some da lista de
usuários da área técnica, onde ninguém consegue alterá-lo.

Diferença para a frota: lá o suporte não vê as telas do cliente; aqui ele vê tudo, porque também é quem
opera a área técnica.

## Fluxo do MVP

1. **Administrador** entra, cria o acesso do produtor em *Usuários* (celular com DDD + senha temporária). Criar o acesso
   não liga a nenhuma fazenda: a lista de *Usuários* mostra as fazendas de cada um e avisa "Sem fazenda". A ligação é como
   **dono** (campo "Produtor (dono)" da fazenda, um só) ou na **equipe** (seção *Equipe* da fazenda na área técnica, entre
   os acessos já criados).
2. Em *Fazendas e áreas*, cria a fazenda e envia o **KML**. O maior polígono vira o contorno; uma linha
   que corta a fazenda divide em duas áreas (a menor **Caatinga**, a maior **Área aberta**), como no
   script; outros polígonos viram piquetes. A área em tarefas é calculada no banco
   (`ST_Area(geom::geography) / 4356`). Conferido com o KML da Campo Formoso: Área aberta 291,2 e
   Caatinga 38,5 tarefas. Como o cálculo difere um pouco da planta do técnico (329,8 × 329,5), a
   fazenda e cada área aceitam a **área da planta** (`area_tarefas_informada`): preenchida, é a que o
   produtor vê; vazia, ele vê a calculada arredondada para inteiro. As áreas podem ser **renomeadas**
   do jeito do produtor ("Área aberta" → "Manga de baixo"); o nome da importação fica em
   `area.nome_original`, que é por onde um novo KML e as zonas do script acham a área.
3. **Por enquanto**, o script roda na máquina do responsável, com o **KML das áreas** baixado na página da fazenda
   ("Baixar KML das áreas", em *Resultado do script*): ele leva o contorno e cada área ativa com a leitura liberada
   (menos as represas), inclusive as que o produtor dividiu no mapa, que o KML original não tem. Cada figura traz a
   zona em `ExtendedData` (o nome original sem acento: "Área aberta 1" → `area_aberta_1`); duas áreas que dariam a
   mesma zona ficam de fora, com aviso. O KML original continua aceito pelo script (contorno e linha caatinga ×
   área aberta), e o KML das áreas é recusado no passo de desenho da fazenda. Os arquivos da pasta `resultado/` são
   enviados na página da fazenda, em *Resultado do script (CSV)*: o `serie_cenas.csv` (obrigatório, é de
   onde vêm as leituras) e, junto, o `serie_mensal.csv`, que serve de conferência. Os gráficos `.png` não
   são enviados: o sistema desenha os dele. O `cenas_brutas.csv` (mesmo cabeçalho do `serie_cenas.csv`, com o
   Landsat antes do ajuste) é recusado pelo nome, e dois arquivos de cenas no mesmo envio também. A aplicação grava imagens e leituras (sem duplicar quando o
   mesmo arquivo é enviado de novo), recalcula a faixa normal das áreas e registra o envio em
   *Processamentos*. Cada zona do script vai para a área ativa de mesmo nome original (`area_aberta` → Área
   aberta, `caatinga` → Caatinga, `area_aberta_1` → Área aberta 1); a zona `fazenda` é ignorada, e a parte de
   divisão que espera a aprovação também. Regras: leitura válida com 80% ou mais
   da área sem nuvem; imagem com índice fora de −1 a 1 é recusada inteira (trava de sanidade); no mesmo
   dia fica uma cena só: o Sentinel-2 antes do Landsat (pixel de 10 m contra 30 m), depois a de mais área
   limpa e, empatando, a de menor id (`_0` antes de `_1`), a mesma regra do script. O Landsat já chega na
   escala do Sentinel-2 (ajuste medido na própria fazenda, ver `pipeline/LEIA-ME.md`). Com o `serie_mensal.csv` junto, o sistema recalcula as medianas mensais a partir das cenas
   e avisa se alguma não bate (arquivos de rodadas diferentes, por exemplo).
   Quando o job passar a gravar direto no banco, ligue `Processamento__JobLeFila=true` para mostrar o
   botão "Processar agora".
4. O **produtor** entra pelo celular e vê o painel.
5. **Água das represas**: o `pipeline/agua_represas.py` acha as represas e mede o espelho d'água em cada
   foto; os arquivos (`represas.csv`, `serie_agua.csv`) vão em *Resultado do script*. No painel, cada
   represa mostra até quando a água deve durar se não chover (sempre com faixa), pergunta ao produtor a
   profundidade quando cheia (o satélite não vê) e quais lotes bebem ali. A conta: formato típico dos
   açudes do sertão (volume = K × profundidade^α, Molle/SUDENE), perda de 5 a 8 mm por dia (evaporação e
   infiltração) e 50 litros por UA por dia; tudo em `Represa` no appsettings.
   **Represa que o satélite não vê** (no sertão ela fica coberta de rufo ou baronesa e a foto mostra verde onde há
   água): o produtor cadastra a represa na tela Água (nome, pasto onde fica e, se souber, tamanho de cheia em tarefas
   e profundidade) ou marca a represa do satélite como "coberta de plantas". Nas duas, a conta deixa de usar a foto e
   usa "Como está a água hoje?" (Cheia … Vazia, a mesma escala da cisterna; vale a mais recente, guardada em
   `nivel_represa`, que não se edita). Água agora = tamanho de cheia × nível^((α−1)/α); sem tamanho, a ficha mostra
   só o nível, sem dizer até quando dura. A cadastrada é uma área `represa` com `informada`, uma marca pequena e
   `leitura_liberada` falso (o script não a mede); o selo diz "Informada por você". A marca fica no ponto que o produtor
   marca no mapa, no cadastro (toque ou GPS; o mapa aproxima no pasto escolhido e o ponto em outro pasto troca a escolha;
   o servidor confere que o ponto cai no pasto) ou depois, em "Marcar no mapa" no cartão, que também troca o pasto dela
   para o pasto onde o ponto cai. Sem ponto, fica no meio do pasto. Sem sinal, o mapa não carrega, mas o GPS marca.
6. **Previsões do lote e do pasto** (só o dono e o suporte veem). *Peso*: na ficha do lote, o peso daqui a 30
   dias como faixa, de nenhum ganho até o ganho das últimas pesagens (na seca o ganho cai); sem duas pesagens, ou
   com a última de mais de 120 dias, "sem dado". *Água*: o lote com ganho bebe mais a cada dia, e a data mais
   cedo da represa usa isso. *Quando mudar o lote* (pasto e piquete com gado, no detalhe da área): a comida no
   pasto é o verde (NDVI) e o capim seco em pé (NDTI) juntos, cada um de 0 a 1 contra o histórico do próprio
   pasto; o app compara com a comida nos dias em que o gado saiu dali (histórico de `lote_local` e o que o
   produtor conta em `/area/{id}/saidas`, `saida_informada`) e projeta a reta das fotos desde que o lote entrou.
   Sempre faixa de datas; sem dado suficiente, diz por quê. Cada faixa mostrada fica em `estimativa_mudanca`, e o
   gatilho de `lote_local` grava a saída real nela, para medir o acerto. Regras em `ServicoHoraDeMudar`.
7. **Rebanho: estoque, custos e adaptação** (em "Meu rebanho", só o dono e o suporte). *Estoque de ração*:
   compras e contagens; o estoque é conta (última contagem + compras − o que os lotes comem pelo "O que ele
   come", do mesmo tipo e nome) e diz até quando dá; acabando, vai para "O que merece sua atenção?"; o preço do
   "O que ele come" pode vir da compra. *Altura do capim* (detalhe do pasto): canela, joelho ou cintura com foto,
   quando o lote entra e a cada 15 dias, e o corte de 1 m² (só coleta, para calibrar depois). *Custos fixos*:
   valor por mês, de um mês ou todo mês até parar; a parte de cada lote é pelo peso (UA) e a ficha do lote mostra
   a arroba com os custos fixos ao lado do "só com a ração". *Protocolos de adaptação*: % do peso vivo por
   semana (a última vale "em diante"), cadastrados pelo produtor ou a partir dos modelos do Cássio; o lote que
   segue um mostra a semana e quantos kg dar por animal hoje.
8. **Chuva na tela**: o número principal é a chuva que molhou o chão (dias de 5 mm ou mais); a garoa vem à
   parte. Mês com lançamento do pluviômetro usa só o pluviômetro. Em *Fazendas e áreas*, "Conferir a
   chuva" mostra, mês a mês, satélite, pluviômetro e o que vai para a tela.
9. **Divisão de área pelo produtor**: no painel, "Dividir área" (ao lado do mapa). O produtor escolhe a
   área, marca no mapa a linha da cerca com toques ("Desfazer ponto" e "Terminar cerca" ficam em cima do mapa, que
   abre em tela cheia), confere as duas partes com o tamanho de cada uma, dá o nome e diz em qual parte fica cada lote. A original é desativada (nunca apagada:
   leituras, retornos e histórico continuam), as partes nascem ativas e os lotes mudam com o registro de sempre
   (`lote_local`); a linha do tempo mostra "Área aberta dividida em X e Y". Uma cerca por vez: "Salvar e marcar outra
   cerca" grava e volta ao mapa para escolher o próximo pasto. As travas ficam no banco: pasto e
   caatinga dentro da fazenda e sem sobreposição entre si (piquete não sobrepõe piquete; represa fica fora da
   regra), registro em `divisao_area` que só aceita a aprovação. Cada parte precisa de pelo menos
   `Divisao:TarefasMinimas` (3). As partes aparecem como "Aguardando leitura", com a última situação da área
   original marcada "Antes da divisão", até a primeira foto boa. O satélite só começa depois que o
   administrador aprova em *Fazendas e áreas* (aviso na lista de fazendas): a aprovação libera a leitura
   (`area.leitura_liberada`: a parte entra no KML das áreas para o script e na importação) e grava o pedido de
   processamento (`origem='divisao'`, `historico_desde=2018-01-01`), ou usa o que já estava na fila, para quando o
   job ler a fila. `Divisao:AprovacaoAutomatica=true` aprova na hora (ligado no `appsettings.json`). As fotos chegam
   na próxima rodada do script com o KML das áreas baixado de novo, desde 2018.
   No cadastro e na mudança de área do lote, um aviso convida a dividir a área e volta para o formulário.
   Em "Dividir área", a lista **Divisões que você fez** permite **mudar a linha** (desfaz e divide de novo numa
   transação só; os lotes vão direto das partes antigas para as novas) ou **desfazer** (a área volta a ser uma
   só e os lotes voltam para ela). Nada é apagado: as partes saem do painel desativadas, com o histórico, e o
   nome delas fica livre para uma nova divisão (o nome só não se repete entre áreas ativas). A parte que já foi
   dividida de novo trava o desfazer da divisão de cima.
   **Lote de teste:** o suporte vê "Apagar de vez" no detalhe do lote (digita o nome do lote para confirmar). Sai o
   lote com lugares, pesagens, ração e edições, e fica registrado na trilha do suporte. As travas do histórico
   continuam: só a função `apagar_lote_de_vez` passa por elas.
10. **Clima na região** (área técnica): notas curtas de contexto do clima que mexe com a chuva da região
   (El Niño, La Niña, poeira do Saara, umidade da Amazônia...), com fonte, período e UFs. O produtor vê a
   nota, discreta, no card "Como está a fazenda" enquanto ela vale, e no histórico do período em que
   valeu. É dado (tabela `nota_clima`), não código: atualize a cada boletim novo, sem deploy. Encerrar
   tira do painel e mantém no histórico; apagar some dos dois.

11. **Funcionar sem sinal** (na roça o sinal some por 1 a 2 horas). Pelo link de sempre, no navegador do celular (não
   se instala nada): o `sw.js` guarda as telas abertas com sinal. Com sinal, a cada 6 horas o celular guarda de antemão as telas de lançamento da fazenda
   (`/fazenda/{id}/sem-sinal/telas`: estoque, custos, despesas, manejo, saúde, manutenção, cada lote e cada pasto), para
   abrirem sem sinal mesmo sem visita anterior. No celular, quando a guarda passa de 4 segundos, a faixa do topo mostra o
   andamento em cinza, para não parecer um "salvo" (no computador, guarda sem aviso) ("Preparando o Rebrota para abrir sem
   sinal (12 de 40)…") e avisa quando terminou ("Pronto: o Rebrota abre sem sinal") ou se faltou alguma; com um aviso de
   "salvo" na tela, o andamento não aparece junto (a falha aparece sempre). A cada tela aberta com sinal
   o celular confere a lista e baixa só as que faltam (lote novo, tela que o iPhone apagou, guarda que parou no meio); a
   cada 6 horas baixa todas de novo, para os dados guardados não ficarem velhos. Tela que o servidor não serve só é
   tentada de novo nessa renovação. Contagem e saída de ração só são guardadas
   quando há estoque (sem estoque, a tela leva para a compra). Sem
   sinal, a tela guardada abre com a faixa "Sem sinal. Mostrando os dados de..."; a que não foi guardada mostra a
   explicação (`/sem-sinal`). Os formulários de campo (`<form data-sem-sinal>` com a partial `_CamposSemSinal`):
   pesagem, mudar lote, "O que ele come", venda, compra, contagem e saída de ração, corte e reserva no campo, altura do
   capim (com foto), corte de 1 m², saída do pasto (pasto e piquete), "Isso bate?", custo fixo e despesa novos, protocolo novo (manejo),
   saúde e remédio, estrutura e ocorrência de manutenção e análise da água. O protocolo usa o `envio` desde a migration
   0032. Sem sinal, o lançamento vai para a fila do celular e a pessoa volta para a tela de
   antes com "Guardado no celular"; o contador "esperando sinal" fica na faixa do topo. Quando o sinal volta com o Rebrota
   aberto no navegador (fechado, não envia), a fila é enviada sozinha, ou pelo "Enviar agora", com uma chave de
   formulário nova (`/sem-sinal?handler=Token`). O servidor valida como sempre: o que ele recusar vai para "Precisa
   corrigir", e "Abrir para corrigir" abre o formulário preenchido. Cada tela aberta ganha um código de envio novo
   (`envio`, gerado no celular): o mesmo lançamento enviado duas vezes grava uma só (índices da migration 0026). Com
   sinal, os formulários de campo também vão por trás (cabeçalho `X-Sem-Sinal`: o redirecionamento vira
   `{ "ir": ... }`, `RespostaSemSinal`); se a rede cair no meio, o lançamento fica na fila. Destino na mesma tela com
   outra âncora recarrega a tela (senão o salvo e o aviso não apareciam). A fila sai uma vez por vez: a trava da tela
   liga antes de ler a fila e, entre abas, a do navegador (Web Locks); cada item é conferido antes de ir e marcado "em
   envio" (a tela fechada no meio do envio não sabe se chegou: a próxima espera 20 s e manda, e o servidor descarta o
   repetido). O envio da fila vai com `X-Sem-Sinal: fila`, e o servidor não guarda aviso para a próxima tela (o celular
   já diz quantos foram). Corrigir ou excluir um
   lançamento já enviado, cerca e mapa e o simulador continuam pedindo sinal. Sair da conta avisa se há lançamentos
   guardados e apaga do celular as telas da fazenda. No iPhone, o Safari pode apagar o que o site guardou se o Rebrota
   ficar uns 7 dias sem ser aberto: vale abrir de vez em quando com sinal. Roteiro de teste nos aparelhos:
   [`docs/teste-sem-sinal.md`](docs/teste-sem-sinal.md).
12. **Saúde do rebanho** (`/fazenda/{id}/saude`, migration 0027): vacina, vermífugo, tratamento, doença, veterinário e
   morte por lote, com dose, animais, custo e quando repetir. A morte baixa a quantidade do lote (ou encerra, se
   morreram todos) e não se exclui. Próximas doses, remédios com validade e lote perdendo peso em duas pesagens vão
   para "O que merece sua atenção?". O custo entra no relatório financeiro sem virar despesa (`ServicoSaude.ComoDespesas`).
   O app registra e lembra; não diagnostica.
13. **Manutenção da fazenda** (`/fazenda/{id}/manutencao`, migration 0028; no menu, aba de **Gastos e manutenção**, ao
   lado dos gastos do mês e do relatório; o vaqueiro, que não vê dinheiro, abre só a manutenção): estruturas com pasto e ponto no mapa (toque
   ou GPS, que funciona sem sinal); problema, reparo e revisão com foto e custo. O reparo fecha os problemas em aberto;
   problema em aberto e revisão vencida vão para a atenção. Cisterna e caixa d'água guardam quanto cabe e o nível
   visto pelo produtor; poço e água encanada contam como fonte que não acaba; o lote bebe numa fonte só
   (`lote.represa_id` ou `lote.estrutura_agua_id`).
14. **Autonomia** (`/fazenda/{id}/autonomia`, migration 0029, `ServicoAutonomia`): até quando a comida guardada e a água
   dão sem chuva, em faixa (a data mais cedo com o gado ganhando peso). Comida de volume (silagem, palma, feno,
   capineira) e complemento não se somam; o pasto fica fora da conta de dias. Cartão na visão geral, balanço por
   fonte, o que falta lançar e a estimativa guardada uma vez por dia (`estimativa_autonomia`). As entradas da conta
   (`EntradasAutonomia`) saem de `AutonomiaDaFazendaWeb`, que o simulador reaproveita.
15. **Simulador** (`/fazenda/{id}/simulador`, migration 0030, `ServicoSimulador`): sem chuva por 30, 60 ou 90 dias,
   vender, comprar, mudar o trato e segurar o lote, refazendo a mesma conta numa cópia dos dados. Mostra antes x
   depois, o que falta comprar e o dinheiro para atravessar (comida que falta + custos fixos). "Fiz isso" abre o
   lançamento preenchido; cenários guardados. Não grava nada na fazenda nem diz "venda" ou "segure".
17. **Equipe e privacidade** (migration 0042, `/fazenda/{id}/equipe`, só o dono e o suporte, no menu como "Equipe e dados"):
   o dono põe gerente ou vaqueiro (cria o acesso com senha temporária, ou usa um que já existe). O administrador também põe e
   tira da equipe na página da fazenda na área técnica, entre os acessos já criados. Gerente vê e grava tudo, menos a equipe; vaqueiro vê a
   fazenda e lança no campo, sem as telas de dinheiro (custos, vendas, simulador, relatório de seca, calculadoras: 404, e
   em "Gastos e manutenção" só a manutenção fica). Quem lança fica como autor. Na mesma tela, "Baixar os dados da fazenda" (JSON, sem fotos). O
   histórico de acessos (IP e navegador) é apagado depois de 6 meses (`LimpezaDeAcessos`, função `limpar_acessos_antigos`).
   Com `Sistema:Termo:Versao` (e `Sistema:Termo:Url`) configurados, cada pessoa aceita o termo uma vez por versão
   (`/conta/termo`); sem a versão, nada é pedido.
16. **Venda e comida ampliadas** (migration 0031): venda do lote (`/lote/{id}/venda`; todos encerram o lote), vendas e
   margem (`/fazenda/{id}/vendas`), palma e capineira no campo (`/fazenda/{id}/estoque/campo`: o corte entra no estoque
   sem custo), calculadoras (`/fazenda/{id}/estoque/calculadoras`, com os números do produtor; na palma, a referência pública de consumo da espécie, com botão "Usar" e a fonte, em `frases.pt-BR.json` › `palma`), qualidade da água
   (`/fazenda/{id}/agua/qualidade`, o laudo como veio) e "se uma fonte secar" na autonomia.
   **Palma** (`ServicoPalma`): referências públicas de consumo (IPA/Sudene 2021 para a vaca de leite, Embrapa Semiárido
   2016 para cabra e ovelha), editáveis no arquivo de frases e mostradas na calculadora e no "O que ele come", sempre
   com o lembrete de que palma não pode ser a única comida. Lote com palma e sem silagem, feno, capineira ou "outro"
   lançados mostra o aviso no "O que ele come". O conselho do veranico separa o milho e o capim (esperar a chuva firmar)
   da palma (a raquete cicatrizada pode ir para a terra antes).

18. **Pasto vedado** (migration 0046, `/area/{id}/vedacao`, `ServicoVedacao`): no detalhe do pasto, piquete ou caatinga, o
   produtor veda (desde quando e, se quiser, por quantos dias), libera ou marca "lançado por engano" (`cancelado_em`). Uma
   vedação aberta por área (índice único); pasto com lote não é vedado; um lote que entra no pasto libera a vedação no dia em
   que entrou (gatilho em `lote_local`). O cartão compara a comida no pasto (verde e capim seco em pé, a escala de
   `ServicoHoraDeMudar.Escala`) da foto de quando vedou com a mais recente, sem número; de fevereiro a abril, sem vedação,
   lembra que é a época de vedar. Prazo vencido vai para "O que merece sua atenção?". Referência da Embrapa (uso de 40 a 80
   dias depois de vedar; búfel vedado em março e usado em junho) no arquivo de frases (`vedacao`). Funciona sem sinal.

19. **Nota do corpo** (escore corporal, migration 0047, `/lote/{id}/escore`, `ServicoEscore`): nota do lote de 1 a 5, de meia em
   meia, olhando costelas, coluna e garupa (o que cada nota quer dizer fica no arquivo de frases, `escore`), com o dia e, se
   quiser, quantos animais olhou. Funciona sem sinal; lançada por engano sai com `cancelado_em`. A ficha do lote mostra a
   última nota, se subiu ou caiu e, depois de 30 dias, lembra de olhar de novo. Vão para a atenção: vaca e novilha com a
   última nota abaixo de 3 (alvo de 3 a 4 na estação de monta, Embrapa Rondônia, escala de 1 a 5) e qualquer lote cuja nota
   caiu meio ponto ou mais (notas com até 90 dias entre elas; só notas dos últimos 60 dias contam).

20. **Calendário da seca** (`/fazenda/{id}/calendario`, em Acompanhamento, `ServicoCalendario`): o ano da fazenda em seis
   etapas (palma, plantio, silagem e feno, vedar, a conta da seca, atravessar a seca), cada uma com quando, o que fazer, como
   a fazenda está nela (palmais no campo, pastos vedados, lotes sem nota do corpo recente) e o link da tela que a acompanha;
   "É agora" marca a etapa do mês. Com 3 anos completos de chuva, as datas saem da própria fazenda: o mês em que a chuva mais
   vezes pegou (`ServicoInverno.MesMaisComum`) e o mês que mais chove em média (`MesQueMaisChove`, 2 anos de cada mês); sem
   isso, as épocas comuns do sertão. Só leitura; textos e fontes em `calendario` no arquivo de frases.

21. **Primeiros passos** (`/fazenda/{id}/primeiros-passos`, migration 0048, `ServicoPrimeirosPassos`): o que lançar para o app
   funcionar, em ordem. *Essencial* (as contas dependem dele): conferir os pastos, cadastrar o rebanho, pesar cada lote, dizer
   onde cada lote bebe, informar a água guardada (profundidade da represa; na represa cadastrada pelo produtor, o tamanho de
   cheia e o nível; na coberta de plantas, também o nível; litros da cisterna), "O que ele come", contar o
   estoque e definir o estoque mínimo. *Recomendado*: custos fixos, estruturas da manutenção, palma e capineira, vacina e
   vermífugo, nota do corpo, pluviômetro e equipe. Cada passo se marca sozinho pelos dados (`RepositorioPrimeirosPassos`
   conta o que foi lançado); à mão, só "Os pastos estão certos", "Não uso isso" (`passo_inicial`; pastos, rebanho, pesagem
   e água do lote não aceitam) e "Fazer depois" (migration 0051): o passo continua faltando, mas o próximo passo do cartão
   pula ele até os outros acabarem, para nenhum passo travar o cartão; "Fazer agora" desfaz. A represa que fica fora do
   desenho da fazenda (aguada vizinha) só entra na água guardada se algum lote bebe nela, e o cartão dela diz que fica fora
   e não pede a profundidade. Cada passo diz o que fazer, por que importa e leva à tela certa; o lote, a represa ou a
   cisterna que falta vira link direto (a tela de cada link precisa concluir o passo: a Água do lote, `/lote/{id}/agua`,
   grava onde o lote bebe hoje, que é o que o passo confere, e a reserva junto, opcional; a água que não está na lista se
   cadastra dali mesmo, e o cadastro volta com ela marcada). Na visão geral, um cartão com o progresso e o próximo passo fica até os essenciais
   acabarem. Veem o dono, o gerente e o suporte (o vaqueiro e o administrador comum, não). No painel de suporte, *Primeiros
   passos das fazendas* mostra o andamento de cada fazenda, quem fez menos primeiro. Textos em `primeirosPassos` no arquivo
   de frases.

22. **Crédito rural** (`/fazenda/{id}/credito`, em Gestão da fazenda, `ServicoCredito`): pedido de produtor ("uma área que
   mostra a documentação necessária e cada tipo de linha de crédito"). Na Bahia quem financia é o Banco do Brasil, então a
   tela segue o BB: o produtor escolhe o perfil (agricultor familiar/Pronaf, médio/Pronamp, produtor maior) e para que é o
   dinheiro (despesas do ano, animais e estrutura, água, pasto e palma, tecnologia) e vê as linhas que combinam (Pronaf
   Custeio, Mais Alimentos, Semiárido, Mulher e Jovem, Pronamp Custeio e Investimento, Custeio Agropecuário, RenovAgro,
   Moderagro, Moderinfra, Inovagro), cada uma com para quem, o que financia, um exemplo na fazenda, como paga, como pedir e
   os documentos a mais. Depois, a lista básica de documentos por grupo (para que serve e onde tirar na Bahia: Cefir/Inema,
   Incra, Receita, Adab, Rede CAF), o passo a passo no BB, dicas, o que fazer se a seca apertar (prorrogação, com o relatório
   de seca) e os relatórios do Rebrota para levar ao banco. Sem juros nem limites (mudam todo 1º de julho). Todo o conteúdo
   fica em `credito` no arquivo de frases, com as fontes no comentário: revise a cada Plano Safra. Linha que cita documento
   inexistente faz o app não subir (conferido no construtor do serviço e nos testes). Tela de dinheiro: o vaqueiro não abre.
   **Lista "Já tenho"** (migration 0049, `credito_documento`): em cada documento o produtor marca "Já tenho" ou, no documento
   que vale só em um caso (casado, terra de outro, posseiro, CAF...), "Não preciso"; "Desfazer" apaga a marca (preferência
   da fazenda, não lançamento). O topo mostra quantos ele já tem dos documentos da tela, sem contar os "Não preciso"
   (`ServicoCredito.Conferir`). "Já tenho" marcado há mais de um ano pede para conferir a validade ("Conferi: ainda vale"
   renova o dia). A marca é pela chave do documento no arquivo de frases: não troque a chave de um documento já usado.
   **Três partes em vez de uma página comprida** (antes eram ~16 telas de rolagem no celular): *Qual linha* (`/credito`),
   *Documentos* (`/credito/documentos`) e *No banco* (`/credito/no-banco`), numeradas numa barra de abas no alto (a de
   documentos com "3 de 20"), cada uma terminando com o botão da próxima; perfil e objetivo vão junto no endereço de uma
   parte para outra. Depois de escolher, o formulário vira um resumo ("Sua escolha · Trocar"). Na lista, os grupos abrem
   e fecham com a conta de cada um (`ListaDeDocumentos.Contar`) e começa aberto só o primeiro em que falta documento; em
   cada documento, "Já tenho" fica à vista e "para que serve / onde tirar" abre ao tocar no nome. Link `#doc-…` abre o
   grupo do documento e a impressão abre tudo (`app.js`). No banco, o passo a passo fica à vista; dicas e seca abrem com
   um toque.
   **Estoque mínimo** (`/fazenda/{id}/estoque/minimo`, `racao_minimo`): por produto, abaixo de quantos kg o produtor quer ser
   avisado. Chegando nele, o cartão do produto avisa e vai para "O que merece sua atenção?" (sem repetir o ponto de "ração
   acabando"). Um mínimo valendo por produto (índice único); muda no lugar e sai com `cancelado_em`.

## Contrato com o job Python (`pipeline/job_satelite.py`)

O resultado pode chegar por arquivo (acima), e a aplicação faz a gravação e o cálculo da faixa normal
(`ResultadoDoScript` e `CalculoFaixaNormal`, no Core). O job diário (`pipeline/job_satelite.py`, cron
`pasto-job-satelite` do `render.yaml`, de hora em hora) conversa com a aplicação só pelo banco: lê as áreas, grava
`imagem` e `leitura` e marca `area.satelite_lido_ate`; área sem nada lido recebe o histórico desde 1º de janeiro de
2018 na primeira rodada. A faixa normal das áreas que ganharam leitura é recalculada pela aplicação
(`RecalculoDaFaixaNormal`, a mesma conta da importação, marcando `faixa_calculada_em`). O que o job respeita (as
restrições estão no SQL):

- **Áreas a processar:** `SELECT id, ST_AsGeoJSON(geom) FROM area WHERE ativa AND leitura_liberada` (a parte de
  uma divisão fica travada até a aprovação). Geometria em SIRGAS 2000
  (EPSG:4674). Se `area.desenho_alterado_em` for mais novo que a última leitura, o desenho mudou: o banco
  já apagou as leituras e a faixa dela, e o histórico deve ser processado de novo desde 2018.
- **`imagem`:** upsert por `cena_id` (id do item no STAC). `satelite` em texto (ex.: `sentinel-2b`,
  `landsat-8`; a aplicação tira do id da cena em `ResultadoDoScript.Satelite`).
- **`leitura`:** upsert por `(area_id, imagem_id)`. `ndvi` e `ndti` entre −1 e 1 (o banco recusa fora
  disso). `pct_limpa` = % da área sem nuvem; `valida = pct_limpa >= 80` (o banco exige). Leituras
  inválidas ficam gravadas para auditoria. Duplicatas do mesmo dia podem ficar: a aplicação usa o
  Sentinel-2 antes do Landsat e, no mesmo satélite, a de maior `pct_limpa`. Landsat só entra já ajustado
  para a escala do Sentinel-2 (`harmonizar.py`): sem o ajuste ele sai cerca de 0,08 de NDVI acima.
- **`passagem_satelite`:** uma linha por `(fazenda_id, cena_id)` (migration 0105), gravada pelo job para cada cena
  Sentinel-2 ou Landsat que cobre a fazenda e que ele conferiu: lida sem erro (nesta rodada ou antes) ou com mais de 60% de nuvem
  na cena inteira (essa não é lida). Cena com erro ou recusada pela trava de sanidade não entra. A aplicação junta as
  passagens depois da foto do topo no aviso "Nas passagens de 10 e 13 de dezembro, as nuvens cobriram a fazenda."
- **`ajuste_satelite`:** a reta Sentinel-2 = a + b × Landsat de cada fazenda, uma linha por `(fazenda_id, grupo,
  indice)` (migration 0106; `grupo` = `oli`, o Landsat 8 e 9). O job mede uma vez, com o histórico desde 2018, e aplica
  nas cenas seguintes. `usado = false` (menos de 15 pares): o Landsat não entra e o job mede de novo depois de um mês.
  O banco só aceita reta usada com 15 pares ou mais, `b` entre 0,5 e 2 e `a` entre −0,5 e 0,5.
- **`faixa_normal`:** uma linha por `(area_id, indice, mes)`, com `indice` = `ndvi` ou `ndti`. Calculada
  sobre a **mediana mensal de cada ano anterior ao atual**: `p25`, `mediana`, `p75`, `menor`, `maior`,
  `valores_anuais` (jsonb `{"2019": 0.41, ...}`, a mediana daquele mês em cada ano, usada em "só em 2023
  estava assim" e no gráfico de barras), `anos_usados` e `ultimo_ano`. A aplicação só compara com 4 anos ou mais.
- **`processamento`:** o botão "Processar agora" grava `origem='manual', status='pendente'` (o banco aceita
  um pendente por vez). O job pega o pendente, muda para `executando` com `inicio`, e termina em
  `concluido` ou `erro` com `fim`, `imagens_novas`, `erros` e `mensagem`. Execuções do cron gravam
  `origem='agendado'`. A aprovação de uma divisão grava `origem='divisao'` com `historico_desde` (2018-01-01);
  se ela pegou um pedido que já estava na fila, as partes novas, sem leitura, entram pela regra do desenho novo
  (histórico desde 2018).
- Valores de enum sempre em minúsculas: `pasto`, `caatinga`, `piquete`, `represa`, `pendente`…

## Regras de linguagem

Implementadas em `LeituraDoPastoService` (função pura, testada) e escritas em `Textos/frases.pt-BR.json`.
Cada cartão segue a mesma ordem: **como está** (situação do verde contra a faixa do mês, com a posição
entre os anos), **desde quando** está abaixo do normal, **ano passado** no mesmo mês (até 10% é
"parecido"; acima de 30%, "bem melhor/pior"), **ritmo** (só quando seca mais rápido que o normal ou
começa a verdejar), **o que isso quer dizer no pasto** (verde × capim seco em pé, só pasto e piquete) e
a **ação** no imperativo (pasto rapado, capim seco em pé, caatinga com menos folha; "Confira no campo."
quando o mês tem uma foto boa só). Selos: "Melhor que o normal", "Normal para a época", "Mais seco que o
normal", "Muito mais seco que o normal" e "Sem foto recente". O topo do painel resume a fazenda pela
pior situação entre as áreas, com a ação da área mais crítica, e mostra a data da foto ("há 7 dias");
o cartão só fala de data quando a foto boa dele é outra (tempo nublado). A régua "Comparado com os
outros anos" mostra a faixa do normal, cada ano anterior e o atual, e some com menos de 4 anos. Os
limiares do ritmo (0,02 e 0,03 de NDVI em 45 dias) ainda não têm calibração de campo; por serem desse
tamanho, o Landsat só entra na série depois do ajuste entre satélites.

A marca (símbolo, logotipos, favicon, ícones do app e a foto de perfil do Instagram) e o guia de uso ficam em `docs/marca`; no app, o símbolo sai de `Pages/Shared/_Marca.cshtml`. O tema é o claro (leitura no sol), com letra de 17 px. O escuro vale para quem o escolhe em "Minha conta", só na área logada; fora dela (tela de entrar, criar acesso) é sempre o claro. A tela de entrar não é guardada pelo service worker (o código do formulário poderia estar vencido): sem sinal, abre o aviso de que entrar precisa de sinal. As telas claras declaram `color-scheme: only light` (e `darkreader-lock`), para o modo escuro automático do navegador não inverter as cores por conta própria. O link
"Falar com a gente" abre o WhatsApp do número em `Sistema:WhatsApp` (com DDI e DDD; vazio esconde o link).

23. **Lote de leite** (migration 0052, `ServicoLeite`, `RepositorioLeite`): o app nasceu no gado de corte; o leite entra
   por lote, não por fazenda (quem tira leite quase sempre tem também bezerros, garrotes e vacas secas). No cadastro e na
   edição do lote de vaca, cabra, ovelha, misto ou outro, a pergunta "Este lote dá leite?" (`lote.finalidade`, `corte` ou
   `leite`; categoria que não dá leite volta a `corte` sozinha, e a mudança vai para o histórico do lote).
   **Leite do dia** (`/lote/{id}/leite`, funciona sem sinal, o vaqueiro lança): litros do dia somando as ordenhas e quantos
   animais foram ordenhados, um lançamento por lote e por dia (índice único). Corrige-se no lugar e exclui-se com
   `cancelado_em`, com rastro (`alteracao`), `envio` e `Versao`, como os outros lançamentos. A ficha do lote mostra a média dos
   últimos 7 dias (dos dias lançados), por animal, a comparação com a semana anterior (com 3 dias ou mais em cada uma) e
   lembra de lançar depois de 3 dias sem leite; queda de 15% ou mais vai para "O que merece sua atenção?" (30% ou mais,
   grave). Para o dono, o gerente e o suporte: a comida do trato por litro (o "O que ele come" com o preço lançado ou o da
   última compra; o pasto não conta), o preço do litro e o que sobra.
   **Leite da fazenda** (`/fazenda/{id}/leite`, link em Rebanho): o leite por dia somando os lotes, o mês a mês (lançado,
   vendido, recebido, preço do litro) e as **vendas do leite** (`/fazenda/{id}/leite/vendas/nova`: litros entregues, valor
   recebido, comprador opcional; um pagamento por quinzena ou mês, porque o tanque mistura os lotes). Preço do litro: média
   pelos litros das vendas dos últimos 90 dias, senão a última. Tela de dinheiro: o vaqueiro não abre.
   **O leite nas outras contas:** a água do lote de leite soma 1,5 litro por litro de leite (média dos 7 últimos lançamentos;
   Murphy, 1983; a Embrapa fala em 60 a 90 litros por vaca em lactação por dia) e o simulador reduz junto quando vende parte
   do lote; com algum lote de leite, o calor avisa a partir do índice 72 (perigo) e 79 (emergência), mais cedo que no gado
   de corte (Armstrong, 1994); nos primeiros passos, "Lançar o leite" entra depois da pesagem. Os limites da conferência
   (60 litros por vaca e 10 por cabra ou ovelha por dia) e a queda que vira atenção ficam em `Leite` no `appsettings.json`.
   Textos em `leite` no arquivo de frases. Ainda não tem: vaca por vaca (parto, cio, secagem, intervalo entre partos), CCS e
   qualidade do leite, receita do leite no relatório financeiro e comparação de custo por litro entre comidas.

24. **Consulta por CAR** (migrations 0054 e 0055, `ConsultaPorCar`, `ServicoConsultaCar`, `RepositorioConsultaCar`): dois perfis
   novos para quem não é produtor, **técnico de campo** (`tecnico`, o gestor de obra) e **agente de crédito** (`credito`).
   Quem faz as duas coisas (acompanha a fazenda e analisa o financiamento) tem o perfil **técnico de campo e agente de
   crédito** (`tecnico_credito`, migration 0058): no login recebe os dois papéis e faz tudo o que cada um faz.
   O suporte cria o acesso em Suporte › Novo acesso (o administrador também, em Usuários, que aceita e-mail ou celular
   com o teclado de e-mail no celular). O perfil se troca em Usuários › Mudar perfil (ou na ficha do suporte); a troca
   encerra as sessões abertas. Eles entram direto em
   `/consulta` (sem fazenda), digitam só o número do CAR (com ou sem pontos e traços; o código confere a UF e o
   município do IBGE) e recebem o relatório do imóvel com dados públicos:
   - **SICAR** (WFS do GeoServer do CAR, `sicar:sicar_imoveis_{uf}`, EPSG:4674): situação, condição, tipo, área declarada,
     município, módulos fiscais, datas e o desenho. O SICAR público não traz nome da fazenda, dono, reserva legal nem APP.
   - **INPE TerraBrasilis**: o bioma (um ponto dentro do imóvel, `ST_PointOnSurface`, contra o limite do bioma; primeiro
     os biomas da UF), o desmatamento anual do **PRODES** desse bioma e as **unidades de conservação** e **terras
     indígenas** que cruzam o imóvel, pedidos pelo retângulo do imóvel.
   - **IBAMA** (ArcGIS REST de `pamgia.ibama.gov.br`, EPSG:4674): **embargos** do IBAMA e do ICMBio (base do ICMBio de
     2022, citada assim) que cruzam o imóvel, com o número do termo ou do auto, a data, a descrição e a área dentro;
     embargo "Sem Geometria" fica de fora e o desenhado a partir de um ponto sai como "local aproximado". **Autos de
     infração** a até 1 km do imóvel (cancelados ficam de fora), com tipo, situação no IBAMA e valor da multa.
   - **INPE Queimadas** (WFS do TerraBrasilis, satélite de referência, uma camada por ano desde `QueimadasDesde`, 2019, e
     a do ano corrente): **focos de queimada** a até 1 km do imóvel, ano a ano, dentro e em volta.
   Nome, CPF e CNPJ de quem foi embargado ou autuado e o nome do imóvel não são pedidos às fontes nem gravados (a
   consulta pede só os campos que usa).
   O cruzamento é no PostGIS: cada polígono é recortado pelo imóvel e a área dentro (geodésica, em hectares e tarefas)
   é calculada por gatilho; polígono que não cruza o imóvel é recusado. O relatório tem o sumário por fonte (ok, atenção,
   alerta ou "não veio"), a identificação, o mapa (imagem Esri, contorno e o que caiu dentro), o desmatamento antes e
   depois do **marco de 31/07/2019** (com a data da imagem quando o INPE tem; senão, ano maior que 2019), ano a ano e
   polígono a polígono, UC e TI, embargos e autos, focos de queimada por ano, avisos (o INPE não diz se a supressão foi
   legal; o CAR é autodeclarado; auto e foco são pontos, por isso a faixa de 1 km) e as fontes citadas. Os pontos ficam
   em `consulta_car_ponto`: a distância até o imóvel sai do PostGIS por gatilho (0 dentro dele) e ponto a mais de 1 km
   é recusado. No sumário, embargo é alerta; auto dentro do imóvel é alerta e em volta, atenção; foco dentro é atenção.
   Consulta feita antes da 0055 diz que não trazia essas fontes. Botão **Imprimir** (sai claro, em A4, com as cores) e **Consultar de novo**.
   Cada consulta é uma foto do que as fontes diziam: `consulta_car` e `consulta_car_ocorrencia` e `consulta_car_ponto` não aceitam UPDATE nem
   DELETE, e todos os campos do SICAR ficam em `sicar_campos`. A mesma pessoa que repete o CAR em 24 horas reaproveita
   a consulta (com aviso; "Consultar de novo" força a busca); limite de 30 consultas por hora por pessoa. Sem o imóvel do
   SICAR nada é gravado; sem o INPE, a consulta sai com o que veio e diz o que faltou e por quê. Tempo de espera curto
   por fonte (10 s no SICAR, 20 s no INPE, no IBAMA e no Queimadas; as fontes depois do SICAR são buscadas ao mesmo
   tempo). Resposta cortada pelo limite da fonte vira "fora do ar" com o motivo (resposta cortada), mantendo o que veio. Configuração em `ConsultaCar` no `appsettings.json`.
   **Acesso:** `/consulta` só para técnico, agente de crédito e administrador (`FiltroConsulta`; os outros recebem 404);
   cada um vê só as próprias consultas; o administrador abre o relatório de qualquer uma pelo endereço. Técnico e agente não veem fazendas de produtor (a não
   ser que tenham sido postos na equipe de uma); o agente de crédito vê os dados de uma fazenda só com a autorização
   do dono (item 26). A tela mostra também as **respostas dos produtores** dos últimos 7 dias (aceitou ou recusou o
   relatório ou o pedido para ver os dados), com o atalho para o envio ou a lista de fazendas.
   **Rede:** o ambiente precisa alcançar `geoserver.car.gov.br`, `terrabrasilis.dpi.inpe.br`, `pamgia.ibama.gov.br` e, para o mapa,
   `server.arcgisonline.com`. O GeoServer do CAR só aceita TLS 1.2 com troca de chave RSA (`AES256-GCM-SHA384`), que o
   .NET no Linux recusa por padrão: o cliente do SICAR (`ClienteSicar.Manipulador`) libera essa suíte só para esse
   servidor, mantendo o TLS 1.3 e as ECDHE. Reserva legal, APP, SIGEF/SNCI e as outras fontes novas: item 29.
25. **Relatório do CAR na fazenda** (migration 0056, `RepositorioEnvioCar`, `ServicoCarNaFazenda`, `CarNaFazendaWeb`): quem fez
   a consulta envia o relatório ao produtor, na tela do relatório, **pelo celular dele** (o login; o produtor precisa ter
   acesso ativo) ou **por uma fazenda em que está na equipe** (vai para o dono, com a fazenda já escolhida). O produtor vê
   em **Avisos** ("Esperando a sua resposta", que conta no número do sino até ele responder) e abre
   `/notificacoes/car/{envio}`: a resposta no alto e o relatório embaixo. **Aceitar** guarda na fazenda que ele escolhe;
   o sistema **reconhece** a fazenda que já tem o mesmo CAR aceito ou cujo desenho cruza o do CAR (vem marcada e na
   frente), mas o aceite é sempre dele. **Recusar** só grava a data. Aceito, o relatório fica em Crédito rural ›
   Documentos, no item "Recibo do CAR" (`/fazenda/{id}/credito/car/{envio}`; o vaqueiro não abre, como as outras telas
   de dinheiro), e a Visão geral ganha um cartão quando o relatório mostra mata tirada depois de 31 de julho de 2019 (só
   o desmatamento; o embargo aparece no relatório). Quem enviou vê cada envio (esperando, aceito, recusado, retirado, com a data) e pode **retirar**; o
   dono (ou o suporte por ele, com a trilha) pode **tirar da fazenda**. Nada se apaga: `consulta_car_envio` só muda
   para aceito, recusado ou retirado, uma vez cada, e os gatilhos conferem quem envia (só quem fez a consulta), para
   quem (produtor ativo, dono da fazenda; pela fazenda, só quem está na equipe dela) e quem retira. Um envio vivo por
   consulta e produtor; o campo `envio` do formulário não grava duas vezes. Na fazenda, o relatório sai em linguagem
   de campo (frases em `carNaFazenda`): sem siglas, área em tarefas, datas por extenso, o que fazer e as fontes
   citadas no fim, fechadas (a licença do INPE pede a citação). Limite de 30 por hora por pessoa, somando os envios e
   os pedidos para ver os dados (`LimiteEnviosPorHora` em `ConsultaCar`).
26. **Agente de crédito vê os dados da fazenda** (migration 0057, `RepositorioAutorizacaoDados`, `ServicoAutorizacaoDados`,
   `ServicoRetratoCredito`, `RetratoDaFazendaWeb`): com a autorização do dono, o agente de crédito vê um **retrato** da
   fazenda no Rebrota, só para leitura, por **90 dias** a partir do aceite (fuso da Bahia, o último dia inclusive).
   - **Pedido:** na tela do relatório do CAR (`/consulta/{id}#dados`), pelo celular do produtor ou por uma fazenda em que
     o agente está na equipe. O produtor responde em Avisos (`/notificacoes/dados/{pedido}`, conta no sino): escolhe a
     fazenda (a reconhecida pelo CAR ou pelo desenho vem marcada, como no item 25; pela fazenda, já vem escolhida) e o
     que mostrar: **a fazenda** (município, área, relatórios do CAR aceitos), **chuva e seca** (o relatório de seca),
     **rebanho** (cabeças por tipo, corte e leite, pesagens dos últimos 6 meses, vendas dos últimos 12 meses com o
     valor), **pasto** (a situação de hoje, sem número do satélite) e **gastos** (custos fixos, despesas e ração
     comprada deste ano e do ano passado, pelo `RelatorioFinanceiro`). Tudo vem marcado, menos os gastos. O produtor
     também pode autorizar direto em Crédito rural › No banco, com o celular do agente.
   - **Quem autoriza:** só o dono (o suporte por ele, com a trilha). O gerente vê a lista e não muda; o vaqueiro não
     abre (tela de dinheiro). Em Crédito rural › No banco, "Quem vê os dados da fazenda" mostra cada agente, até
     quando, o que vê, a última abertura, **Tirar a autorização** e **Ver o que foi aberto**
     (`/fazenda/{id}/credito/dados/{autorizacao}`: cada abertura com dia, hora e partes).
   - **Agente:** `/consulta/fazendas` lista as que valem (com aviso nos últimos 15 dias e **Pedir de novo**, que vai ao
     dono como pedido novo e, aceito, conta 90 dias de novo e encerra a anterior) e as outras (esperando, vencida,
     recusada, tirada, trocada); **Desistir** grava a data. O retrato fica em `/consulta/fazenda/{autorizacao}`, ao vivo
     enquanto vale, com o botão de imprimir; vencida, tirada ou trocada responde 404. O administrador abre qualquer
     autorização aceita (sem registrar abertura).
   - **No banco:** `autorizacao_dados` e `autorizacao_dados_leitura`. Nada se apaga (DELETE recusado); aceitar, recusar,
     tirar e trocar gravam a data, uma vez. Os gatilhos conferem: o pedido só de agente de crédito ativo para produtor
     ativo; o aceite só do dono da fazenda, com prazo de até 90 dias; uma autorização viva por agente e fazenda e um
     pedido esperando por agente e produtor (índices únicos); renovar marca a anterior como trocada
     (`substituida_por`). Cada abertura grava uma linha por parte mostrada, e o banco só aceita a leitura de autorização
     valendo e de parte autorizada; a leitura não muda nem se apaga.
   Textos em `autorizacaoDados` (produtor) e `consultaCar.dados` (agente). Ainda não tem: o técnico de campo vendo dados
   (o modelo aceita, a tela é só do agente de crédito).

27. **Consulta pela localização** (migration 0059, `ConsultaPorLocal`, `ServicoConsultaLocal`, `RepositorioConsultaLocal`,
   `consulta-local.js`): na fazenda, o profissional toca em **GPS**, ao lado do campo do número no cartão "Nova consulta"
   de `/consulta` (o botão envia o formulário do ponto pelo atributo `form=`; nota opcional em "Anotar o lugar", "porteira
   da sede"). O celular pega a localização (GPS do navegador, sem biblioteca; espera até
   20 s por precisão de 20 m e vai com a melhor leitura) e envia o ponto, a precisão e a hora do GPS. O Rebrota procura no
   SICAR, nas camadas das UFs cujo retângulo (malha do IBGE, com folga de ~5 km) contém o ponto, os imóveis num retângulo
   do tamanho da precisão (entre 10 e 500 m) em volta dele (`BBOX` com a latitude primeiro: com a longitude primeiro e com
   `INTERSECTS` de ponto o serviço volta vazio), e o PostGIS mede a distância de cada um (0 com o ponto dentro). Um só
   CAR com o ponto dentro vira a consulta de sempre (reaproveitando a das últimas 24 horas); mais de um (desenhos
   sobrepostos, divisa, GPS impreciso), o profissional **escolhe** na lista (`/consulta/local/{id}`), só entre os
   achados; nenhum, a tela diz e oferece digitar o número. Dali em diante é o mesmo fluxo: relatório, envio ao produtor e
   pedido para ver os dados.
   **Sem sinal:** o formulário é de campo (`data-sem-sinal`): o GPS funciona sem internet, o ponto fica na fila do
   celular (`/sem-sinal`) e vai sozinho quando o sinal volta, com o mesmo código de envio (o banco grava uma vez só).
   O ponto guarda a hora do GPS (`marcado_em`) e a da chegada (`recebido_em`); chegando mais de 5 minutos depois, a tela
   diz "marcado sem sinal, chegou às ...". Com o SICAR fora do ar ou o limite por hora (as buscas contam no mesmo limite
   de 30), o ponto fica **esperando**, com o motivo, e lista em **Pontos marcados** com o botão **Buscar o CAR agora**.
   **Ponto gravado:** `consulta_local` guarda sempre o ponto (EPSG:4674, dentro do Brasil), a precisão (até 5 km), a nota,
   os CARs achados com a distância e a consulta em que virou. O ponto, quem marcou e quando não mudam e nada se apaga; o
   que já virou consulta não volta; a consulta ligada precisa ser de quem marcou (gatilho). O relatório mostra **Marcado
   no local** (quando, dentro do imóvel ou a quantos metros dele, a precisão, as coordenadas) e o ponto no mapa, e
   "Minhas consultas" marca as que vieram de um ponto. É a comprovação da visita para o crédito; a localização só sai do
   celular quando a pessoa toca no botão.

28. **Anotações da visita e busca nas consultas** (migration 0060, `ServicoNotaVisita`, `RepositorioNotasVisita`,
   `BuscaConsultas`): no relatório da consulta (`/consulta/{id}#anotacoes`, atalho "Anotar a visita" no topo), quem fez a
   consulta anota o que viu no imóvel, com texto e uma foto (as duas opcionais, não as duas vazias). O formulário é de
   campo (`data-sem-sinal`, campo `envio`): sem sinal, a anotação e a foto reduzida esperam no celular. Como a consulta,
   a anotação não se altera nem se apaga (gatilho `consulta_car_nota_regras`; só quem consultou anota) e fica fora do
   relatório impresso e do enviado ao produtor; o administrador só lê. Em "Minhas consultas", a busca (GET `?busca=`)
   acha pelo município (sem acento) ou por parte do número do CAR (com ou sem pontos), e os filtros (`?filtro=`) mostram
   as com desmatamento ou embargo, as sem (só quando o PRODES veio), as marcadas no local e as com anotação. Tudo no
   banco: a lista mostra as 50 mais recentes e diz quantas a busca achou.

29. **Fontes novas do relatório do CAR** (migration 0061, `ClienteAlerta`, `ClienteCarTemas`, `ClienteIncra`,
   `ClienteRecortes`, `pipeline/servico_recortes.py`, `pipeline/carregar_sigmine.py`). Todas buscadas ao mesmo tempo
   que as outras, cada uma com o próprio tempo limite. Fonte que falha **nunca** vira "nada encontrado": a seção diz
   "Não foi possível consultar [fonte] agora" e o relatório segue. Áreas em hectares e tarefas, recortadas pelo imóvel
   e medidas no PostGIS (geodésica). Cada seção traz um aviso curto do que o dado não diz, e a fonte entra em "Fontes"
   com o órgão, a referência e a licença.
   - **MapBiomas Alerta** (API GraphQL, precisa de conta: `ConsultaCar__AlertaEmail` e `ConsultaCar__AlertaSenha`):
     alertas pelo código do CAR, com código, detecção, publicação, área dentro e inteira, classe e bioma, antes e
     depois do marco. A linha **"Desmatamento depois de 31/07/2019"** junta PRODES e alertas (área sem contar duas
     vezes, no banco) e diz a área de cada fonte; com uma fonte fora, diz qual não foi possível consultar.
   - **Processos minerários (ANM, SIGMINE)**: base carregada no banco por UF (`base_mineracao_processo`, `base_carga`;
     carga semanal no Render, passo a passo em `pipeline/LEIA-ME.md`). Por processo: número/ano, substância, fase,
     titular (só empresa ou órgão; nome de pessoa física não é gravado), uso, área sobreposta e %. A área de todos
     juntos é a união (não a soma). Base nunca carregada: a fonte não aparece; carregada sem a UF: "não foi possível".
   - **O que o CAR declara** (consulta pública do CAR, sem cadastro): camadas temáticas (APP, reserva legal proposta,
     averbada ou aprovada, vegetação nativa, uso consolidado, pousio, uso restrito, servidão) num pedido WFS só, mais a
     data de inscrição e da última retificação. Área líquida, situação da reserva legal, mínima pelo art. 12 (20%, ou 35%
     e 80% na Amazônia Legal), saldo, a recompor, regeneração (como no demonstrativo do SICAR) e o mapa com legenda.
   - **INCRA (SIGEF)**: parcelas certificadas que cobrem parte do imóvel (pelo menos 2% e 0,5 ha): "Possui" ou
     "Não possui no SIGEF", pelo WFS do GeoPortal do INCRA (`geoportal.incra.gov.br`, camada `geonode:sigef_geo`, o
     Brasil numa camada só). Só se pedem o código, a data e a situação da parcela; nome do imóvel, matrícula e detentor
     não. O acervo fundiário antigo (`acervofundiario.incra.gov.br`), que tinha também o SNCI (certificação de antes de
     2013), saiu do ar e o SNCI não tem outra consulta pública: a consulta guarda que o SNCI não foi consultado
     (`consulta_car.certificacao_snci`, migration 0069) e o relatório diz isso, em vez de "não possui". Consultas
     anteriores, que consultaram o SNCI, continuam como estavam.
   - **Uso e cobertura do solo, pastagem (MapBiomas) e relevo (Copernicus DEM GLO-30)**: pelo serviço de recortes
     (Python, rasterio, sem banco; a web não processa imagem). O relevo lê o DEM público da AWS; o uso do solo, uma
     cópia pública em COG do mapa nacional do MapBiomas (Coleção 10, 2024, no Source Cooperative), já que o download
     oficial está suspenso; a pastagem, COGs exportados do Earth Engine (`pipeline/exportar_mapbiomas.py`). Uso do solo por classe (ha, tarefas, %), a classe
     que predomina e a comparação com a reserva legal; pastagem (área, idade média e da metade da área, faixas até
     "31 anos ou mais", vigor baixo/médio/alto quando o mapa do vigor está configurado; sem ele, a idade sai e o relatório
     avisa que o vigor não está disponível nesta consulta); relevo (altitude mínima, máxima e média, declividade média e as classes
     da Embrapa, com mapa). Sem o serviço configurado, as três seções dizem que não foi possível consultar.
   As camadas ficam em `consulta_car_camada` (recortadas pelo imóvel por gatilho, sem UPDATE nem DELETE). Consulta feita
   antes da 0061 avisa que "Consultar de novo" traz as fontes novas. **Rede:** `plataforma.alerta.mapbiomas.org`,
   `consulta.car.gov.br`, `geoportal.incra.gov.br`, `copernicus-dem-30m.s3.amazonaws.com` (no serviço de recortes) e
   `dadosabertos.anm.gov.br` (na carga).

## O que ainda falta no checklist do MVP

- Ligar o cron `pasto-job-satelite` no Render com a `ConnectionStrings__PastoSatelite` (a mesma do app). A primeira
  rodada lê o histórico desde 2018 de todas as áreas; depois, só as cenas novas. Se o `rebrota-app` foi criado à mão,
  confira também `Processamento__JobLeFila=true` nele.
- Lista de retornos de campo na área técnica. A pergunta no cartão ("Isso bate com o que você vê nesse
  pasto?", um toque grava; comentário e foto opcionais, a foto guardada no banco em `retorno_foto`) e o
  histórico no detalhe da área já existem.
- Publicação e acesso do Cássio.
