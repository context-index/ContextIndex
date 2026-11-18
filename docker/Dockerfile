FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/ContextIndex.Web/ContextIndex.Web.csproj -c Release -o /out \
 && dotnet publish src/ContextIndex.Cli/ContextIndex.Cli.csproj -c Release -o /cli
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /out .
COPY --from=build /cli /app/cli/
ENV DataDirectory=/app/data
ENV Urls=http://0.0.0.0:8080
EXPOSE 8080
ENTRYPOINT ["dotnet","ContextIndex.Web.dll"]
