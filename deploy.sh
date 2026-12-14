#!/usr/bin/env bash
# Publica a API no servidor: compila a imagem aqui, envia por SSH e troca o container lá.
# O servidor (412 MB de RAM) não aguenta compilar: o dotnet publish passa de 30 min no swap.
#
# Uso: REBROTA_SERVIDOR=ubuntu@<ip-do-servidor> ./deploy.sh
# (ou um "export REBROTA_SERVIDOR=..." no ~/.bashrc). Precisa de Docker e de acesso SSH por chave ao servidor.
# Se a API nova não responder, a anterior fica guardada como rebrota-api:anterior (o script mostra como voltar).
set -euo pipefail

SERVIDOR="${REBROTA_SERVIDOR:?defina REBROTA_SERVIDOR, ex.: export REBROTA_SERVIDOR=ubuntu@<ip-do-servidor>}"
cd "$(dirname "$0")"

VERSAO="$(git rev-parse --short HEAD)"
if [[ -n "$(git status --porcelain)" ]]; then
  echo "Atenção: há mudanças não commitadas; elas também vão para o servidor."
  VERSAO="$VERSAO-alterado"
fi

echo "==> Compilando a imagem ($VERSAO)"
docker build --platform linux/amd64 --build-arg "VERSAO_SHA=$VERSAO" -t rebrota-api .

echo "==> Guardando a versão atual do servidor como rebrota-api:anterior"
ssh "$SERVIDOR" 'docker image inspect rebrota-api >/dev/null 2>&1 && docker tag rebrota-api rebrota-api:anterior || true'

echo "==> Enviando a imagem"
docker save rebrota-api | gzip | ssh "$SERVIDOR" 'gunzip | docker load'

echo "==> Trocando o container"
ssh "$SERVIDOR" bash -s <<'REMOTO'
set -euo pipefail
docker rm -f rebrota-api >/dev/null 2>&1 || true
docker run -d --name rebrota-api --restart unless-stopped -p 127.0.0.1:8080:8080 \
  --env-file ~/rebrota.env rebrota-api >/dev/null

# A subida aplica os scripts do banco; espera até 90 s pela API e pela conexão com o banco
for _ in $(seq 1 30); do
  if curl -fsS localhost:8080/saude/banco >/dev/null 2>&1; then
    echo "API no ar, versão $(curl -fsS localhost:8080/versao)"
    docker logs rebrota-api 2>&1 | grep -E "Script do banco aplicado" || true
    docker image prune -f >/dev/null
    exit 0
  fi
  sleep 3
done

echo "A API não respondeu em 90 s. Últimas linhas do log:"
docker logs rebrota-api --tail 40
echo
echo "Para voltar à versão anterior, no servidor:"
echo "  docker rm -f rebrota-api && docker run -d --name rebrota-api --restart unless-stopped \\"
echo "    -p 127.0.0.1:8080:8080 --env-file ~/rebrota.env rebrota-api:anterior"
exit 1
REMOTO
