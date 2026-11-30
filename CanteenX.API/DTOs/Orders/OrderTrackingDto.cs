namespace CanteenX.API.DTOs.Orders
{
    public class OrderTrackingDto
    {
        public int TrackingId { get; set; }
        public int OrderId { get; set; }
        public int CanteenOrderId { get; set; }
        public string CurrentStage { get; set; } = "Order Placed";
        public DateTime EstimatedReadyAt { get; set; }
        public DateTime PlacedAt { get; set; }
        public DateTime? PreparingAt { get; set; }
        public string? PickupToken { get; set; }
        public DateTime? ReadyAt { get; set; }
        public DateTime? PickedUpAt { get; set; }
    }
}
