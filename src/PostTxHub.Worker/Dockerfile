# Stage 1: build (big image with the .NET SDK)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/PostTxHub.Worker/PostTxHub.Worker.csproj -c Release -o /app/publish

# Stage 2: run (small image, plain .NET, no web server)
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PostTxHub.Worker.dll"]