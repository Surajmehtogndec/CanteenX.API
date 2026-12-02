namespace CanteenX.API.Services.Push
{
    public interface IWebPushNotificationService
    {
        Task SaveSubscriptionAsync(
            string userId,
            string endpoint,
            string p256dh,
            string auth,
            CancellationToken ct = default);
        Task SendOrderStagePushAsync(
            string userId,
            int orderId,
            int canteenOrderId,
            string canteenName,
            string newStage,
            string? pickupToken,
            CancellationToken ct = default);

    }

}
