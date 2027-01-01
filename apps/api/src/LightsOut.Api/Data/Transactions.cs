using Microsoft.EntityFrameworkCore.Storage;

namespace LightsOut.Api.Data;

public sealed class Transactions(AppDbContext database) : ITransactions
{
    public async Task<ITransaction> BeginAsync() =>
        new Transaction(database, await database.Database.BeginTransactionAsync());

    private sealed class Transaction(AppDbContext database, IDbContextTransaction transaction) : ITransaction
    {
        public async Task CommitAsync()
        {
            await database.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
