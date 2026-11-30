namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenOrderHistoryResponseDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;

        // Operational Summary KPIs
        public int TotalOrdersCount { get; set; }
        public int PickedUpCount { get; set; }
        public int InProgressCount { get; set; }
        public decimal TotalOrderValue { get; set; }

        // Server-Side Pagination Metadata
        public int CurrentPage { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }

        // Paginated Order Rows
        public List<CanteenOrderHistoryItemDto> Orders { get; set; } = new();
    }
    public class CanteenOrderHistoryItemDto
    {
        public int CanteenOrderId { get; set; }
        public int OrderId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? CustomerEmail { get; set; }
        public string ItemsSummary { get; set; } = string.Empty;
        public int TotalQuantity { get; set; }
        public decimal SubTotal { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string CurrentStage { get; set; } = string.Empty;
        public DateTime PlacedAt { get; set; }
        public DateTime? EstimatedReadyAt { get; set; }
        public List<OrderHistoryLineItemDto> Items { get; set; } = new();
    }

    public class OrderHistoryLineItemDto
    {
        public int MenuItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal SubTotal { get; set; }
    }


}
