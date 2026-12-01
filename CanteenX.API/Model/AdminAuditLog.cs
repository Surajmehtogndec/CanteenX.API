namespace CanteenX.API.Model
{
    public class AdminAuditLog
    {
        public int AuditLogId { get; set; }
        public string AdminUserId { get; set; } = string.Empty;
        public string AdminName { get; set; } = string.Empty;
        public string UserRole { get; set; } = "Admin";
        public string ActionType { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string? TargetId { get; set; }
        public string Details { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
