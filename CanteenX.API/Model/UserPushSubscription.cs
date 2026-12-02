namespace CanteenX.API.Model
{
    public class UserPushSubscription
    {

        public int SubscriptionId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public string P256dh { get; set; } = string.Empty;
        public string Auth { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public virtual ApplicationUser User { get; set; } = null!;

    }
}
