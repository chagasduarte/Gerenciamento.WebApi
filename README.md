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
