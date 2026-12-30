# يبني الواجهة والخلفية في حاوية واحدة. يستخدمه Vercel، ولا يلزم للتشغيل على جهازك
FROM node:24-slim AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY api/Housing.Api/Housing.Api.csproj api/Housing.Api/
RUN dotnet restore api/Housing.Api
COPY api/Housing.Api/ api/Housing.Api/
COPY --from=web /src/api/Housing.Api/wwwroot api/Housing.Api/wwwroot
RUN dotnet publish api/Housing.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
# Staging لأن الدخول تجريبي، والخلفية ترفض Production معه
ENV ASPNETCORE_ENVIRONMENT=Staging \
    Auth__Mode=Demo \
    ASPNETCORE_HTTP_PORTS=80 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
EXPOSE 80
ENTRYPOINT ["dotnet", "Housing.Api.dll"]
