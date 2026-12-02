namespace CanteenX.API.DTOs.Admin
{
    public class AdminOrderItemDetailDto
    {
        public int MenuItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SubTotal { get; set; }
    }

    public class AdminOrderHistoryRowDto
    {
        public int CanteenOrderId { get; set; }
        public int OrderId { get; set; }
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string StudentName { get; set; } = string.Empty;
        public string? StudentEmail { get; set; }
        public string ItemsSummary { get; set; } = string.Empty;
        public int TotalQuantity { get; set; }
        public decimal SubTotal { get; set; }
        public string PaymentStatus { get; set; } = "Pending";
        public string CurrentStage { get; set; } = "Order Placed";
        public string? PickupToken { get; set; }
        public DateTime PlacedAtUtc { get; set; }
        public string PlacedAtIst { get; set; } = string.Empty;
        public string? EstimatedReadyAtIst { get; set; }
        public List<AdminOrderItemDetailDto> Items { get; set; } = new();
    }

    public class AdminCanteenFilterOptionDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
    }
    public class AdminOrderHistoryResponseDto
    {
        public string FromDate { get; set; } = string.Empty;
        public string ToDate { get; set; } = string.Empty;
        public int TotalOrders { get; set; }
        public int ActiveInProgressCount { get; set; }
        public int ReadyForPickupCount { get; set; }
        public int PickedUpCount { get; set; }
        public int CancelledOrUnpaidCount { get; set; }
        public decimal TotalPaidOrderValue { get; set; }
        public List<AdminCanteenFilterOptionDto> Canteens { get; set; } = new();
        public List<AdminOrderHistoryRowDto> Orders { get; set; } = new();
    }
}
