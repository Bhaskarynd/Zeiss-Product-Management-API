# ZEISS Product Management API

A RESTful Product Management API built with ASP.NET Core 8, Entity Framework Core 8, and SQL Server using Clean Architecture.

## Features

- Product CRUD operations
- Six-digit distributed product ID generation using SQL Server Sequence
- Unique `ProductNumber` constraint
- Stock increment and decrement operations with atomic SQL updates
- Optimistic concurrency using SQL Server `RowVersion`
- EF Core Code First migrations
- Global exception handling (Problem Details)
- Unit tests using xUnit and Moq
- Swagger/OpenAPI documentation

## Solution structure

| Project | Responsibility |
|---|---|
| `ProductManagement.Domain` | Entities |
| `ProductManagement.Application` | DTOs, interfaces, services, business rules |
| `ProductManagement.Infrastructure` | EF Core, repositories, ID generator, migrations |
| `ProductManagement.API` | Controllers, middleware, composition root |
| `ProductManagement.Tests` | Unit tests |

## Prerequisites

- .NET 8 SDK
- SQL Server or LocalDB
- EF Core tools (`dotnet tool install --global dotnet-ef`)

## Setup

1. Clone the repository.
2. Update the connection string in `ProductManagement.API/appsettings.json`:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=YOUR_SERVER_NAME;Database=ZeissProductManagementDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
}
```

Common local values: `(localdb)\\MSSQLLocalDB`, `localhost`, `.\\SQLEXPRESS`.

3. Create and apply the EF Core migration:

```powershell
dotnet ef migrations add InitialCreate --project ProductManagement.Infrastructure --startup-project ProductManagement.API --context ApplicationDbContext
dotnet ef database update --project ProductManagement.Infrastructure --startup-project ProductManagement.API --context ApplicationDbContext
```

4. Run the API:

```powershell
dotnet run --project ProductManagement.API
```

5. Open Swagger at the URL shown in the console (typically `https://localhost:7xxx/swagger`).

## Run tests

```powershell
dotnet test
```

## API endpoints

| Method | URL |
|---|---|
| POST | `/api/products` |
| GET | `/api/products` |
| GET | `/api/products/{id}` |
| PUT | `/api/products/{id}` |
| DELETE | `/api/products/{id}` |
| PUT | `/api/products/decrement-stock/{id}/{quantity}` |
| PUT | `/api/products/add-to-stock/{id}/{quantity}` |

### Sample create body

```json
{
  "productNumber": "ZEISS-1001",
  "name": "Optical Lens",
  "description": "High precision optical lens",
  "price": 1500.00,
  "stockAvailable": 100,
  "category": "Optics"
}
```

## Design notes

- **Distributed IDs:** `dbo.ProductIdSequence` starts at `100000` and goes to `999999`. SQL Server allocates values atomically, so multiple API instances sharing the database do not get duplicate IDs.
- **Stock safety:** Decrement/add use conditional `ExecuteUpdate` so concurrent requests cannot drive stock below zero.
- **Uniqueness:** Application checks `ProductNumber`; the database unique index is the final guard against races.
