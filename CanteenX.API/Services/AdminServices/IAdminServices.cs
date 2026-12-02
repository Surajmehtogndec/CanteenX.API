using CanteenX.API.DTOs.Admin;
using CanteenX.API.DTOs.Admin.Paginations;
using CanteenX.API.DTOs.CanteenOwner;
using Microsoft.AspNetCore.Identity;
namespace CanteenX.API.Services.AdminServices
{
    public interface IAdminServices
    {
        Task<List<CanteenStaffOptionDto>> GetAvailableCanteenStaffAsync();
        Task<bool> AddCanteenAsync(CreateCanteenDto dto);

        Task<UserProfileDtos?> GetProfileDataAsync(string userId);

        Task<IdentityResult?> UpdateProfileDataAsync(string userId, UserProfileDtos dto);

        Task<UserDirectoryResponseDto> GetUserDirectoryAsync(UserDirectoryRequestDto request,CancellationToken cancellationToken);
        Task<IdentityResult?> UpdateUserDirectoryAsync(string userId, UserDirectoryItemDto dto, CancellationToken cancellationToken);
        Task<IdentityResult?> DeleteUserDirectoryAsync(string userId, CancellationToken cancellationToken);

        Task<CanteenDirectoryResponseDto> GetCanteensDirectoryAsync(CanteenDirectoryRequestDto request, CancellationToken cancellationToken);

        Task<IdentityResult?>DeleteCanteenDirectoryAsync(int canteenId, CancellationToken cancellationToken);
        Task<AdminDashboardDto> GetDashboardAsync(int days = 7, CancellationToken cancellationToken = default);
        Task<(bool Success, string Message, bool IsActive)> ToggleCanteenStatusAsync(int canteenId, bool isActive, CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> ForceOverrideOrderStageAsync(ForceOrderStageDto dto,CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> ReconcileOrderPaymentAsync(ReconcilePaymentDto dto,CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> ForceResetUserPasswordAsync(AdminForceResetPasswordDto dto);

        Task<(bool Success, string Message, int AffectedCount)> CleanupAbandonedOrdersAsync(int olderThanHours = 2,CancellationToken cancellationToken = default);

        Task<PlatformSettingsDto> GetPlatformSettingsAsync(CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> UpdatePlatformSettingsAsync(
            PlatformSettingsDto dto,
            string adminUserId,
            string adminName,
            CancellationToken cancellationToken = default);

        Task<List<AdminAuditLogDto>> GetAuditLogsAsync(
          string? role = null,
          string? actionType = null,
          string? search = null,
          string? fromDate = null,
          string? toDate = null,
          int limit = 200,
          CancellationToken cancellationToken = default);
        Task LogAdminActionAsync(
            string adminUserId,
            string adminName,
            string actionType,
            string entityName,
            string? targetId,
            string details,
            CancellationToken cancellationToken = default);

        // Phase 3: Global Menu Moderation
        Task<GlobalMenuModerationResponseDto> GetGlobalMenuItemsAsync(
            int? canteenId = null,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default);

        Task<(bool Success, string Message, bool IsAvailable)> ToggleGlobalMenuItemAsync(
            int menuItemId,
            ModerateMenuItemDto dto,
            CancellationToken cancellationToken = default);

        Task<(bool Success, string Message)> DeleteGlobalMenuItemAsync(
            int menuItemId,
            string? reason = null,
            CancellationToken cancellationToken = default);

        // Phase 3: Canteen Settlements & QuestPDF Payout Report
        Task<CanteenSettlementsResponseDto> GetCanteenSettlementsAsync(
            string? fromDate = null,
            string? toDate = null,
            int? canteenId = null,
            CancellationToken cancellationToken = default);

        Task<(byte[] PdfBytes, string FileName)> GenerateSettlementPdfAsync(
            string? fromDate = null,
            string? toDate = null,
            int? canteenId = null,
            CancellationToken cancellationToken = default);

        // Transactions Ledger & CSV Export
        Task<AdminTransactionsResponseDto> GetAdminTransactionsAsync(
            string? fromDate = null,
            string? toDate = null,
            string? paymentStatus = null,
            string? search = null,
            CancellationToken cancellationToken = default);
        Task<AdminOrderHistoryResponseDto> GetAdminOrderHistoryAsync(
          int? canteenId = null,
          string? stage = null,
          string? fromDate = null,
          string? toDate = null,
          string? search = null,
          CancellationToken cancellationToken = default);




    }
}
              