using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using ProductManagement.Application.Exceptions;
using ProductManagement.Application.Interfaces;
using ProductManagement.Infrastructure.Data;

namespace ProductManagement.Infrastructure.IDGeneration;

public sealed class SqlServerProductIdGenerator : IProductIdGenerator
{
    private const int SequenceLimitReached = 11728;
    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<SqlServerProductIdGenerator> _logger;

    public SqlServerProductIdGenerator(
        ApplicationDbContext dbContext,
        ILogger<SqlServerProductIdGenerator> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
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

            var id = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
            var remaining = 999_999 - id;
            if (remaining <= 1_000 && remaining % 100 == 0)
                _logger.LogWarning("At most {Remaining} six-digit product IDs remain.", remaining);

            return id;
        }
        catch (SqlException ex) when (ex.Number == SequenceLimitReached)
        {
            throw new ProductIdExhaustedException(ex);
        }
        finally
        {
            if (shouldClose)
                await connection.CloseAsync();
        }
    }
}
