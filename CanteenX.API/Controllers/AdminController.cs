using CanteenX.API.DTOs;
using CanteenX.API.DTOs.Admin;
using CanteenX.API.DTOs.Admin.Paginations;
using CanteenX.API.DTOs.CanteenOwner;
using CanteenX.API.Services.AdminServices;
using CanteenX.API.Services.Auth;
using CanteenX.API.Services.NotificationService;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
namespace CanteenX.API.Controllers
{
    [Route("api/admin")]
    [ApiController]
    public class AdminController : ControllerBase
    {
        private readonly IAdminServices _adminServices;
        private readonly INotificationService _notificationService;
        private readonly IAuthService _authService;

        public AdminController(IAdminServices adminServices, INotificationService notificationService, IAuthService authService)
        {
            _adminServices = adminServices;
            _notificationService = notificationService;
            _authService = authService;
        }



        [HttpPost("CanteenStaffRegister")]
        public async Task<IActionResult> RegisterCanteenStaff([FromBody] RegisterDto dto)
        {
            var result = await _authService.RegisterAdminAsync(dto);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }


        // get: api/Admin/Canteen-Staff

        [HttpGet("canteen-staff")]
        public async Task<IActionResult> GetCanteenStaff()
        {
            var staff = await _adminServices.GetAvailableCanteenStaffAsync();

            return Ok(new
            {
                success = true,
                data = staff
            });
        }

