using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuickBite.Order.EntityFrameworkCore;

namespace QuickBite.Order.Extensions;

/// <summary>
/// Extension methods for automatic EF Core database migration in QuickBite.Order.HttpApi.Host.
/// </summary>
public static class DatabaseMigrationExtensions
{
    /// <summary>
    /// Checks pending EF Core migrations and applies them at startup when Database:AutoMigrate is enabled.
    /// </summary>
    public static async Task AutoMigrateDatabaseAsync(
        this WebApplication app,
        CancellationToken cancellationToken = default)
    {
        var configuration = app.Services.GetRequiredService<IConfiguration>();
        var logger = app.Services.GetRequiredService<ILogger<WebApplication>>();

        var autoMigrate = configuration.GetValue<bool>("Database:AutoMigrate", true);
        if (!autoMigrate)
        {
            logger.LogInformation("[AutoMigration] Database auto-migration is disabled by configuration (Database:AutoMigrate = false).");
            return;
        }

        var maxRetries = Math.Max(1, configuration.GetValue<int>("Database:MaxRetryCount", 5));
        var retryDelaySeconds = Math.Max(1, configuration.GetValue<int>("Database:RetryDelaySeconds", 3));

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using var scope = app.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<OrderDbContext>();

                var pendingMigrations = (await dbContext.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
                if (pendingMigrations.Count == 0)
                {
                    logger.LogInformation("[AutoMigration] Order database schema is up to date.");
                    return;
                }

                logger.LogInformation(
                    "[AutoMigration] Applying {Count} pending Order migration(s): {Migrations}",
                    pendingMigrations.Count,
                    string.Join(", ", pendingMigrations));

                await dbContext.Database.MigrateAsync(cancellationToken);

                logger.LogInformation("[AutoMigration] Pending Order migrations applied successfully.");
                return;
            }
            catch (Exception ex) when (attempt < maxRetries && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "[AutoMigration] Attempt {Attempt}/{MaxRetries} failed while migrating Order database. Retrying in {Delay}s...",
                    attempt,
                    maxRetries,
                    retryDelaySeconds);

                await Task.Delay(TimeSpan.FromSeconds(retryDelaySeconds), cancellationToken);
            }
        }
    }
}
