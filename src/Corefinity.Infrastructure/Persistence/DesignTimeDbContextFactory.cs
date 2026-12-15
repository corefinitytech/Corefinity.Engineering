using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Corefinity.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> to create migrations without starting the WPF host.
/// The connection string is a throwaway file; migrations do not depend on any real database.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<CorefinityDbContext>
{
    public CorefinityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CorefinityDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .Options;
        return new CorefinityDbContext(options);
    }
}
