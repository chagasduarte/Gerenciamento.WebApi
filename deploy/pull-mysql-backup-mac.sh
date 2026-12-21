#!/bin/bash
# Puxa os backups do MySQL do servidor para este Mac (cópia fora do servidor).
# A chave SSH usada só consegue receber um tar de ~/backups/mysql (comando forçado + "restrict" no authorized_keys do servidor).
# Guarda os arquivos sem sobrescrever, valida cada um (gzip + "Dump completed") e avisa por notificação se falhar
# ou se o servidor parou de gerar backups. Locais: diários 90 dias; semanais para sempre (são minúsculos).
# Instalação: ver deploy/README ou o LaunchAgent br.com.chagasduarte.contabilidade-mysql-backup.
set -euo pipefail
umask 077

HOST="${LORIEN_HOST:-ssh.lorien.app.br}"
SSH_USER="${LORIEN_USER:-chagas}"
KEY="${LORIEN_BACKUP_KEY:-$HOME/.ssh/lorien_mysql_backup}"
CLOUDFLARED="${CLOUDFLARED:-/usr/local/bin/cloudflared}"
DEST="${BACKUP_DEST:-$HOME/Backups/contabilidade-mysql}"
KEEP_DAILY_DAYS=90
MAX_SERVER_AGE_DAYS=2

now() { date '+%Y-%m-%dT%H:%M:%S%z'; }
notify() { /usr/bin/osascript -e "display notification \"$1\" with title \"Backup MySQL (Contabilidade)\"" >/dev/null 2>&1 || true; }
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
trap 'echo "$(now) FALHOU (linha $LINENO)" >&2; notify "FALHOU ao copiar o backup do servidor. Veja ~/Library/Logs/contabilidade-mysql-backup.log"' ERR

mkdir -p "$DEST/diario" "$DEST/semanal"

/usr/bin/ssh -T -F /dev/null -i "$KEY" -o IdentitiesOnly=yes -o BatchMode=yes -o ConnectTimeout=30 \
  -o ServerAliveInterval=15 -o ServerAliveCountMax=4 \
  -o ProxyCommand="$CLOUDFLARED access ssh --hostname $HOST" -l "$SSH_USER" "$HOST" backup \
  | /usr/bin/bsdtar -xf - -C "$stage"

# Valida o que chegou: íntegro e completo.
total=0
for f in "$stage"/diario/*.sql.gz "$stage"/semanal/*.sql.gz; do
  [ -e "$f" ] || continue
  /usr/bin/gzip -t "$f"
  [[ "$(/usr/bin/gzip -dc "$f" | /usr/bin/tail -n 3)" == *"Dump completed"* ]]
  total=$((total + 1))
done
[ "$total" -ge 1 ]

# Guarda sem sobrescrever o que já existe.
novos=0
for sub in diario semanal; do
  for f in "$stage/$sub"/*.sql.gz; do
    [ -e "$f" ] || continue
    b="$(basename "$f")"
    if [ ! -e "$DEST/$sub/$b" ]; then cp -p "$f" "$DEST/$sub/$b"; novos=$((novos + 1)); fi
  done
done
find "$DEST/diario" -name '*.sql.gz' -mtime +"$KEEP_DAILY_DAYS" -delete

# O servidor está gerando backups? (o arquivo mais recente do diário não pode estar velho)
newest="$(ls -t "$stage"/diario/*.sql.gz | head -1)"
if [ -n "$(find "$newest" -mtime +"$MAX_SERVER_AGE_DAYS")" ]; then
  echo "$(now) ALERTA: o backup mais recente do servidor tem mais de $MAX_SERVER_AGE_DAYS dias ($(basename "$newest"))" >&2
  notify "O servidor parou de gerar backups do MySQL (o mais recente tem mais de $MAX_SERVER_AGE_DAYS dias)."
fi

echo "$(now) ok: $novos novo(s); local: $(ls "$DEST/diario" | wc -l | tr -d ' ') diario(s), $(ls "$DEST/semanal" | wc -l | tr -d ' ') semanal(is); mais recente: $(basename "$newest")"
