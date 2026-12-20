FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY EventGO.PaymentGate/EventGO.PaymentGate.csproj EventGO.PaymentGate/

RUN dotnet restore EventGO.PaymentGate/EventGO.PaymentGate.csproj

COPY EventGO.PaymentGate/ EventGO.PaymentGate/

RUN dotnet publish EventGO.PaymentGate/EventGO.PaymentGate.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8001
EXPOSE 8001

COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "EventGO.PaymentGate.dll"]
