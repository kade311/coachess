FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Coachess.sln ./
COPY src/Coachess.Model/Coachess.Model.csproj src/Coachess.Model/
COPY src/Coachess.Services/Coachess.Services.csproj src/Coachess.Services/
COPY src/Coachess.API/Coachess.API.csproj src/Coachess.API/
RUN dotnet restore src/Coachess.API/Coachess.API.csproj
COPY src/ src/
RUN dotnet publish src/Coachess.API/Coachess.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Coachess.API.dll"]
