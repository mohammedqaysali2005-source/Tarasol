using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Tarasol.Infrastructure.Persistence;

public sealed class TarasolDbContextFactory : IDesignTimeDbContextFactory<TarasolDbContext>
{
    public TarasolDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<TarasolDbContext>();
        var connStr = Environment.GetEnvironmentVariable("TARASOL_CONNECTION_STRING")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";

        optionsBuilder.UseSqlServer(connStr, sql =>
        {
            sql.MigrationsAssembly(typeof(TarasolDbContext).Assembly.FullName);
            sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        });

        return new TarasolDbContext(optionsBuilder.Options);
    }
}
