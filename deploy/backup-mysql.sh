#!/usr/bin/env bash
# Backup do MySQL da Contabilidade: mysqldump consistente (sem travar a API), comprimido e validado.
# Mantém 14 dias de backups diários e 12 semanas de semanais (cópia de domingo).
# Instalação no servidor:  cp deploy/backup-mysql.sh ~/bin/ && chmod 700 ~/bin/backup-mysql.sh
#   crontab:  30 5 * * * /home/<usuario>/bin/backup-mysql.sh >> /home/<usuario>/.local/state/backup-mysql.log 2>&1
# Restaurar:  zcat ARQUIVO.sql.gz | docker exec -i gerenciamento-mysql sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" mysql -uroot contabilidade'
set -euo pipefail
umask 077

CONTAINER="${MYSQL_CONTAINER:-gerenciamento-mysql}"
DEST="${BACKUP_DIR:-$HOME/backups/mysql}"
DAILY="$DEST/diario"; WEEKLY="$DEST/semanal"
KEEP_DAILY_DAYS=14; KEEP_WEEKLY_DAYS=84

trap 'echo "$(date -Is) FALHOU (linha $LINENO)" >&2' ERR
mkdir -p "$DAILY" "$WEEKLY"

out="$DAILY/contabilidade-$(date +%F-%H%M).sql.gz"
tmp="$out.tmp"
trap 'rm -f "$tmp"' EXIT

# MYSQL_PWD evita a senha na linha de comando; --single-transaction dá um snapshot consistente (InnoDB).
docker exec "$CONTAINER" sh -c 'MYSQL_PWD="$MYSQL_ROOT_PASSWORD" exec mysqldump -uroot \
  --single-transaction --routines --triggers --no-tablespaces --default-character-set=utf8mb4 contabilidade' \
  | gzip -9 > "$tmp"

# Só vale se o arquivo estiver íntegro, completo e com as tabelas principais.
gzip -t "$tmp"
[ "$(zcat "$tmp" | grep -c 'CREATE TABLE `users`')" -ge 1 ]
[ "$(zcat "$tmp" | grep -c 'CREATE TABLE `transactions`')" -ge 1 ]
tail_line="$(zcat "$tmp" | tail -n 3)"
[[ "$tail_line" == *"Dump completed"* ]]
size="$(stat -c %s "$tmp")"
[ "$size" -gt 4000 ]

mv "$tmp" "$out"
[ "$(date +%u)" = 7 ] && cp "$out" "$WEEKLY/"

find "$DAILY" -name '*.sql.gz' -mtime +"$KEEP_DAILY_DAYS" -delete
find "$WEEKLY" -name '*.sql.gz' -mtime +"$KEEP_WEEKLY_DAYS" -delete
echo "$(date -Is) ok $(basename "$out") (${size} bytes; $(ls "$DAILY" | wc -l) diarios, $(ls "$WEEKLY" | wc -l) semanais)"
