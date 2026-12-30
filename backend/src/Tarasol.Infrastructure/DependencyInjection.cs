using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;
using Tarasol.Infrastructure.Security;
using Tarasol.Infrastructure.Services;
using Tarasol.Infrastructure.Storage;
using Tarasol.Infrastructure.Workers;

namespace Tarasol.Infrastructure;

public sealed class DapperReadDbConnection : IDapperReadDbConnection
{
    private readonly string _connectionString;

    public DapperReadDbConnection(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";
    }

    public async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        var result = await conn.QueryAsync<T>(new CommandDefinition(sql, param, commandType: CommandType.Text, cancellationToken: cancellationToken));
        return result.ToList();
    }

    public async Task<T?> QuerySingleOrDefaultAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        return await conn.QuerySingleOrDefaultAsync<T>(new CommandDefinition(sql, param, commandType: CommandType.Text, cancellationToken: cancellationToken));
    }

    public async Task<T> ExecuteScalarAsync<T>(string sql, object? param = null, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        var scalar = await conn.ExecuteScalarAsync<T>(new CommandDefinition(sql, param, commandType: CommandType.Text, cancellationToken: cancellationToken));
        return scalar!;
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.TryAddSingleton<IServerClock, SystemClockService>();
        services.TryAddSingleton<IPasswordHasher, Argon2PasswordHasher>();
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.TryAddSingleton<IJwtTokenService, JwtTokenService>();
        services.TryAddScoped<ICurrentUserService, SystemCurrentUserService>();
        services.TryAddSingleton<INotificationBroadcaster, NullNotificationBroadcaster>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<IAsyncQueryExecutor, EfAsyncQueryExecutor>();
        services.AddScoped<IDapperReadDbConnection, DapperReadDbConnection>();
        services.AddScoped<IEffectivePermissionResolver, EffectivePermissionResolver>();
        services.AddScoped<ICorrespondenceVisibilityFilter, CorrespondenceVisibilityFilter>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISequenceNumberGenerator, AtomicSequenceNumberGenerator>();
        services.AddScoped<IFiscalSequenceManager, FiscalSequenceManager>();
        services.AddScoped<IHijriClockService, HijriClockService>();
        services.AddScoped<IFileVaultService, EncryptedFileVaultService>();
        services.AddScoped<IStagingBatchService, StagingBatchService>();
        services.AddSingleton<IBarcodeGenerator, BarcodeGeneratorService>();
        services.AddScoped<DapperReportDataService>();
        services.AddScoped<IAuthorityBrandingService, Services.AuthorityBrandingService>();
        services.AddScoped<IForensicWatermarkService, ForensicWatermarkService>();
        services.AddScoped<ISignaturePkiService, SignaturePkiService>();
        services.AddScoped<ICorrespondenceCommunicationScopeService, Services.CorrespondenceCommunicationScopeService>();
        services.AddScoped<ICorrespondenceCustodyService, Services.CorrespondenceCustodyService>();
        services.AddScoped<IReportGenerator, ReportGeneratorService>();
        services.AddScoped<IOfficialDocumentPreviewService, OfficialDocumentPreviewService>();
        services.AddScoped<IBackupRunnerService, BackupRunnerService>();
        services.AddScoped<Services.IChangeRequestExecutor, Services.ChangeRequestExecutor>();

        services.AddSingleton<OutboxDispatcherWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcherWorker>());
        services.AddSingleton<SlaEscalationHostedService>();
        services.AddHostedService(sp => sp.GetRequiredService<SlaEscalationHostedService>());

        services.AddDbContext<TarasolDbContext>((sp, options) =>
        {
            var interceptor = sp.GetRequiredService<AuditSaveChangesInterceptor>();
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(TarasolDbContext).Assembly.FullName);
                sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                sql.EnableRetryOnFailure(maxRetryCount: 3);
            });
            options.AddInterceptors(interceptor);
        });

        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<TarasolDbContext>());
        services.AddScoped<TarasolDbSeeder>();
        services.AddScoped<DemoDataSeeder>();

        return services;
    }
}
