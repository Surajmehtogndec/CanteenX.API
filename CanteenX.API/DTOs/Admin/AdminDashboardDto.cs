namespace CanteenX.API.DTOs.Admin
{
    public class AdminDashboardDto
    {
        public int RangeDays { get; set; } = 7;

        // 6 Core KPI Stats
        public decimal TodayRevenue { get; set; }
        public decimal YesterdayRevenue { get; set; }
        public decimal TodayGrowthPercent { get; set; }
        public decimal MonthlyRevenue { get; set; }
        public int TodayOrdersCount { get; set; }
        public int LiveActiveOrdersCount { get; set; }
        public int ReadyOrdersCount { get; set; }

        public int TotalCanteensCount { get; set; }
        public int ActiveCanteensCount { get; set; }
        public int TotalMenuItemsCount { get; set; }

        public int TotalUsersCount { get; set; }
        public int CanteenOwnersCount { get; set; }
        public int StudentsCount { get; set; }

        public int PendingPaymentsCount { get; set; }
        public int UnreadNotificationsCount { get; set; }

        // Charts & Live Widgets
        public List<AdminDailyTrendDto> DailyTrends { get; set; } = new();
        public List<AdminCanteenPerformanceDto> CanteenPerformance { get; set; } = new();
        public List<AdminRecentOrderDto> RecentOrders { get; set; } = new();
        public List<AdminDashboardAlertDto> RecentAlerts { get; set; } = new();
    }

    public class AdminDailyTrendDto
    {
        public string DateLabel { get; set; } = string.Empty;
        public int PaidOrdersCount { get; set; }
        public decimal Revenue { get; set; }
    }

    public class AdminCanteenPerformanceDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string? Location { get; set; }
        public bool IsActive { get; set; }
        public int TotalMenuItems { get; set; }
        public int TodayOrdersCount { get; set; }
        public decimal TodayRevenue { get; set; }
        public decimal MonthlyRevenue { get; set; }
        public decimal TotalRevenue { get; set; }
    }

    public class AdminRecentOrderDto
    {
        public int OrderId { get; set; }
        public int CanteenOrderId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public int ItemCount { get; set; }
        public decimal SubTotal { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public string CurrentStage { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class AdminDashboardAlertDto
    {
        public int NotificationId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
