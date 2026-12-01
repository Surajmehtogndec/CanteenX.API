namespace CanteenX.API.Model
{
    public class CanteenNotification
    {
        public int NotificationId { get; set; }
        public int CanteenId { get; set; }
        public int? ParentNotificationId { get; set; }
        public string SenderRole { get; set; } = string.Empty;
        public string SenderUserId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public bool IsReadByOwner { get; set; }
        public bool IsReadByAdmin { get; set; }
        public bool IsClearedByOwner { get; set; }
        public bool IsClearedByAdmin { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public virtual Canteen Canteen { get; set; } = null!;
        public virtual CanteenNotification? ParentNotification { get; set; }
        public virtual ICollection<CanteenNotification> Replies { get; set; } = new List<CanteenNotification>();

    }
}
