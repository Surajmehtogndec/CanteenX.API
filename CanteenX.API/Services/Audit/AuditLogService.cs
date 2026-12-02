using CanteenX.API.Model;

namespace CanteenX.API.Services.Audit
{
    public class AuditLogService : IAuditLogService
    {
        private readonly AuditLogQueue _queue;
        // Har restart par hamesha increasing ID generate hogi
        private static long _lastTicks = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public AuditLogService(AuditLogQueue queue)
        {
            _queue = queue;
        }

        private static int NextMonotonicId()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long prev, next;
            do
            {
                prev = Interlocked.Read(ref _lastTicks);
                next = Math.Max(now, prev + 1);
            } while (Interlocked.CompareExchange(ref _lastTicks, next, prev) != prev);

            // Safe positive 32-bit int (wraps cleanly after ~24 days of continuous uptime)
            return (int)(next % int.MaxValue);
        }

        public Task LogAsync(
            string userId,
            string userName,
            string userRole,
            string actionType,
            string entityName,
            string? targetId,
            string details,
            CancellationToken cancellationToken = default)
        {
            var normalizedRole = string.Equals(userRole, "CanteenStaff", StringComparison.OrdinalIgnoreCase)
                ? "CanteenOwner"
                : (string.IsNullOrWhiteSpace(userRole) ? "Student" : userRole.Trim());

            var log = new AdminAuditLog
            {
                AuditLogId = NextMonotonicId(),
                AdminUserId = string.IsNullOrWhiteSpace(userId) ? "system" : userId,
                AdminName = string.IsNullOrWhiteSpace(userName) ? "Unknown User" : userName,
                UserRole = normalizedRole,
                ActionType = actionType,
                EntityName = entityName,
                TargetId = targetId,
                Details = details,
                CreatedAt = DateTime.UtcNow
            };

            _queue.Enqueue(log);
            return Task.CompletedTask;
        }
    }
}