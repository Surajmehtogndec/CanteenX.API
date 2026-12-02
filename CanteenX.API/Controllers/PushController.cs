using CanteenX.API.Services.Push;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CanteenX.API.Controllers
{
    [Route("api/admin")]
    [Route("api/[controller]")]
    public class PushController : Controller
    {
        private readonly IWebPushNotificationService _pushService;

        public PushController(IWebPushNotificationService pushService)
        {
            _pushService = pushService;
        }

        [HttpPost("subscribe")]
        public async Task<IActionResult> Subscribe(
            [FromBody] PushSubscriptionRequestDto dto,
            CancellationToken cancellationToken)
        {
            if (dto == null || string.IsNullOrWhiteSpace(dto.Endpoint) || dto.Keys == null)
                return BadRequest(new { success = false, message = "Invalid push subscription payload." });

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized(new { success = false, message = "User not authenticated." });

            await _pushService.SaveSubscriptionAsync(
                userId,
                dto.Endpoint,
                dto.Keys.P256dh,
                dto.Keys.Auth,
                cancellationToken);

            return Ok(new { success = true, message = "Push subscription saved." });
        }

        public class PushSubscriptionRequestDto
        {
            public string Endpoint { get; set; } = string.Empty;
            public PushSubscriptionKeysDto? Keys { get; set; }
        }
        public class PushSubscriptionKeysDto
        {
            public string P256dh { get; set; } = string.Empty;
            public string Auth { get; set; } = string.Empty;
        }

    }
}
