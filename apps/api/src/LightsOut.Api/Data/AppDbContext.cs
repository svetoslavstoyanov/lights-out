using LightsOut.Api.Accounts;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Data;

/// <summary>The database. Identity calls the accounts <c>Users</c>.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<Account, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Account>(account =>
        {
            account.ToTable("Accounts");
            account.Property(one => one.UserName).IsRequired().HasMaxLength(20);
            account.Property(one => one.NormalizedUserName).IsRequired().HasMaxLength(20);
            account.Property(one => one.Email).IsRequired().HasMaxLength(254);
            account.Property(one => one.NormalizedEmail).IsRequired();
            account.Property(one => one.PasswordHash).IsRequired();
            // Identity checks this too, but two sign-ups at the same moment would both pass.
            account.HasIndex(one => one.NormalizedEmail).IsUnique();
        });
    }
}
