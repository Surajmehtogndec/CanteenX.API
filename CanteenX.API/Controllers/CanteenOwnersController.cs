using Microsoft.AspNetCore.Mvc;
using CanteenX.API.DTOs.CanteenOwner;
using CanteenX.API.Services.CanteenOwnerService.Interface;
using System.Security.Claims;
using CanteenX.API.Services.NotificationService;

namespace CanteenX.API.Controllers
{
    [Route("api/CanteenStaff")]
    [ApiController]
    public class CanteenOwnersController : Controller
    {
        private readonly ICanteenOwnerService _canteenOwnerService;
        private readonly INotificationService _notificationService;
        public CanteenOwnersController(ICanteenOwnerService canteenOwnerService, INotificationService notificationService)
        {
            _canteenOwnerService = canteenOwnerService;
            _notificationService = notificationService;
        }

        [HttpGet("my-canteen-id")]
        public async Task<IActionResult> GetMyCanteenId()
        {
            // Logged-in user ki ID nikalna
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(new { message = "User is not logged in." });
            }

            var canteenId = await _canteenOwnerService.GetCanteenIdByUserIdAsync(userId);

            if (canteenId == 0)
            {
                return NotFound(new { message = "No canteen linked to this user." });
            }

            // JSON format mein CanteenId return kar rahe hain
            return Ok(new { canteenId = canteenId });
        }
        [HttpPost("add-menu-item")]
        public async Task<IActionResult> AddMenuItem([FromForm] AddMenuItemDto dto, CancellationToken cancellationToken)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid data provided."
                });
            }
            var result = await _canteenOwnerService.AddMenuItemAsync(dto, cancellationToken);
            if (!result)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Failed to add menu item. Please check the provided data."
                });
            }
            return Ok(new
            {
                success = true,
                message = "Menu item added successfully."
            });
        }


        [HttpGet("canteen-profile")]
        public async Task<IActionResult> GetCanteenProfile(CancellationToken cancellationToken)
        {
            try
            {

                // Logged-in user ki ID nikalna
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                {
                    return Unauthorized(new { message = "User is not logged in." });
                }
                var canteenProfile = await _canteenOwnerService.GetCanteenProfileDataAsync(userId, cancellationToken);

                if (canteenProfile == null)
                {
                    return NotFound(new { message = "No canteen profile linked to this user." });
                }
                return Ok(canteenProfile);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Internal server error: " + ex.Message });
            }
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard(CancellationToken cancellationToken)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var dashboard = await _canteenOwnerService.GetDashboardAsync(userId, cancellationToken);
            if (dashboard == null)
                return NotFound(new { success = false, message = "Canteen profile not found." });

            return Ok(new { success = true, data = dashboard });
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetTransactions([FromQuery] string? paymentStatus = null, [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var result = await _canteenOwnerService.GetTransactionsAsync(
                userId,
                paymentStatus,
                search,
                page,
                pageSize,
                cancellationToken);

            if (result == null)
                return NotFound(new { success = false, message = "Canteen not found." });

            return Ok(new { success = true, data = result });
        }


        [HttpGet("order-history")]
        public async Task<IActionResult> GetOrderHistory([FromQuery] string? stage = null, [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var result = await _canteenOwnerService.GetOrderHistoryAsync(
                userId,
                stage,
                search,
                page,
                pageSize,
                cancellationToken);

            if (result == null)
                return NotFound(new { success = false, message = "Canteen not found." });

            return Ok(new { success = true, data = result });
        }


        [HttpGet("menu-items")]
        public async Task<IActionResult> GetAllMenuItems([FromQuery] string? availability = null, [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var result = await _canteenOwnerService.GetAllMenuItemsAsync(
                userId,
                availability,
                search,
                page,
                pageSize,
                cancellationToken);

            if (result == null)
                return NotFound(new { success = false, message = "Canteen not found." });

            return Ok(new { success = true, data = result });
        }


        [HttpPut("menu-items/{menuItemId:int}")]
        public async Task<IActionResult> UpdateMenuItem(int menuItemId, [FromForm] UpdateMenuItemDto dto, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var (success, message) = await _canteenOwnerService.UpdateMenuItemAsync(
                userId,
                menuItemId,
                dto,
                cancellationToken);

            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpDelete("menu-items/{menuItemId:int}")]
        public async Task<IActionResult> DeleteMenuItem(int menuItemId, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var (success, message) = await _canteenOwnerService.DeleteMenuItemAsync(
                userId,
                menuItemId,
                cancellationToken);

            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }


        [HttpGet("monthly-report")]
        public async Task<IActionResult> GetMonthlyReport([FromQuery] int? year = null, [FromQuery] int? month = null, CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var report = await _canteenOwnerService.GetMonthlyReportAsync(
                userId,
                year,
                month,
                cancellationToken);

            if (report == null)
                return NotFound(new { success = false, message = "Canteen not found." });

            return Ok(new { success = true, data = report });
        }

        [HttpGet("my-profile")]
        public async Task<IActionResult> GetMyProfile(CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var profile = await _canteenOwnerService.GetFullProfileAsync(userId, cancellationToken);
            if (profile == null)
                return NotFound(new { success = false, message = "Profile not found." });

            return Ok(new { success = true, data = profile });
        }

        [HttpPut("my-profile")]
        public async Task<IActionResult> UpdateProfile([FromForm] UpdateCanteenOwnerProfileDto dto,CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            if (!ModelState.IsValid)
                return BadRequest(new { success = false, message = "Please fill all required fields properly." });

            var (success, message, newImageUrl) = await _canteenOwnerService.UpdateProfileAsync(
                userId,
                dto,
                cancellationToken);

            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new
            {
                success = true,
                message,
                data = new { imageUrl = newImageUrl }
            });
        }

        [HttpPatch("toggle-status")]
        public async Task<IActionResult> ToggleCanteenStatus([FromQuery] bool isActive,CancellationToken cancellationToken = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            var (success, message, currentStatus) = await _canteenOwnerService.ToggleCanteenStatusAsync(
                userId,
                isActive,
                cancellationToken);

            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message, isActive = currentStatus });
        }



        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangeOwnerPasswordDto dto)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            if (!ModelState.IsValid)
            {
                var errors = string.Join(" ", ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage));
                return BadRequest(new { success = false, message = errors });
            }

            var (success, message) = await _canteenOwnerService.ChangePasswordAsync(userId, dto);
            if (!success)
                return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }




        [HttpGet("notifications")]
        public async Task<IActionResult> GetOwnerNotifications([FromQuery] string? filter = null, CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            var data = await _notificationService.GetOwnerNotificationsAsync(userId, filter, ct);
            if (data == null) return NotFound(new { success = false, message = "Canteen not found." });

            return Ok(new { success = true, data });
        }

        [HttpGet("notifications/unread-count")]
        public async Task<IActionResult> GetOwnerUnreadCount(CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            int count = await _notificationService.GetOwnerUnreadCountAsync(userId, ct);
            return Ok(new { success = true, unreadCount = count });
        }

        [HttpPost("notifications/send")]
        public async Task<IActionResult> OwnerSendMessage([FromBody] OwnerSendMessageDto dto, CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            var (success, message) = await _notificationService.SendOwnerMessageToAdminAsync(userId, dto, ct);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpPost("notifications/{id:int}/reply")]
        public async Task<IActionResult> OwnerReply(int id, [FromBody] ReplyNotificationDto dto, CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            var (success, message) = await _notificationService.ReplyByOwnerAsync(userId, id, dto.Message, ct);
            if (!success) return BadRequest(new { success = false, message });

            return Ok(new { success = true, message });
        }

        [HttpPatch("notifications/{id:int}/read")]
        public async Task<IActionResult> OwnerMarkRead(int id, CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            await _notificationService.MarkReadByOwnerAsync(userId, id, ct);
            return Ok(new { success = true });
        }

        [HttpPatch("notifications/read-all")]
        public async Task<IActionResult> OwnerMarkAllRead(CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            await _notificationService.MarkAllReadByOwnerAsync(userId, ct);
            return Ok(new { success = true });
        }

        [HttpDelete("notifications/{id:int}")]
        public async Task<IActionResult> OwnerClear(int id, CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            await _notificationService.ClearByOwnerAsync(userId, id, ct);
            return Ok(new { success = true, message = "Notification cleared." });
        }

        [HttpDelete("notifications/clear-all")]
        public async Task<IActionResult> OwnerClearAll(CancellationToken ct = default)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            await _notificationService.ClearAllByOwnerAsync(userId, ct);
            return Ok(new { success = true, message = "All notifications cleared." });
        }



    }
}
