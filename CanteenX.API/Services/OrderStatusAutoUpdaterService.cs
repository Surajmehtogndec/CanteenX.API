using CanteenX.API.Data;
using Microsoft.EntityFrameworkCore;

namespace CanteenX.API.Services
{
    public class OrderStatusAutoUpdaterService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OrderStatusAutoUpdaterService> _logger;

        // Placed -> Preparing delay (Demo ke waqt 15 seconds bhi kar sakte hain)
        private static readonly TimeSpan PreparingDelay = TimeSpan.FromMinutes(2);

        public OrderStatusAutoUpdaterService(
            IServiceScopeFactory scopeFactory,
            ILogger<OrderStatusAutoUpdaterService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await UpdateTrackingStagesAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error while auto-updating order_tracking stages.");
                }

                // Har 15 seconds mein check karega
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        private async Task UpdateTrackingStagesAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<CanteenxdbContext>();

            var nowUtc = DateTime.UtcNow;

            var activeTrackings = await context.OrderTrackings
                .Where(t => t.Order.IsActive
                    && (t.CurrentStage == "Order Placed" || t.CurrentStage == "Preparing"))
                .ToListAsync(cancellationToken);

            if (!activeTrackings.Any())
                return;

            bool hasChanges = false;

            foreach (var tracking in activeTrackings)
            {
                // 1. EstimatedReadyAt (15 min) poora hone par -> Ready
                if (nowUtc >= tracking.EstimatedReadyAt)
                {
                    tracking.CurrentStage = "Ready";
                    tracking.PreparingAt ??= tracking.PlacedAt.Add(PreparingDelay);
                    tracking.ReadyAt = nowUtc;
                    tracking.UpdatedAt = nowUtc;
                    hasChanges = true;
                }
                // 2. 2 min poore hone par -> Preparing
                else if (tracking.CurrentStage == "Order Placed"
                         && nowUtc >= tracking.PlacedAt.Add(PreparingDelay))
                {
                    tracking.CurrentStage = "Preparing";
                    tracking.PreparingAt = nowUtc;
                    tracking.UpdatedAt = nowUtc;
                    hasChanges = true;
                }
            }

            if (hasChanges)
            {
                await context.SaveChangesAsync(cancellationToken);
            }
        }
    }
}