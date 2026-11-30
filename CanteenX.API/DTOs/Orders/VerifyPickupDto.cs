namespace CanteenX.API.DTOs.Orders
{
    public class VerifyPickupRequestDto
    {
        public string PickupToken { get; set; } = string.Empty;
    }

    public class VerifyPickupResponseDto
    {
        public int OrderId { get; set; }
        public int CanteenOrderId { get; set; }
        public string CurrentStage { get; set; } = string.Empty;
        public DateTime PickedUpAt { get; set; }
    }
}
