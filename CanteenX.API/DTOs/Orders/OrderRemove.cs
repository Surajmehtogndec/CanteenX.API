namespace CanteenX.API.DTOs.Orders
{
    public class OrderRemove
    {
        public int OrderId { get; set; }
        public Boolean IsActive { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }
}
