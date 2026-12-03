FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build-env
WORKDIR /app

# Only the API gateway and the projects it references are needed for the image.
COPY ./OpenFTTH.APIGateway/*.csproj ./OpenFTTH.APIGateway/
COPY ./OpenFTTH.RouteNetwork.API/*.csproj ./OpenFTTH.RouteNetwork.API/
COPY ./OpenFTTH.RouteNetwork.Business/*.csproj ./OpenFTTH.RouteNetwork.Business/
COPY ./OpenFTTH.Schematic.API/*.csproj ./OpenFTTH.Schematic.API/
COPY ./OpenFTTH.Schematic.Business/*.csproj ./OpenFTTH.Schematic.Business/
COPY ./OpenFTTH.UtilityGraphService.API/*.csproj ./OpenFTTH.UtilityGraphService.API/
COPY ./OpenFTTH.UtilityGraphService.Business/*.csproj ./OpenFTTH.UtilityGraphService.Business/

RUN dotnet restore ./OpenFTTH.APIGateway/OpenFTTH.APIGateway.csproj

COPY . ./

WORKDIR /app/OpenFTTH.APIGateway

RUN dotnet publish -c Release -o out --no-restore

# Build runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build-env --chown=app:app /app/OpenFTTH.APIGateway/out .
USER app
ENTRYPOINT ["dotnet", "OpenFTTH.APIGateway.dll"]

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
