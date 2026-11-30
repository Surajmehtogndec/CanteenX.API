namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenMonthlyReportDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;

        public int Year { get; set; }
        public int Month { get; set; }
        public string MonthName { get; set; } = string.Empty;

        // Monthly KPI Stats
        public decimal TotalRevenue { get; set; }
        public decimal PreviousMonthRevenue { get; set; }
        public decimal RevenueGrowthPercent { get; set; }
        public int PaidOrdersCount { get; set; }
        public int PendingOrFailedOrdersCount { get; set; }
        public int TotalItemsSold { get; set; }
        public decimal AverageOrderValue { get; set; }
        public string PeakDayLabel { get; set; } = "N/A";
        public decimal PeakDayRevenue { get; set; }

        // Breakdown Lists
        public List<MonthlyDailyStatDto> DailyStats { get; set; } = new();
        public List<MonthlyTopItemDto> TopItems { get; set; } = new();
        public List<MonthlyPaymentMethodDto> PaymentMethods { get; set; } = new();
    }

    public class MonthlyDailyStatDto
    {
        public int Day { get; set; }
        public string DateLabel { get; set; } = string.Empty;
        public string FullDate { get; set; } = string.Empty;
        public int PaidOrdersCount { get; set; }
        public int ItemsSold { get; set; }
        public decimal Revenue { get; set; }
    }

    public class MonthlyTopItemDto
    {
        public int MenuItemId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public int TotalSoldQty { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal RevenueSharePercent { get; set; }
    }
    public class MonthlyPaymentMethodDto
    {
        public string Method { get; set; } = string.Empty;
        public int OrdersCount { get; set; }
        public decimal TotalAmount { get; set; }
    }
}
