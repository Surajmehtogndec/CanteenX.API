using CanteenX.API.Data;
using CanteenX.API.Model;

namespace CanteenX.API.Services.Audit
{
    public sealed class AuditLogBackgroundWorker : BackgroundService
    {
        private readonly AuditLogQueue _queue;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AuditLogBackgroundWorker> _logger;

        public AuditLogBackgroundWorker(
            AuditLogQueue queue,
            IServiceScopeFactory scopeFactory,
            ILogger<AuditLogBackgroundWorker> logger)
        {
            _queue = queue;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var reader = _queue.Reader;
            var batch = new List<AdminAuditLog>(50);

            while (await reader.WaitToReadAsync(stoppingToken))
            {
                batch.Clear();

                // Jitne logs queue mein ready hain (max 50), ek batch mein utha lein
                while (batch.Count < 50 && reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                if (batch.Count == 0) continue;

                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<CanteenxdbContext>();

                    await db.AdminAuditLogs.AddRangeAsync(batch, stoppingToken);
                    await db.SaveChangesAsync(stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to write {Count} audit log(s) in background.", batch.Count);
                }
            }
        }
    }
}