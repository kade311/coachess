FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Coachess.sln ./
COPY src/Coachess.Model/Coachess.Model.csproj src/Coachess.Model/
COPY src/Coachess.Services/Coachess.Services.csproj src/Coachess.Services/
COPY src/Coachess.Worker/Coachess.Worker.csproj src/Coachess.Worker/
RUN dotnet restore src/Coachess.Worker/Coachess.Worker.csproj
COPY src/ src/
RUN dotnet publish src/Coachess.Worker/Coachess.Worker.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
RUN apt-get update && apt-get install -y --no-install-recommends stockfish && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Coachess.Worker.dll"]
