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
        Task<CanteenOrderHistoryResponseDto?> GetOrderHistoryAsync(string ownerUserId,string? stage = null,string? search = null,int page = 1,int pageSize = 10,CancellationToken cancellationToken = default);
        Task<CanteenMenuItemsResponseDto?> GetAllMenuItemsAsync(string ownerUserId,string? availability = null,string? search = null,int page = 1,int pageSize = 10,CancellationToken cancellationToken = default);
        Task<(bool Success, string Message)> UpdateMenuItemAsync(string ownerUserId,int menuItemId,UpdateMenuItemDto dto,CancellationToken cancellationToken = default);
        Task<(bool Success, string Message)> DeleteMenuItemAsync(string ownerUserId,int menuItemId,CancellationToken cancellationToken = default);
        Task<CanteenMonthlyReportDto?> GetMonthlyReportAsync(string ownerUserId,int? year = null,int? month = null,CancellationToken cancellationToken = default);

        Task<CanteenOwnerMyProfileDto?> GetFullProfileAsync(string ownerUserId,CancellationToken cancellationToken = default);
        Task<(bool Success, string Message, string? NewImageUrl)> UpdateProfileAsync(string ownerUserId,UpdateCanteenOwnerProfileDto dto,CancellationToken cancellationToken = default);

        Task<(bool Success, string Message, bool IsActive)> ToggleCanteenStatusAsync(string ownerUserId,bool isActive,CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> ChangePasswordAsync(string ownerUserId,ChangeOwnerPasswordDto dto);
    }
}
