using System.ComponentModel.DataAnnotations;

namespace CanteenX.API.DTOs.Admin
{
    public class ForceOrderStageDto
    {
        [Required]
        public int CanteenOrderId { get; set; }

        [Required]
        public string NewStage { get; set; } = string.Empty; // Order Placed, Preparing, Ready, Picked Up, Cancelled
    }

    public class ReconcilePaymentDto
    {
        [Required]
        public int OrderId { get; set; }

        [Required]
        public string PaymentStatus { get; set; } = "Paid"; // Paid, Pending, Failed, Refunded

        [MaxLength(120)]
        public string? TransactionReference { get; set; }
    }


    public class AdminForceResetPasswordDto
    {
        [Required]
        public string UserIdentifier { get; set; } = string.Empty; // Email or UserId

        [Required]
        [MinLength(6)]
        public string NewPassword { get; set; } = string.Empty;
    }




}
