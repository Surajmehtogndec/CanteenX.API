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

    }
}
