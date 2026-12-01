namespace CanteenX.API.Model
{
    public class SystemSetting
    {
        public int SettingId { get; set; }
        public bool IsMaintenanceMode { get; set; }
        public string MaintenanceMessage { get; set; } = string.Empty;
        public bool IsAnnouncementActive { get; set; }
        public string? AnnouncementBanner { get; set; }
        public int DefaultPrepTimeMinutes { get; set; } = 15;
        public decimal PlatformCommissionPercent { get; set; } = 0m;
        public string? UpdatedBy { get; set; }
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
