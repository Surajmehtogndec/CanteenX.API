namespace CanteenX.API.Model
{
    public class OrderTracking
    {
        public int TrackingId { get; set; }

        public int OrderId { get; set; }

        public int CanteenOrderId { get; set; }

        public string CurrentStage { get; set; } = "Order Placed";

        public DateTime EstimatedReadyAt { get; set; }

        public DateTime PlacedAt { get; set; }

        public DateTime? PreparingAt { get; set; }

        public DateTime? ReadyAt { get; set; }

        public DateTime? PickedUpAt { get; set; }

        public DateTime UpdatedAt { get; set; }
        public string? PickupToken { get; set; }

        // Navigation Properties
        public virtual Order Order { get; set; } = null!;

        public virtual CanteenOrder CanteenOrder { get; set; } = null!;
    }
}
