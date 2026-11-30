using CanteenX.API.DTOs.CanteenOwner;
namespace CanteenX.API.Services.CanteenOwnerService.Interface
{
    public interface ICanteenOwnerService
    {
        Task<int> GetCanteenIdByUserIdAsync(string userId);
        Task<bool> AddMenuItemAsync(AddMenuItemDto dto, CancellationToken cancellationToken);
        Task<CanteenProfileDto?> GetCanteenProfileDataAsync(string userId, CancellationToken cancellationToken);
        Task<CanteenOwnerDashboardDto?> GetDashboardAsync(string ownerUserId, CancellationToken cancellationToken = default);
        Task<CanteenTransactionsResponseDto?> GetTransactionsAsync(string ownerUserId,string? paymentStatus = null,string ? search = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default);

    }
}
