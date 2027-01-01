using LightsOut.Api.Accounts;
using LightsOut.Api.Common.Security;
using LightsOut.Api.Features.Sessions.Entities;
using LightsOut.Api.Sessions;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Data;

/// <summary>The database. Identity calls the accounts <c>Users</c>.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityUserContext<Account, Guid>(options)
{
    public DbSet<ReservedName> ReservedNames => Set<ReservedName>();

    public DbSet<DeletedAccount> DeletedAccounts => Set<DeletedAccount>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<EmailLink> EmailLinks => Set<EmailLink>();

    public DbSet<LoginAttempts> LoginAttempts => Set<LoginAttempts>();

    public DbSet<SecurityRecord> SecurityRecords => Set<SecurityRecord>();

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
            // SignUps looks for the address first, with a lock. This holds even for code without the lock.
            account.HasIndex(one => one.NormalizedEmail).IsUnique();
        });
        builder.Entity<ReservedName>(name =>
        {
            name.HasKey(one => one.AccountId);
            name.Property(one => one.NormalizedName).HasMaxLength(20);
            name.HasIndex(one => one.NormalizedName).IsUnique();
            name.HasOne<Account>().WithOne().HasForeignKey<ReservedName>(one => one.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        // No foreign key, because the account does not exist.
        builder.Entity<DeletedAccount>().HasKey(one => one.AccountId);
        builder.Entity<Session>(session =>
        {
            session.HasKey(one => one.KeyHash);
            session.HasOne<Account>().WithMany().HasForeignKey(one => one.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<EmailLink>(link =>
        {
            link.Property(one => one.Purpose).HasConversion<CamelCaseName<EmailLinkPurpose>>();
            link.HasIndex(one => one.TokenHash).IsUnique();
            link.HasOne<Account>().WithMany().HasForeignKey(one => one.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<LoginAttempts>().HasKey(one => one.EmailHash);
        builder.Entity<SecurityRecord>(record =>
        {
            record.Property(one => one.Type).HasConversion<CamelCaseName<SecurityRecordType>>();
            // For the cleanup, because this table can grow large.
            record.HasIndex(one => one.At);
            record.HasOne<Account>().WithMany().HasForeignKey(one => one.AccountId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}
