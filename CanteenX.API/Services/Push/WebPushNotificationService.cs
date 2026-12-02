using CanteenX.API.Data;
using CanteenX.API.Model;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.Json;
using WebPush;

namespace CanteenX.API.Services.Push
{
    public class WebPushNotificationService : IWebPushNotificationService
    {
        private readonly CanteenxdbContext _context;
        private readonly IConfiguration _config;
        private readonly ILogger<WebPushNotificationService> _logger;

        public WebPushNotificationService(
            CanteenxdbContext context,
            IConfiguration config,
            ILogger<WebPushNotificationService> logger)
        {
            _context = context;
            _config = config;
            _logger = logger;
        }

        public async Task SaveSubscriptionAsync(
            string userId,
            string endpoint,
            string p256dh,
            string auth,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(endpoint))
                return;

            var existing = await _context.UserPushSubscriptions
                .FirstOrDefaultAsync(s => s.Endpoint == endpoint, ct);

            if (existing != null)
            {
                existing.UserId = userId;
                existing.P256dh = p256dh;
                existing.Auth = auth;
            }
            else
            {
                await _context.UserPushSubscriptions.AddAsync(new UserPushSubscription
                {
                    UserId = userId,
                    Endpoint = endpoint,
                    P256dh = p256dh,
                    Auth = auth,
                    CreatedAt = DateTime.UtcNow
                }, ct);
            }

            await _context.SaveChangesAsync(ct);
        }

        public async Task SendOrderStagePushAsync(
            string userId,
            int orderId,
            int canteenOrderId,
            string canteenName,
            string newStage,
            string? pickupToken,
            CancellationToken ct = default)
        {
            var subscriptions = await _context.UserPushSubscriptions
                .Where(s => s.UserId == userId)
                .ToListAsync(ct);

            if (!subscriptions.Any())
                return;

            var publicKey = _config["VapidSettings:PublicKey"];
            var privateKey = _config["VapidSettings:PrivateKey"];
            var subject = _config["VapidSettings:Subject"] ?? "mailto:canteenx.gndec.ac.in@gmail.com";

            if (string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(privateKey))
            {
                _logger.LogWarning("VAPID keys missing in appsettings.json. Skipping WebPush.");
                return;
            }

            var vapidDetails = new VapidDetails(subject, publicKey, privateKey);
            var client = new WebPushClient();

            var title = newStage.Equals("Ready", StringComparison.OrdinalIgnoreCase)
                ? $"Order #{orderId} is Ready for Pickup!"
                : $"Order #{orderId} is Now Preparing";

            var body = newStage.Equals("Ready", StringComparison.OrdinalIgnoreCase)
                ? $"{canteenName}: Your food is ready! Pickup Token: {pickupToken ?? "Check App"}"
                : $"{canteenName} has started preparing your order #{orderId}.";

            var payload = JsonSerializer.Serialize(new
            {
                title,
                body,
                url = $"/Order/Details/{orderId}",
                tag = $"order-{canteenOrderId}-{newStage}"
            });

            var expiredSubs = new List<UserPushSubscription>();

            foreach (var sub in subscriptions)
            {
                try
                {
                    var pushSub = new PushSubscription(sub.Endpoint, sub.P256dh, sub.Auth);
                    await client.SendNotificationAsync(pushSub, payload, vapidDetails, ct);
                }
                catch (WebPushException ex) when (
                    ex.StatusCode == HttpStatusCode.Gone ||
                    ex.StatusCode == HttpStatusCode.NotFound)
                {
                    expiredSubs.Add(sub);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "WebPush delivery failed for UserId {UserId}", userId);
                }
            }

            if (expiredSubs.Any())
            {
                _context.UserPushSubscriptions.RemoveRange(expiredSubs);
                await _context.SaveChangesAsync(ct);
            }
        }
    }
}
