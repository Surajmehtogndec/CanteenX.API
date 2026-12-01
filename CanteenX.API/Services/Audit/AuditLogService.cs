using CanteenX.API.Model;

namespace CanteenX.API.Services.Audit
{
    public class AuditLogService : IAuditLogService
    {
        private readonly AuditLogQueue _queue;

        public AuditLogService(AuditLogQueue queue)
        {
            _queue = queue;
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
                AdminUserId = string.IsNullOrWhiteSpace(userId) ? "system" : userId,
                AdminName = string.IsNullOrWhiteSpace(userName) ? "Unknown User" : userName,
                UserRole = normalizedRole,
                ActionType = actionType,
                EntityName = entityName,
                TargetId = targetId,
                Details = details,
                CreatedAt = DateTime.UtcNow
            };

            // Instant in-memory push (no DB wait on user request)
            _queue.Enqueue(log);
            return Task.CompletedTask;
        }
    }
}