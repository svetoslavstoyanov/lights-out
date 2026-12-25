using Microsoft.EntityFrameworkCore;

namespace LightsOut.Api.Data;

/// <summary>The database. It has no tables of its own yet.</summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Circuit> Circuits => Set<Circuit>();
}
