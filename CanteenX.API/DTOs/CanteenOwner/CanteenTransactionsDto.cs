namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenTransactionsResponseDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;

        // Financial Summary
        public decimal TotalPaidAmount { get; set; }
        public decimal TodayPaidAmount { get; set; }
        public decimal PendingAmount { get; set; }
        public int TotalTransactionsCount { get; set; }

        // Server-side Pagination Metadata
        public int CurrentPage { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }

        // Transaction Ledger
        public List<CanteenTransactionItemDto> Transactions { get; set; } = new();
    }
    public class CanteenTransactionItemDto
    {
        public int CanteenOrderId { get; set; }
        public int OrderId { get; set; }
        public string TransactionRef { get; set; } = string.Empty;
        public string? RazorpayPaymentId { get; set; }
        public string? RazorPayOrderId { get; set; }
        public string Provider { get; set; } = "Razorpay";
        public string? PaymentMethod { get; set; }
        public string ItemsSummary { get; set; } = string.Empty;
        public int TotalItems { get; set; }
        public decimal Amount { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string OrderStage { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }


}
