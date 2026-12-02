using System.ComponentModel.DataAnnotations;
using CanteenX.API.DTOs.CanteenOwner;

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

    // ==================== GLOBAL MENU MODERATION ====================
    public class GlobalMenuItemDto
    {
        public int MenuItemId { get; set; }
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public bool CanteenIsActive { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string Price { get; set; } = "0.00";
        public decimal NumericPrice { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsAvailable { get; set; }
        public int TotalOrdersCount { get; set; }
    }

    public class GlobalMenuModerationResponseDto
    {
        public int TotalItems { get; set; }
        public int AvailableItems { get; set; }
        public int OutOfStockItems { get; set; }
        public List<CanteenDropdownDto> Canteens { get; set; } = new();
        public List<GlobalMenuItemDto> Items { get; set; } = new();
    }

    public class ModerateMenuItemDto
    {
        public bool IsAvailable { get; set; }
        public string? Reason { get; set; }
    }

    // ==================== CANTEEN SETTLEMENTS & PAYOUTS ====================
    public class CanteenSettlementRowDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string? Location { get; set; }
        public string? OwnerName { get; set; }
        public string? OwnerEmail { get; set; }
        public int PaidOrdersCount { get; set; }
        public int ItemsSoldCount { get; set; }
        public decimal GrossRevenue { get; set; }
        public decimal CommissionPercent { get; set; }
        public decimal CommissionAmount { get; set; }
        public decimal NetPayable { get; set; }
    }

    public class CanteenSettlementsResponseDto
    {
        public string FromDate { get; set; } = string.Empty;
        public string ToDate { get; set; } = string.Empty;
        public decimal PlatformCommissionPercent { get; set; }
        public int TotalPaidOrders { get; set; }
        public decimal TotalGrossRevenue { get; set; }
        public decimal TotalPlatformCommission { get; set; }
        public decimal TotalNetPayable { get; set; }
        public List<CanteenSettlementRowDto> Canteens { get; set; } = new();
    }
}