# Stage 1: build (big image with the .NET SDK)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/PostTxHub.Api/PostTxHub.Api.csproj -c Release -o /app/publish

# Stage 2: run (small image, can only run ASP.NET apps)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PostTxHub.Api.dll"]