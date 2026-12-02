namespace CanteenX.API.DTOs.Admin
{
    public class AdminTransactionRowDto
    {
        public int OrderId { get; set; }
        public string TransactionRef { get; set; } = string.Empty;
        public string? StudentName { get; set; } 
        public string? StudentEmail { get; set; } 
        public string? CanteenNames { get; set; } 
        public int SubOrdersCount { get; set; }
        public decimal Amount { get; set; }
        public string PaymentStatus { get; set; } = "Pending";
        public string OrderSummaryStatus { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public string CreatedAtIst { get; set; } = string.Empty;
    }

    public class AdminTransactionsResponseDto
    {
        public string FromDate { get; set; } = string.Empty;
        public string ToDate { get; set; } = string.Empty;
        public int TotalTransactions { get; set; }
        public int PaidCount { get; set; }
        public int PendingCount { get; set; }
        public int FailedOrCancelledCount { get; set; }
        public decimal TotalCollectedAmount { get; set; }
        public decimal TotalPendingAmount { get; set; }
        public List<AdminTransactionRowDto> Transactions { get; set; } = new();
    }


}
