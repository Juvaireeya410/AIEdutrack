# Stage 1: Build & Publish ASP.NET Core 9.0 app
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj and restore dependencies first (better Docker layer caching)
COPY AIEdutrack/AIEdutrack.csproj AIEdutrack/
RUN dotnet restore AIEdutrack/AIEdutrack.csproj

# Copy the rest of the backend source
COPY AIEdutrack/ AIEdutrack/
WORKDIR /src/AIEdutrack
RUN dotnet publish AIEdutrack.csproj -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

# Ensure upload folder exists
RUN mkdir -p /app/App_Data/ClassroomUploads

# Render sets PORT dynamically; default to 8080 locally
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

ENTRYPOINT ["dotnet", "AIEdutrack.dll"]
