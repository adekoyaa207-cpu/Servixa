FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Servixa/*.csproj ./Servixa/
RUN dotnet restore ./Servixa/Servixa.csproj

COPY Servixa/. ./Servixa/
WORKDIR /src/Servixa
RUN dotnet publish -c Release -o /app/out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/out .

ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Servixa.dll"]