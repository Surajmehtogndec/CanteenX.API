using CanteenX.API.DTOs.CanteenOwner;

namespace CanteenX.API.Services.NotificationService
{
    public interface INotificationService
    {
        // Canteen Owner Methods
        Task<CanteenNotificationsResponseDto?> GetOwnerNotificationsAsync(string ownerUserId, string? filter = null, CancellationToken ct = default);
        Task<int> GetOwnerUnreadCountAsync(string ownerUserId, CancellationToken ct = default);
        Task<(bool Success, string Message)> SendOwnerMessageToAdminAsync(string ownerUserId, OwnerSendMessageDto dto, CancellationToken ct = default);
        Task<(bool Success, string Message)> ReplyByOwnerAsync(string ownerUserId, int parentNotificationId, string message, CancellationToken ct = default);
        Task<bool> MarkReadByOwnerAsync(string ownerUserId, int notificationId, CancellationToken ct = default);
        Task<bool> MarkAllReadByOwnerAsync(string ownerUserId, CancellationToken ct = default);
        Task<bool> ClearByOwnerAsync(string ownerUserId, int notificationId, CancellationToken ct = default);
        Task<bool> ClearAllByOwnerAsync(string ownerUserId, CancellationToken ct = default);



        // Admin Methods
        Task<List<NotificationThreadDto>> GetAdminNotificationsAsync(int? canteenId = null, CancellationToken ct = default);
        Task<(bool Success, string Message)> SendAdminNotificationAsync(string adminUserId, AdminSendNotificationDto dto, CancellationToken ct = default);
        Task<(bool Success, string Message)> ReplyByAdminAsync(string adminUserId, int parentNotificationId, string message, CancellationToken ct = default);
        Task<bool> ClearByAdminAsync(int notificationId, CancellationToken ct = default);
        Task<List<CanteenDropdownDto>> GetCanteensDropdownAsync(CancellationToken ct = default);
        Task<bool> MarkReadByAdminAsync(int notificationId, CancellationToken ct = default);
    }
}
