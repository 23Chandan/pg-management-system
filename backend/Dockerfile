FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY PgManagement.Api.csproj ./
RUN dotnet restore PgManagement.Api.csproj

COPY . ./
RUN dotnet publish PgManagement.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./
RUN mkdir -p /app/App_Data/private-idproofs /app/dp-keys /app/wwwroot/uploads/upi-qr /app/wwwroot/uploads/payment-screenshots \
    && chown -R $APP_UID:$APP_UID /app/App_Data /app/dp-keys /app/wwwroot

USER $APP_UID

ENTRYPOINT ["dotnet", "PgManagement.Api.dll"]
