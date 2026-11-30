using System.ComponentModel.DataAnnotations;

namespace CanteenX.API.DTOs.CanteenOwner
{
    public class CanteenMenuItemsResponseDto
    {
        public int CanteenId { get; set; }
        public string CanteenName { get; set; } = string.Empty;

        // KPI Stats
        public int TotalItemsCount { get; set; }
        public int AvailableItemsCount { get; set; }
        public int OutOfStockItemsCount { get; set; }

        // Pagination Metadata
        public int CurrentPage { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }

        // Paginated Menu Items
        public List<CanteenMenuItemDto> Items { get; set; } = new();
    }


    public class CanteenMenuItemDto
    {
        public int MenuItemId { get; set; }
        public int CanteenId { get; set; }
        public string ItemName { get; set; } = string.Empty;
        public string Price { get; set; } = "0";
        public decimal NumericPrice { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsAvailable { get; set; }
    }

    public class UpdateMenuItemDto
    {
        [Required]
        public string ItemName { get; set; } = string.Empty;

        [Required]
        public string Price { get; set; } = string.Empty;

        public bool IsAvailable { get; set; }

        public IFormFile? ImageFile { get; set; }
    }


}
