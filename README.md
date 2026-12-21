# Contabilidade API (.NET 10)

Camadas: `Domain` ← `Application` ← `Infrastructure` ← `Api`.

## Configuração
O banco é MySQL 8.4. Para desenvolver, suba um local:
```
docker run -d --name contab-mysql -p 3306:3306 -e MYSQL_ROOT_PASSWORD=root \
  -e MYSQL_DATABASE=contabilidade -e MYSQL_USER=contabilidade -e MYSQL_PASSWORD=contabilidade mysql:8.4
```
(a connection string padrão do `appsettings.json` já aponta para ele; as migrações rodam na subida da API).
```
cd src/Contabilidade.Api
dotnet user-secrets set "OAuth:GitHub:ClientId" "<id>"
dotnet user-secrets set "OAuth:GitHub:ClientSecret" "<secret>"
dotnet user-secrets set "OAuth:Google:ClientId" "<id>"
dotnet user-secrets set "OAuth:Google:ClientSecret" "<secret>"
dotnet run   # http://localhost:5121
```
Em GitHub → Settings → Developer settings → OAuth Apps, crie um app com o callback: `http://localhost:5173/api/auth/callback/github`
Para o Google: Google Cloud Console → APIs e serviços → Credenciais → ID do cliente OAuth (Aplicativo da Web), com URI de redirecionamento `http://localhost:5173/api/auth/callback/google`.
(o front faz proxy de `/api` para a API, mantendo o cookie na mesma origem).

## Deploy (servidor próprio)
Veja `deploy/`. O CI publica as imagens no GHCR; o Watchtower do servidor (`--label-enable`) as atualiza.
Crie um OAuth App no GitHub com callback `<SITE_URL>/api/auth/callback/github`
(ex.: `http://192.168.0.4:8080/api/auth/callback/github`; o GitHub aceita http e IP).
Para o Google, adicione também o URI `<SITE_URL>/api/auth/callback/google` (o Google exige https ou localhost; IP de rede local com http não é aceito, então use um domínio https).

## Banco de dados
- Produção: serviço `mysql` no compose, volume `mysql_data`. Backup diário automático: `deploy/backup-mysql.sh` (cron 05:30 UTC; 14 diários + 12 semanais em `~/backups/mysql`, validado a cada execução). Restaurar: ver o cabeçalho do script.
- Testes: `dotnet test` usa SQLite em memória (rápido). Com `TEST_MYSQL="Server=localhost;Port=3306;User=root;Password=root"` a mesma suíte roda
  contra o MySQL real, um banco novo por teste, com as migrações reais (o CI roda os dois).
- Vindo do SQLite (versão antiga): `dotnet Contabilidade.Api.dll migrate-from-sqlite <banco.db> [--dry-run]` copia tudo para um MySQL vazio,
  em uma transação, e confere as contagens. `--dry-run` ensaia e desfaz.
- Chat do Ollama (opcional, produção): serviço `ollama-chat` do compose, ver `deploy/ollama-chat/`. Só escuta em `127.0.0.1:11435`; acesso por túnel:
  `ssh -N -L 11435:127.0.0.1:11435 <servidor>` e abrir `http://localhost:11435`. O nginx expõe apenas `/api/chat`, `/api/tags` e `/api/version`.
- Backup fora do servidor (Mac do dono): `deploy/pull-mysql-backup-mac.sh`, agendado por um LaunchAgent (10:00 e ao logar). Usa uma chave SSH dedicada cuja linha no
  `authorized_keys` do servidor tem `restrict` + comando forçado (`tar` de `~/backups/mysql`), então só consegue ler os backups. Valida cada arquivo e notifica se falhar.
