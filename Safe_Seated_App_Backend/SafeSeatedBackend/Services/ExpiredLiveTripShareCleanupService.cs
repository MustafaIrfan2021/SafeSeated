using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;

namespace SafeSeatedBackend.Services;

public sealed class ExpiredLiveTripShareCleanupService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpiredLiveTripShareCleanupService> _logger;

    public ExpiredLiveTripShareCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpiredLiveTripShareCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<ILiveTripSharingService>();
                await service.CleanupExpiredSharesAsync(stoppingToken);
            }
            catch (DbException exception)
            {
                _logger.LogError(exception, "Could not clear expired live trip locations.");
            }
        }
    }
}
