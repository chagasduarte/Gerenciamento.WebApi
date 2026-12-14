# Contabilidade API (.NET 10)

Camadas: `Domain` ← `Application` ← `Infrastructure` ← `Api`.

## Configuração
```
cd src/Contabilidade.Api
dotnet user-secrets set "OAuth:GitHub:ClientId" "<id>"
dotnet user-secrets set "OAuth:GitHub:ClientSecret" "<secret>"
dotnet run   # http://localhost:5121
```
Em GitHub → Settings → Developer settings → OAuth Apps, crie um app com o callback: `http://localhost:5173/api/auth/callback/github`
(o front faz proxy de `/api` para a API, mantendo o cookie na mesma origem).

## Deploy (servidor próprio)
Veja `deploy/`. O CI publica as imagens no GHCR; o Watchtower do servidor (`--label-enable`) as atualiza.
Crie um OAuth App no GitHub com callback `<SITE_URL>/api/auth/callback/github`
(ex.: `http://192.168.0.4:8080/api/auth/callback/github`; o GitHub aceita http e IP).
