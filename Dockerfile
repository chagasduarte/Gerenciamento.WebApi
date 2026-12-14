FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Contabilidade.sln ./
COPY src/Contabilidade.Domain/*.csproj src/Contabilidade.Domain/
COPY src/Contabilidade.Application/*.csproj src/Contabilidade.Application/
COPY src/Contabilidade.Infrastructure/*.csproj src/Contabilidade.Infrastructure/
COPY src/Contabilidade.Api/*.csproj src/Contabilidade.Api/
RUN dotnet restore
COPY src ./src
RUN dotnet publish src/Contabilidade.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir /data && chown $APP_UID /data
VOLUME /data
ENV ASPNETCORE_URLS=http://+:8080 \
    ConnectionStrings__Default="Data Source=/data/contabilidade.db"
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Contabilidade.Api.dll"]
