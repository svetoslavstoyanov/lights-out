using Microsoft.EntityFrameworkCore.Storage;

namespace LightsOut.Api.Data;

public sealed class Transactions(AppDbContext database) : ITransactions
{
    public async Task<ITransaction> BeginAsync(CancellationToken cancel = default) =>
        new Transaction(database, await database.Database.BeginTransactionAsync(cancel));

    private sealed class Transaction(AppDbContext database, IDbContextTransaction transaction) : ITransaction
    {
        public async Task CommitAsync(CancellationToken cancel = default)
        {
            await database.SaveChangesAsync(cancel);
            await transaction.CommitAsync(cancel);
        }

        public Task RollbackAsync() => transaction.RollbackAsync();

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
