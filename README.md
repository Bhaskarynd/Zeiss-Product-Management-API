# ZEISS Product Management API

An ASP.NET Core 8 API for creating products, editing their details and tracking available stock. EF Core stores products in SQL Server. Every API instance that shares the database uses the same six-digit ID sequence.

## Run locally

Use the .NET 8 SDK, EF Core 8 tools and SQL Server. Run the commands below from the folder containing `Zeiss.ProductManagement.sln`.

### 1. Restore the solution

```powershell
dotnet restore
dotnet build
```

If you need the EF Core CLI, install the version used by the project.

```powershell
dotnet tool install --global dotnet-ef --version 8.0.34
```

### 2. Choose a development database

The default connection uses SQL Server LocalDB on Windows. If you use a different SQL Server, override `ConnectionStrings__DefaultConnection` in the shell where you run the migration and the API. For example, with Windows authentication and a local SQL Server instance, use the following PowerShell setting.

```powershell
$env:ConnectionStrings__DefaultConnection = 'Server=localhost;Database=ZeissProductManagementDb;Trusted_Connection=True;TrustServerCertificate=True'
```

On macOS or Linux, use a reachable SQL Server and set the same environment variable with `export`. Supply the connection string through your local environment or secret manager. Keep credentials out of source control.

### 3. Apply the existing migration and start the API

The repository already includes `InitialCreate`. Apply it to the development database. The login needs permission to create the database if it does not exist.

```powershell
dotnet ef database update --project ProductManagement.Infrastructure --startup-project ProductManagement.API --context ApplicationDbContext
dotnet run --project ProductManagement.API --launch-profile http
```

Open [Swagger](http://localhost:5297/swagger). The HTTP profile listens on port 5297. The HTTPS profile uses port 7003 for HTTPS.

## Try the API

Open [ProductManagement.API.http](ProductManagement.API/ProductManagement.API.http) in a client that supports named requests and response variables, such as Visual Studio. Run the requests in order. Confirm that the first POST returns 201 before continuing. The sample generates a fresh product number and uses the returned ID in all later requests.

The sample starts with 100 units, removes 10, edits the name and adds 20. Check that the final GET returns the new name and 110 units before running DELETE.

| Method | Route | Successful response |
| --- | --- | --- |
| POST | `/api/products` | 201 with the new product and its location |
| GET | `/api/products` | 200 with products and their available stock |
| GET | `/api/products/{id}` | 200 with the product |
| PUT | `/api/products/{id}` | 200 with updated details and current stock |
| DELETE | `/api/products/{id}` | 204 with no body |
| PUT | `/api/products/decrement-stock/{id}/{quantity}` | 200 after removing units |
| PUT | `/api/products/add-to-stock/{id}/{quantity}` | 200 after adding units |

### Stock and product details

Set `stockAvailable` when creating a product. After creation only the two stock routes change inventory. An ordinary product PUT ignores any old `stockAvailable` value and leaves stock out of its database update. EF uses `RowVersion` to detect a change between loading and saving the row during the request.

Both stock routes use a single conditional SQL update. A nonpositive quantity returns 400, a missing product returns 404, and insufficient stock or an addition above the integer limit returns 409. A unique database index protects `ProductNumber` when requests arrive together. Duplicates return 409.

### Six-digit IDs

SQL Server allocates IDs from `dbo.ProductIdSequence` between 100000 and 999999 without cycling. The range allows at most 900,000 allocations. Failed inserts can consume values and deleting products does not release IDs. The API logs warnings at intervals of 100 in the last 1,000 allocations. After exhaustion, new product requests with a unique number return HTTP 503 with a problem description. Existing products remain accessible. Plan additional capacity before exhaustion and avoid restarting the sequence over previously issued IDs.

## Tests

```powershell
dotnet test
```

The default suite runs xUnit service tests and HTTP tests against isolated in-memory SQLite databases. The HTTP tests replace SQL Server's ID sequence and row version. Four SQL Server tests report as skipped when `PRODUCT_TEST_SQLSERVER` is unset.

### SQL Server integration tests

Use a dedicated SQL Server test instance. The test login needs permission to create and drop temporary databases. Each test creates a unique `ProductTests_` database, applies the committed migration, runs two API hosts against it and removes the database in a cleanup block. The tests exercise parallel ID allocation, simultaneous duplicate product numbers, competing stock decrements and exhaustion at 999999.

For example, in PowerShell with a disposable LocalDB test instance, run the following commands.

```powershell
$env:PRODUCT_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=True;TrustServerCertificate=True'
dotnet test --filter FullyQualifiedName~SqlServerConcurrencyTests
Remove-Item Env:PRODUCT_TEST_SQLSERVER
```

## Solution structure

| Project | Responsibility |
| --- | --- |
| `ProductManagement.Domain` | Product entity |
| `ProductManagement.Application` | Request and response models, interfaces, services and business rules |
| `ProductManagement.Infrastructure` | EF Core, repositories, ID generation and migrations |
| `ProductManagement.API` | Controllers, middleware, dependency injection and Swagger |
| `ProductManagement.Tests` | Service, HTTP and SQL Server integration tests |
