using CanteenX.API.Data;
using CanteenX.API.Services.Audit;
using CanteenX.API.Services.Push;
using Microsoft.EntityFrameworkCore;

namespace CanteenX.API.Services
{
    public class OrderStatusAutoUpdaterService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OrderStatusAutoUpdaterService> _logger;

        // Placed -> Preparing delay (Demo ke waqt TimeSpan.FromSeconds(15) bhi kar sakte hain)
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
            var auditLog = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var webPush = scope.ServiceProvider.GetRequiredService<IWebPushNotificationService>();

            var nowUtc = DateTime.UtcNow;

            var activeTrackings = await context.OrderTrackings
                .Include(t => t.Order)
                .Include(t => t.CanteenOrder)
                    .ThenInclude(co => co.Canteen)
                .Where(t => t.Order.IsActive
                    && t.Order.PaymentStatus == "Paid"
                    && (t.CurrentStage == "Order Placed" || t.CurrentStage == "Preparing"))
                .ToListAsync(cancellationToken);

            if (!activeTrackings.Any())
                return;

            var transitions = new List<(
                string UserId,
                int OrderId,
                int CanteenOrderId,
                string CanteenName,
                string PreviousStage,
                string NewStage,
                string? PickupToken)>();

            foreach (var tracking in activeTrackings)
            {
                var canteenName = tracking.CanteenOrder?.Canteen?.CanteenName ?? "CanteenX";

                // 1. EstimatedReadyAt (15 min) poora hone par -> Ready
                if (nowUtc >= tracking.EstimatedReadyAt)
                {
                    var prev = tracking.CurrentStage;
                    tracking.CurrentStage = "Ready";
                    tracking.PreparingAt ??= tracking.PlacedAt.Add(PreparingDelay);
                    tracking.ReadyAt = nowUtc;
                    tracking.UpdatedAt = nowUtc;

                    if (tracking.CanteenOrder != null)
                        tracking.CanteenOrder.OrderStatus = "Ready";

                    transitions.Add((
                        tracking.Order.UserId,
                        tracking.OrderId,
                        tracking.CanteenOrderId,
                        canteenName,
                        prev,
                        "Ready",
                        tracking.PickupToken));
                }
                // 2. 2 min poore hone par -> Preparing
                else if (tracking.CurrentStage == "Order Placed"
                         && nowUtc >= tracking.PlacedAt.Add(PreparingDelay))
                {
                    tracking.CurrentStage = "Preparing";
                    tracking.PreparingAt = nowUtc;
                    tracking.UpdatedAt = nowUtc;

                    if (tracking.CanteenOrder != null)
                        tracking.CanteenOrder.OrderStatus = "Preparing";

                    transitions.Add((
                        tracking.Order.UserId,
                        tracking.OrderId,
                        tracking.CanteenOrderId,
                        canteenName,
                        "Order Placed",
                        "Preparing",
                        tracking.PickupToken));
                }
            }

            if (transitions.Count > 0)
            {
                await context.SaveChangesAsync(cancellationToken);

                foreach (var item in transitions)
                {
                    // 1. Non-blocking Audit Log
                    _ = auditLog.LogAsync(
                        "system-auto",
                        "Auto Kitchen Scheduler",
                        "CanteenOwner",
                        "OrderStageUpdate",
                        "CanteenOrder",
                        item.CanteenOrderId.ToString(),
                        $"Auto-progressed Order #{item.OrderId} (Sub-Order #{item.CanteenOrderId}) stage: '{item.PreviousStage}' -> '{item.NewStage}'.",
                        CancellationToken.None);

                    // 2. Background Web Push (Browser close ya logout ke baad bhi deliver hoga)
                    await webPush.SendOrderStagePushAsync(
                        item.UserId,
                        item.OrderId,
                        item.CanteenOrderId,
                        item.CanteenName,
                        item.NewStage,
                        item.PickupToken,
                        cancellationToken);
                }
            }
        }
    }
}