        [HttpPost("canteen")]
        public async Task<IActionResult> AddCanteen([FromForm] CreateCanteenDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    Message = "Invalid Canteen Data.."
                });
            }

            var result = await _adminServices.AddCanteenAsync(dto);
            if (!result)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Unable to create canteen." + "The staff may not exist, may not have CanteenStaff role,"

                    + "or may already be assigned to a canteen."

                });
            }


            return Ok(new
            {
                success = true,
                Message = "Canteen Add Successfully."
            });
        }

        [HttpGet("loadprofiledata/{id}")]
        public async Task<IActionResult> LoadProfileData(string id)
        {
            var profileData = await _adminServices.GetProfileDataAsync(id);
            if (profileData == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }
            return Ok(new
            {
                success = true,
                data = profileData
            });
        }



        [HttpPut("updateprofiledata/{id}")]
        public async Task<IActionResult> UpdateProfileData(string id, [FromBody] UserProfileDtos dto)
        {
            var result = await _adminServices.UpdateProfileDataAsync(id, dto);
            if (result == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }
            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Failed to update profile data.",
                    errors = result.Errors.Select(e => e.Description)
                });
            }
            return Ok(new
            {
                success = true,
                message = "Profile data updated successfully."
            });
        }


        [HttpGet("user-directory")]
        public async Task<ActionResult<UserDirectoryResponseDto>> GetUsersAsync([FromQuery] UserDirectoryRequestDto request, CancellationToken cancellationToken)
        {
            try
            {
                // Validate pagination parameters
                if (request.PageNumber < 1)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Page number must be at least 1."
                    });
                }

                if (request.PageSize < 1 || request.PageSize > 100)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Page size must be between 1 and 100."
                    });
                }

                var result = await _adminServices.GetUserDirectoryAsync(
                   request,
                   cancellationToken);

                return Ok(new
                {
                    success = true,
                    message = "Users retrieved successfully.",
                    data = result
                });


            }
            catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return StatusCode(
                   StatusCodes.Status500InternalServerError,
                   new
                   {
                       success = false,
                       message = ex.Message,
                       innerError = ex.InnerException?.Message

                   });
            }


        }


        [HttpPut("updateuserdirectory/{userId}")]
        public async Task<IActionResult> UpdateUserDirectoryAsync(string userId, [FromBody] UserDirectoryItemDto dto, CancellationToken cancellationToken)
        {
            var result = await _adminServices.UpdateUserDirectoryAsync(userId, dto, cancellationToken);
            if (result == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }
            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Failed to update user directory.",
                    errors = result.Errors.Select(e => e.Description)
                });
            }
            return Ok(new
            {
                success = true,
                message = "User directory updated successfully."
            });
        }


        [HttpDelete("deleteuserdirectory/{userId}")]
        public async Task<IActionResult> DeleteUserDirectoryAsync(string userId, CancellationToken cancellationToken)
        {
            var result = await _adminServices.DeleteUserDirectoryAsync(userId, cancellationToken);
            if (result == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "User not found."
                });
            }
            if (!result.Succeeded)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Failed to delete user directory.",
                    errors = result.Errors.Select(e => e.Description)
                });
            }
            return Ok(new
            {
                success = true,
                message = "User directory deleted successfully."
            });
        }


        [HttpGet("canteen-directory")]
        public async Task<ActionResult<CanteenDirectoryResponseDto>> GetCanteensAsync([FromQuery] CanteenDirectoryRequestDto request, CancellationToken cancellationToken)
        {
            try
            {
                // Validate pagination parameters
                if (request.PageNumber < 1)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Page number must be at least 1."
                    });
                }

                if (request.PageSize < 1 || request.PageSize > 100)
                {
                    return BadRequest(new
                    {
                        success = false,
                        message = "Page size must be between 1 and 100."
                    });
                }

                var result = await _adminServices.GetCanteensDirectoryAsync(
                    request, cancellationToken);

                return Ok(new
                {
                    success = true,
                    message = "Canteens retrieved successfully.",
                    data = result
                });

            }
            catch (OperationCanceledException)
             when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return StatusCode(
                                  StatusCodes.Status500InternalServerError,
                                  new
                                  {
                                      success = false,
                                      message = ex.Message,
                                      innerError = ex.InnerException?.Message

                                  });
            }

        }


        [HttpDelete("deletecanteen/{canteenId}")]
        public async Task<IActionResult> DeleteCanteenDirectoryAsync(int canteenId, CancellationToken cancellationToken)
        {
            var result = await _adminServices.DeleteCanteenDirectoryAsync(canteenId, cancellationToken);
            if (!result!.Succeeded)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Failed to delete canteen.",
                    errors = result.Errors.Select(e => e.Description)
                });
            }
            return Ok(new
            {
                success = true,
                message = "Canteen deleted successfully."
            });
        }


        [HttpGet("notifications")]
        public async Task<IActionResult> GetAdminNotifications([FromQuery] int? canteenId = null, CancellationToken ct = default)
        {
            var data = await _notificationService.GetAdminNotificationsAsync(canteenId, ct);
            return Ok(new { success = true, data });
        }

        [HttpPost("notifications/send")]
        public async Task<IActionResult> AdminSendNotification([FromBody] AdminSendNotificationDto dto, CancellationToken ct = default)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(adminId)) return Unauthorized();

            var (success, message) = await _notificationService.SendAdminNotificationAsync(adminId, dto, ct);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpPost("notifications/{id:int}/reply")]
        public async Task<IActionResult> AdminReply(int id, [FromBody] ReplyNotificationDto dto, CancellationToken ct = default)
        {
            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(adminId)) return Unauthorized();

            var (success, message) = await _notificationService.ReplyByAdminAsync(adminId, id, dto.Message, ct);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpDelete("notifications/{id:int}")]
        public async Task<IActionResult> AdminClear(int id, CancellationToken ct = default)
        {
            await _notificationService.ClearByAdminAsync(id, ct);
            return Ok(new { success = true, message = "Thread cleared." });
        }

        [HttpGet("notifications/canteens")]
        public async Task<IActionResult> GetAdminCanteensDropdown(CancellationToken ct = default)
        {
            var canteens = await _notificationService.GetCanteensDropdownAsync(ct);
            return Ok(new { success = true, data = canteens });
        }
        [HttpPatch("notifications/{id:int}/read")]
        public async Task<IActionResult> AdminMarkRead(int id, CancellationToken ct = default)
        {
            await _notificationService.MarkReadByAdminAsync(id, ct);
            return Ok(new { success = true });
        }


        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard([FromQuery] int days = 7,CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetDashboardAsync(days, cancellationToken);
            return Ok(new { success = true, data });
        }


        [HttpPatch("canteens/{canteenId:int}/toggle-status")]
        public async Task<IActionResult> ToggleCanteenStatus(int canteenId,[FromQuery] bool isActive,CancellationToken cancellationToken = default)
        {
            var (success, message, currentStatus) = await _adminServices.ToggleCanteenStatusAsync(
                canteenId,
                isActive,
                cancellationToken);

            if (!success)
                return NotFound(new { success = false, message });

            return Ok(new { success = true, message, isActive = currentStatus });
        }


        [HttpPost("orders/force-stage")]
        public async Task<IActionResult> ForceOverrideOrderStage(
        [FromBody] ForceOrderStageDto dto,
        CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Invalid order override request." });

            var (success, message) = await _adminServices.ForceOverrideOrderStageAsync(dto, cancellationToken);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpPost("orders/reconcile-payment")]
        public async Task<IActionResult> ReconcileOrderPayment(
        [FromBody] ReconcilePaymentDto dto,
        CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Invalid payment reconciliation request." });

            var (success, message) = await _adminServices.ReconcileOrderPaymentAsync(dto, cancellationToken);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }


        [HttpPost("users/force-reset-password")]
        public async Task<IActionResult> ForceResetUserPassword([FromBody] AdminForceResetPasswordDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Provide valid email/ID and minimum 6-character password." });

            var (success, message) = await _adminServices.ForceResetUserPasswordAsync(dto);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }


        [HttpPost("orders/cleanup-abandoned")]
        public async Task<IActionResult> CleanupAbandonedOrders(
         [FromQuery] int olderThanHours = 2,
         CancellationToken cancellationToken = default)
        {
            var (success, message, affectedCount) = await _adminServices.CleanupAbandonedOrdersAsync(
                olderThanHours,
                cancellationToken);

            return Ok(new { success, message, affectedCount });
        }
        [HttpGet("settings")]
        public async Task<IActionResult> GetPlatformSettings(CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetPlatformSettingsAsync(cancellationToken);
            return Ok(new { success = true, data });
        }
        [HttpGet("settings/public")]
        public async Task<IActionResult> GetPublicPlatformSettings(CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetPlatformSettingsAsync(cancellationToken);
            return Ok(new
            {
                success = true,
                data = new
                {
                    data.IsMaintenanceMode,
                    data.MaintenanceMessage,
                    data.IsAnnouncementActive,
                    data.AnnouncementBanner,
                    data.DefaultPrepTimeMinutes
                }
            });
        }

        [HttpPut("settings")]
        public async Task<IActionResult> UpdatePlatformSettings(
         [FromBody] PlatformSettingsDto dto,
         CancellationToken cancellationToken = default)
        {
            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Please provide valid settings values." });

            var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "admin";
            var adminName = User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.Email) ?? "Admin";

            var (success, message) = await _adminServices.UpdatePlatformSettingsAsync(dto, adminId, adminName, cancellationToken);
            return Ok(new { success, message });
        }

        [HttpGet("audit-logs")]
        public async Task<IActionResult> GetAuditLogs(
         [FromQuery] string? role = null,
         [FromQuery] string? actionType = null,
         [FromQuery] string? search = null,
         [FromQuery] string? fromDate = null,
         [FromQuery] string? toDate = null,
         [FromQuery] int limit = 200,
         CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetAuditLogsAsync(
                role, actionType, search, fromDate, toDate, limit, cancellationToken);

            return Ok(new { success = true, data });
        }
        // ==================== GLOBAL MENU MODERATION ====================
        [HttpGet("menu-moderation")]
       
        public async Task<IActionResult> GetGlobalMenuModeration(
            [FromQuery] int? canteenId = null,
            [FromQuery] string? status = null,
            [FromQuery] string? search = null,
            CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetGlobalMenuItemsAsync(canteenId, status, search, cancellationToken);
            return Ok(new { success = true, data });
        }

        [HttpPatch("menu-moderation/{menuItemId:int}/status")]
       
        public async Task<IActionResult> ToggleGlobalMenuItem(
            int menuItemId,
            [FromBody] ModerateMenuItemDto dto,
            CancellationToken cancellationToken = default)
        {
            var (success, message, isAvailable) = await _adminServices.ToggleGlobalMenuItemAsync(menuItemId, dto, cancellationToken);
            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message, isAvailable });
        }

        [HttpDelete("menu-moderation/{menuItemId:int}")]
       
        public async Task<IActionResult> DeleteGlobalMenuItem(
            int menuItemId,
            [FromQuery] string? reason = null,
            CancellationToken cancellationToken = default)
        {
            var (success, message) = await _adminServices.DeleteGlobalMenuItemAsync(menuItemId, reason, cancellationToken);
            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        // ==================== CANTEEN SETTLEMENTS & PAYOUT PDF ====================
        [HttpGet("settlements")]
      
        public async Task<IActionResult> GetCanteenSettlements(
            [FromQuery] string? fromDate = null,
            [FromQuery] string? toDate = null,
            [FromQuery] int? canteenId = null,
            CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetCanteenSettlementsAsync(fromDate, toDate, canteenId, cancellationToken);
            return Ok(new { success = true, data });
        }

        [HttpGet("settlements/export-pdf")]
       
        public async Task<IActionResult> ExportSettlementPdf(
            [FromQuery] string? fromDate = null,
            [FromQuery] string? toDate = null,
            [FromQuery] int? canteenId = null,
            CancellationToken cancellationToken = default)
        {
            var (pdfBytes, fileName) = await _adminServices.GenerateSettlementPdfAsync(fromDate, toDate, canteenId, cancellationToken);
            return File(pdfBytes, "application/pdf", fileName);
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetAdminTransactions(
          [FromQuery] string? fromDate = null,
          [FromQuery] string? toDate = null,
          [FromQuery] string? paymentStatus = null,
          [FromQuery] string? search = null,
          CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetAdminTransactionsAsync(
                fromDate, toDate, paymentStatus, search, cancellationToken);

            return Ok(new { success = true, data });
        }

        [HttpGet("order-history")]
        public async Task<IActionResult> GetAdminOrderHistory(
          [FromQuery] int? canteenId = null,
          [FromQuery] string? stage = null,
          [FromQuery] string? fromDate = null,
          [FromQuery] string? toDate = null,
          [FromQuery] string? search = null,
          CancellationToken cancellationToken = default)
        {
            var data = await _adminServices.GetAdminOrderHistoryAsync(
                canteenId, stage, fromDate, toDate, search, cancellationToken);

            return Ok(new { success = true, data });
        }

    }
}
