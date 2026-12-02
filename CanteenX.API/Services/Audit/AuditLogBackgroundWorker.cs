using System.Text;
using System.Text.Json;
using CanteenX.API.Model;

namespace CanteenX.API.Services.Audit
{
    public sealed class AuditLogBackgroundWorker : BackgroundService
    {
        private readonly AuditLogQueue _queue;
        private readonly string _logsDirectory;
        private readonly ILogger<AuditLogBackgroundWorker> _logger;

        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public AuditLogBackgroundWorker(
            AuditLogQueue queue,
            IWebHostEnvironment env,
            ILogger<AuditLogBackgroundWorker> logger)
        {
            _queue = queue;
            _logger = logger;
            _logsDirectory = Path.Combine(env.ContentRootPath, "App_Data", "AuditLogs");
            Directory.CreateDirectory(_logsDirectory);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var reader = _queue.Reader;
            var batch = new List<AdminAuditLog>(100);

            while (await reader.WaitToReadAsync(stoppingToken))
            {
                batch.Clear();
                while (batch.Count < 100 && reader.TryRead(out var item))
                {
                    batch.Add(item);
                }

                if (batch.Count == 0) continue;

                try
                {
                    var groupsByDate = batch.GroupBy(x => x.CreatedAt.AddMinutes(330).ToString("yyyy-MM-dd"));

                    foreach (var group in groupsByDate)
                    {
                        var filePath = Path.Combine(_logsDirectory, $"audit-{group.Key}.ndjson");
                        var sb = new StringBuilder();

                        foreach (var entry in group)
                        {
                            sb.AppendLine(JsonSerializer.Serialize(entry, JsonOpts));
                        }

                        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
                        await using var fs = new FileStream(
                            filePath,
                            FileMode.Append,
                            FileAccess.Write,
                            FileShare.ReadWrite,
                            bufferSize: 4096,
                            useAsync: true);

                        await fs.WriteAsync(bytes, stoppingToken);
                        await fs.FlushAsync(stoppingToken);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to flush audit logs to file.");
                }
            }
        }
    }
}