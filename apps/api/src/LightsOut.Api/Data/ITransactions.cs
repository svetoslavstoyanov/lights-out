namespace LightsOut.Api.Data;

/// <summary>Lets a service do all its work with the database or none of it, without the database context.</summary>
public interface ITransactions
{
    /// <summary>
    /// Starts a transaction for every repository and the security records of the same request. Locks are
    /// held until it ends, so it must not wait for something slow, such as the hash of a password.
    /// </summary>
    Task<ITransaction> BeginAsync(CancellationToken cancel = default);
}

/// <summary>Without a commit, its end undoes everything.</summary>
public interface ITransaction : IAsyncDisposable
{
    /// <summary>Saves what the repositories have added or changed, and keeps all of it.</summary>
    Task CommitAsync(CancellationToken cancel = default);

    /// <summary>Undoes everything now, for work that must not wait for its locks.</summary>
    Task RollbackAsync();
}
