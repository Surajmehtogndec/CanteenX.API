using System.ComponentModel.DataAnnotations;

namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenNotificationsResponseDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public int UnreadCount { get; set; }
        public int TotalThreadsCount { get; set; }
        public List<NotificationThreadDto> Threads { get; set; } = new();
    }

    public class NotificationThreadDto
    {
        public int NotificationId { get; set; }
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
        public string SenderRole { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<NotificationReplyDto> Replies { get; set; } = new();
    }
    public class NotificationReplyDto
    {
        public int NotificationId { get; set; }
        public string SenderRole { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class OwnerSendMessageDto
    {
        [Required]
        [MaxLength(150)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(2000)]
        public string Message { get; set; } = string.Empty;
    }
    public class AdminSendNotificationDto
    {
        [Required]
        public int CanteenId { get; set; }

        [Required]
        [MaxLength(150)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(2000)]
        public string Message { get; set; } = string.Empty;
    }
    public class ReplyNotificationDto
    {
        [Required]
        [MaxLength(2000)]
        public string Message { get; set; } = string.Empty;
    }

    public class CanteenDropdownDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;
    }






}
