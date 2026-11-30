namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenOwnerDashboardDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public bool IsActive { get; set; }

        // KPI Stats
        public decimal TodayRevenue { get; set; }
        public decimal TotalRevenue { get; set; }
        public int TodayOrdersCount { get; set; }
        public int ActiveOrdersCount { get; set; }
        public int ReadyForPickupCount { get; set; }
        public int TotalMenuItems { get; set; }
        public int AvailableMenuItems { get; set; }

        // Lists
        public List<DashboardLiveOrderDto> LiveOrders { get; set; } = new();
        public List<TopSellingItemDto> TopSellingItems { get; set; } = new();
        public List<DashboardRecentOrderDto> RecentOrders { get; set; } = new();
    }

    public class DashboardLiveOrderDto
    {
        public int OrderId { get; set; }
        public int CanteenOrderId { get; set; }
        public string ItemsSummary { get; set; } = string.Empty;
        public int TotalQuantity { get; set; }
        public decimal SubTotal { get; set; }
        public string CurrentStage { get; set; } = "Order Placed";
        public DateTime PlacedAt { get; set; }
        public DateTime EstimatedReadyAt { get; set; }
    }

    public class TopSellingItemDto
    {
        public int MenuItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string? ImageUrl { get; set; }
        public int TotalSoldQty { get; set; }
        public decimal TotalRevenue { get; set; }
    }

    public class DashboardRecentOrderDto
    {
        public int OrderId { get; set; }
        public int CanteenOrderId { get; set; }
        public int ItemCount { get; set; }
        public decimal SubTotal { get; set; }
        public string CurrentStage { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
