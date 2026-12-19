# OrderFlow

API do obsługi zamówień oparte na .NET 8, EF Core (SQL Server) i wzorcu Outbox.

## Wymagania

- .NET 8 SDK
- SQL Server (domyślnie lokalny `.\SQLEXPRESS` z connection stringiem w `appsettings.json`)
- Docker (opcjonalnie, do testów integracyjnych z Testcontainers)

## Konfiguracja

Plik `src/OrderFlow.Api/appsettings.json` jest lokalny i ignorowany przez git — w nowym klonie utwórz go na podstawie poniższych kluczy lub użyj zmiennych środowiskowych. Zawiera konfigurację deweloperską:

- `ConnectionStrings:OrdersDb` – baza `OrderFlow` na `.\SQLEXPRESS`
- `Jwt:Issuer`, `Jwt:Audience`, `Jwt:SigningKey` – walidacja tokenów JWT
- `Database:ApplyMigrationsOnStartup` – automatyczne migracje przy starcie (domyślnie `true`)

Na produkcji nadpisz co najmniej `Jwt:SigningKey` (min. 32 bajty) przez zmienną środowiskową `Jwt__SigningKey` lub user-secrets — wartość w `appsettings.json` jest wyłącznie placeholderem deweloperskim.

## Uruchomienie

```powershell
dotnet tool restore
dotnet run --project src/OrderFlow.Api
```

Migracje EF Core są aplikowane automatycznie przy starcie. Ręcznie:

```powershell
dotnet ef database update --project src/OrderFlow.Infrastructure --startup-project src/OrderFlow.Api
```

## Autoryzacja

Wszystkie endpointy `/api/orders` wymagają tokenu JWT Bearer:

- role: `Customer`, `OrderAdmin`
- claims: `email`, `role`

Klient (`Customer`) może tworzyć zamówienia tylko na swój e-mail oraz czytać/anulować tylko własne zamówienia. `OrderAdmin` ma dostęp do wszystkich oraz może rezerwować zamówienia (`POST /api/orders/{id}/reserve`). Rate limiting: 60 żądań/minutę na użytkownika.

## Testy

```powershell
dotnet test
```

Testy integracyjne używają Testcontainers i wymagają uruchomionego Dockera.
