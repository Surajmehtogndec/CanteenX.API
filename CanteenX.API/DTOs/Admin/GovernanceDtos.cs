using System.ComponentModel.DataAnnotations;

namespace CanteenX.API.DTOs.Admin
{
    public class PlatformSettingsDto
    {
        public bool IsMaintenanceMode { get; set; }

        [Required]
        [MaxLength(300)]
        public string MaintenanceMessage { get; set; } = string.Empty;

        public bool IsAnnouncementActive { get; set; }

        [MaxLength(300)]
        public string? AnnouncementBanner { get; set; }

        [Range(5, 120)]
        public int DefaultPrepTimeMinutes { get; set; } = 15;

        [Range(0, 50)]
        public decimal PlatformCommissionPercent { get; set; } = 0m;

        public string? UpdatedBy { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class AdminAuditLogDto
    {
        public int AuditLogId { get; set; }
        public string AdminName { get; set; } = string.Empty;
        public string UserRole { get; set; } = "Admin";
        public string ActionType { get; set; } = string.Empty;
        public string EntityName { get; set; } = string.Empty;
        public string? TargetId { get; set; }
        public string Details { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
