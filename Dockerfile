FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/ src/
RUN dotnet publish src/FinanceCoach -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir /data /backups && chown $APP_UID /data /backups
ENV DataFolder=/data Backups__Folder=/backups
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FinanceCoach.dll"]
