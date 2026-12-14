# Contabilidade API (.NET 10)

Camadas: `Domain` ← `Application` ← `Infrastructure` ← `Api`.

## Configuração
```
cd src/Contabilidade.Api
dotnet user-secrets set "OAuth:Google:ClientId" "<id>"
dotnet user-secrets set "OAuth:Google:ClientSecret" "<secret>"
dotnet run   # http://localhost:5121
```
No Google Cloud Console, registre o redirect URI: `http://localhost:5173/api/auth/callback/google`
(o front faz proxy de `/api` para a API, mantendo o cookie na mesma origem).

## Deploy (servidor próprio)
Veja `deploy/`. O CI publica as imagens no GHCR; o Watchtower no servidor as atualiza a cada 2 min.
O Google exige redirect URI HTTPS com domínio (não aceita IP): use um domínio/hostname apontando
para o servidor e registre `https://<SITE_ADDRESS>/api/auth/callback/google`.
