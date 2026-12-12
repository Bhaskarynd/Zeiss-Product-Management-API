using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ProductManagement.Application.Interfaces;
using ProductManagement.Infrastructure.Data;

namespace ProductManagement.Infrastructure.IDGeneration;

public sealed class SqlServerProductIdGenerator : IProductIdGenerator
{
    private readonly ApplicationDbContext _dbContext;

    public SqlServerProductIdGenerator(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<int> GenerateAsync(
        CancellationToken cancellationToken = default)
    {
        // SQL Server atomically allocates the next sequence value.
        // All API instances connected to this database share the same sequence.
        var connection = _dbContext.Database.GetDbConnection();
        var shouldClose = connection.State != ConnectionState.Open;

        if (shouldClose)
            await connection.OpenAsync(cancellationToken);

        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT NEXT VALUE FOR dbo.ProductIdSequence;";

            var transaction = _dbContext.Database.CurrentTransaction;
            if (transaction is not null)
                command.Transaction = transaction.GetDbTransaction();

            var result = await command.ExecuteScalarAsync(cancellationToken);
            return Convert.ToInt32(result);
        }
        finally
        {
            if (shouldClose)
                await connection.CloseAsync();
        }
    }
}
