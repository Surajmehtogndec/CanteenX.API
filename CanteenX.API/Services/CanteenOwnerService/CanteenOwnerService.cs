using CanteenX.API.Data;
using CanteenX.API.DTOs.CanteenOwner;
using CanteenX.API.Model;
using CanteenX.API.Services.CanteenOwnerService.Interface;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Org.BouncyCastle.Asn1.Ocsp;

namespace CanteenX.API.Services.CanteenOwnerService
{
    public class CanteenOwnerService : ICanteenOwnerService
    {
        private readonly CanteenxdbContext _context;
        private readonly IWebHostEnvironment _environment;

        

        public CanteenOwnerService(CanteenxdbContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
          
        }

        public async Task<int> GetCanteenIdByUserIdAsync(string userId)
        {
            // UserId ke basis par canteen fetch kar rahe hain
            var canteen = await _context.Canteens
                .AsNoTracking() // Performance ke liye kyunki hum sirf read kar rahe hain
                .FirstOrDefaultAsync(c => c.UserId == userId); // FK column name check kar lena

            // Agar canteen mil gayi toh uski ID bhejein, warna 0
            return canteen?.CanteenId ?? 0;
        }

        public async Task<bool> AddMenuItemAsync(AddMenuItemDto dto, CancellationToken cancellationToken)
        {
            try
            {
                bool canteenExists = await _context.Canteens
             .AnyAsync(c => c.CanteenId == dto.CanteenId, cancellationToken);

                if (!canteenExists)
                {
                    return false; // Canteen not found
                }
                // Handle image upload if provided
                string? imageUrl = null;
                if (dto.ImageUrl != null && dto.ImageUrl.Length > 0)
                {
                    const int maxFileSize = 5 * 1024 * 1024;
                    var allowedExtensions = new[]
                    {
                    ".jpg",
                    ".jpeg",
                    ".png"
                };
                    var extension = Path.GetExtension(dto.ImageUrl?.FileName)
                                         ?.ToLowerInvariant();

                    // Extension aur Size ek hi if-condition mein check karein
                    if (string.IsNullOrEmpty(extension) ||
                        !allowedExtensions.Contains(extension) ||
                        dto.ImageUrl?.Length > maxFileSize)
                    {
                        return false;
                    }
                    var uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads","items");
                    if (!Directory.Exists(uploadsFolder))
                    {
                        Directory.CreateDirectory(uploadsFolder);
                    }
                    // 1. Item Name ko sanitize karna (special characters aur spaces hatane ke liye)
                    var sanitizedItemName = string.IsNullOrWhiteSpace(dto.ItemName)
                        ? "menuitems"
                        : new string(dto.ItemName.Where(char.IsLetterOrDigit).ToArray()).ToLower();

                    // 2. Current Date aur Time
                    var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

                    // 3. ItemName, CanteenId, aur Timestamp ko combine karke unique file name banana
                    var fileName = $"{sanitizedItemName}_{dto.CanteenId}_{timestamp}{extension}";
                    var filepath = Path.Combine(uploadsFolder, fileName);
                    using (var stream = new FileStream(filepath, FileMode.Create))
                    {
                        await dto.ImageUrl!.CopyToAsync(stream);
                    }
                    imageUrl = $"/uploads/items/{fileName}";

                }
                // Create a new MenuItem entity
                var menuItem = new MenuItems
                {
                    CanteenId = dto.CanteenId,
                    ItemName = dto.ItemName.Trim(),
                    Price = dto.Price.Trim(),
                    ImageUrl = imageUrl,
                    IsAvailable = dto.IsAvailable
                };
                // Add the new menu item to the database
               await _context.MenuItems.AddAsync(menuItem);
                await _context.SaveChangesAsync(cancellationToken);
                return true; // Successfully added the menu item
            }
            catch (OperationCanceledException)
            {
                // Handle cancellation gracefully
                return false;
            }
            catch (Exception)
            {
                // Log the exception (you can use a logging framework here)
                // _logger.LogError(ex, "An error occurred while adding a menu item.");
                return false; // Indicate failure
            }
        }

        public async Task<CanteenProfileDto?> GetCanteenProfileDataAsync(string userId, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            var profile = await (from user in _context.Users.AsNoTracking()
                                 join canteen in _context.Canteens.AsNoTracking()
                                 on user.Id equals canteen.UserId
                                 where user.Id == userId
                                 select new CanteenProfileDto
                                 {
                                     Id = user.Id,                                                                                   
                                     Email = user.Email ?? string.Empty,
                                     PhoneNumber = user.PhoneNumber ?? string.Empty,


                                     CanteenId = canteen.CanteenId,
                                     CanteenName = canteen.CanteenName,
                                     ImageUrl = canteen.ImageUrl ?? string.Empty,
                                     IsActive = canteen.IsActive ?? false

                                 }).FirstOrDefaultAsync(cancellationToken);

            return profile;
        }


        public async Task<CanteenOwnerDashboardDto?> GetDashboardAsync(string ownerUserId,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            int canteenId = canteen.CanteenId;

            static decimal ParseAmount(object? value) =>
                value != null && decimal.TryParse(
                    value.ToString(),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount)
                    ? amount
                    : 0m;

            // IST (UTC + 5:30) ke hisaab se aaj ki start timing
            var nowUtc = DateTime.UtcNow;
            var todayIst = nowUtc.AddMinutes(330).Date;
            var todayStartUtc = todayIst.AddMinutes(-330);

            // 1. Menu stats
            var menuStats = await _context.MenuItems
                .AsNoTracking()
                .Where(m => m.CanteenId == canteenId)
                .Select(m => new { IsAvailable = m.IsAvailable == true })
                .ToListAsync(cancellationToken);

            int totalMenuItems = menuStats.Count;
            int availableMenuItems = menuStats.Count(m => m.IsAvailable);

            // 2. Paid & Active CanteenOrders (Subtotal string hone ki wajah se C# mein parse/sum kiya hai)
            var paidOrders = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.CanteenId == canteenId
                          && co.Order.IsActive
                          && co.Order.PaymentStatus == "Paid")
                .Select(co => new
                {
                    co.Subtotal,
                    co.CreatedAt
                })
                .ToListAsync(cancellationToken);

            decimal totalRevenue = paidOrders.Sum(co => ParseAmount(co.Subtotal));
            decimal todayRevenue = paidOrders
                .Where(co => co.CreatedAt >= todayStartUtc)
                .Sum(co => ParseAmount(co.Subtotal));
            int todayOrdersCount = paidOrders.Count(co => co.CreatedAt >= todayStartUtc);

            // 3. Live Kitchen & Ready Queue (Order Placed / Preparing / Ready)
            var liveTrackings = await _context.OrderTrackings
                .AsNoTracking()
                .Where(t => t.CanteenOrder.CanteenId == canteenId
                         && t.Order.IsActive
                         && t.Order.PaymentStatus == "Paid"
                         && t.CurrentStage != "Picked Up")
                .OrderBy(t => t.PlacedAt)
                .Select(t => new
                {
                    t.OrderId,
                    t.CanteenOrderId,
                    t.CanteenOrder.Subtotal,
                    t.CurrentStage,
                    t.PlacedAt,
                    t.EstimatedReadyAt,
                    Items = t.CanteenOrder.OrderItems.Select(oi => new
                    {
                        oi.ItemName,
                        oi.Quantity
                    }).ToList()
                })
                .ToListAsync(cancellationToken);

            var liveOrders = liveTrackings.Select(t => new DashboardLiveOrderDto
            {
                OrderId = t.OrderId,
                CanteenOrderId = t.CanteenOrderId,
                SubTotal = ParseAmount(t.Subtotal),
                CurrentStage = t.CurrentStage,
                PlacedAt = t.PlacedAt,
                EstimatedReadyAt = t.EstimatedReadyAt,
                TotalQuantity = t.Items.Sum(i => i.Quantity),
                ItemsSummary = string.Join(", ", t.Items.Select(i => $"{i.ItemName} x{i.Quantity}"))
            }).ToList();

            // 4. Top 5 Selling Items
            var paidOrderItems = await _context.OrderItems
                .AsNoTracking()
                .Where(oi => oi.CanteenOrder.CanteenId == canteenId
                          && oi.CanteenOrder.Order.IsActive
                          && oi.CanteenOrder.Order.PaymentStatus == "Paid")
                .Select(oi => new
                {
                    oi.MenuItemId,
                    oi.ItemName,
                    oi.Quantity,
                    oi.SubTotal
                })
                .ToListAsync(cancellationToken);

            var topSellingItems = paidOrderItems
                .GroupBy(oi => new { oi.MenuItemId, oi.ItemName })
                .Select(g => new TopSellingItemDto
                {
                    MenuItemId = g.Key.MenuItemId,
                    ItemName = g.Key.ItemName,
                    TotalSoldQty = g.Sum(x => x.Quantity),
                    TotalRevenue = g.Sum(x => ParseAmount(x.SubTotal))
                })
                .OrderByDescending(x => x.TotalSoldQty)
                .Take(5)
                .ToList();

            // 5. Recent 8 Orders
            var recentTrackingRows = await _context.OrderTrackings
                .AsNoTracking()
                .Where(t => t.CanteenOrder.CanteenId == canteenId
                         && t.Order.IsActive
                         && t.Order.PaymentStatus == "Paid")
                .OrderByDescending(t => t.PlacedAt)
                .Take(8)
                .Select(t => new
                {
                    t.OrderId,
                    t.CanteenOrderId,
                    ItemCount = t.CanteenOrder.OrderItems.Sum(i => i.Quantity),
                    t.CanteenOrder.Subtotal,
                    t.CurrentStage,
                    t.PlacedAt
                })
                .ToListAsync(cancellationToken);

            var recentOrders = recentTrackingRows.Select(t => new DashboardRecentOrderDto
            {
                OrderId = t.OrderId,
                CanteenOrderId = t.CanteenOrderId,
                ItemCount = t.ItemCount,
                SubTotal = ParseAmount(t.Subtotal),
                CurrentStage = t.CurrentStage,
                CreatedAt = t.PlacedAt
            }).ToList();

            return new CanteenOwnerDashboardDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                IsActive = canteen.IsActive ?? false,
                TodayRevenue = todayRevenue,
                TotalRevenue = totalRevenue,
                TodayOrdersCount = todayOrdersCount,
                ActiveOrdersCount = liveOrders.Count,
                ReadyForPickupCount = liveOrders.Count(o => o.CurrentStage == "Ready"),
                TotalMenuItems = totalMenuItems,
                AvailableMenuItems = availableMenuItems,
                LiveOrders = liveOrders,
                TopSellingItems = topSellingItems,
                RecentOrders = recentOrders
            };
        }


        public async Task<CanteenTransactionsResponseDto?> GetTransactionsAsync(
            string ownerUserId,
            string? paymentStatus = null,
            string? search = null,
            int page = 1,
            int pageSize = 10,
            CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 5000);

            static decimal ParseAmount(string? value) =>
                !string.IsNullOrWhiteSpace(value) && decimal.TryParse(
                    value,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount)
                    ? amount
                    : 0m;

            // 1. Summary KPIs
            var todayStartUtc = DateTime.UtcNow.AddMinutes(330).Date.AddMinutes(-330);

            var summaryRows = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.CanteenId == canteen.CanteenId && co.Order.IsActive)
                .Select(co => new
                {
                    co.Subtotal,
                    co.CreatedAt,
                    co.Order.PaymentStatus
                })
                .ToListAsync(cancellationToken);

            decimal totalPaid = summaryRows
                .Where(r => string.Equals(r.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                .Sum(r => ParseAmount(r.Subtotal));

            decimal todayPaid = summaryRows
                .Where(r => string.Equals(r.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase)
                         && r.CreatedAt >= todayStartUtc)
                .Sum(r => ParseAmount(r.Subtotal));

            decimal pendingAmount = summaryRows
                .Where(r => string.Equals(r.PaymentStatus, "Pending", StringComparison.OrdinalIgnoreCase))

                .Sum(r => ParseAmount(r.Subtotal));

            // 2. Filtered Query
            var query = _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.CanteenId == canteen.CanteenId);

            if (!string.IsNullOrWhiteSpace(paymentStatus) &&
                !paymentStatus.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var status = paymentStatus.Trim();
                query = query.Where(co => co.Order.PaymentStatus == status);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var numericIdText = term.TrimStart('#');
                bool isNumeric = int.TryParse(numericIdText, out int parsedOrderId);

                query = query.Where(co =>
                    (isNumeric && (co.OrderId == parsedOrderId || co.CanteenOrderId == parsedOrderId)) ||
                    co.OrderItems.Any(oi => oi.ItemName.Contains(term)) ||
                    co.Order.Payments.Any(p =>
                        (p.RazorpayPaymentId != null && p.RazorpayPaymentId.Contains(term)) ||
                        (p.RazorPayOrderId != null && p.RazorPayOrderId.Contains(term))));
            }

            // 3. Pagination Metadata
            int totalRecords = await query.CountAsync(cancellationToken);
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalRecords / (double)pageSize));
            if (page > totalPages) page = totalPages;

            // 4. Current Page Records
            var pagedRows = await query
                .OrderByDescending(co => co.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(co => new
                {
                    co.CanteenOrderId,
                    co.OrderId,
                    co.Subtotal,
                    co.CreatedAt,
                    OrderPaymentStatus = co.Order.PaymentStatus,
                    co.OrderStatus,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null,
                    Items = co.OrderItems.Select(oi => new
                    {
                        oi.ItemName,
                        oi.Quantity
                    }).ToList(),
                    Payments = co.Order.Payments.Select(p => new
                    {
                        p.PaymentId,
                        p.Provider,
                        p.RazorPayOrderId,
                        p.RazorpayPaymentId,
                        p.PaymentMethod,
                        p.CreatedAt
                    }).ToList()
                })
                .ToListAsync(cancellationToken);

            var transactions = pagedRows.Select(r =>
            {
                var latestPay = r.Payments
                    .OrderByDescending(p => p.PaymentId)
                    .FirstOrDefault();

                var txnRef = !string.IsNullOrWhiteSpace(latestPay?.RazorpayPaymentId)
                    ? latestPay.RazorpayPaymentId
                    : !string.IsNullOrWhiteSpace(latestPay?.RazorPayOrderId)
                        ? latestPay.RazorPayOrderId
                        : $"TXN-{r.OrderId}-{r.CanteenOrderId}";

                return new CanteenTransactionItemDto
                {
                    CanteenOrderId = r.CanteenOrderId,
                    OrderId = r.OrderId,
                    TransactionRef = txnRef,
                    RazorpayPaymentId = latestPay?.RazorpayPaymentId,
                    RazorPayOrderId = latestPay?.RazorPayOrderId,
                    Provider = latestPay?.Provider ?? "Razorpay",
                    PaymentMethod = latestPay?.PaymentMethod,
                    ItemsSummary = string.Join(", ", r.Items.Select(i => $"{i.ItemName} x{i.Quantity}")),
                    TotalItems = r.Items.Sum(i => i.Quantity),
                    Amount = ParseAmount(r.Subtotal),
                    PaymentStatus = r.OrderPaymentStatus,
                    OrderStage = !string.IsNullOrWhiteSpace(r.TrackingStage) ? r.TrackingStage : r.OrderStatus,
                    CreatedAt = latestPay?.CreatedAt ?? r.CreatedAt
                };
            }).ToList();

            return new CanteenTransactionsResponseDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                TotalPaidAmount = totalPaid,
                TodayPaidAmount = todayPaid,
                PendingAmount = pendingAmount,
                TotalTransactionsCount = summaryRows.Count,
                CurrentPage = page,
                PageSize = pageSize,
                TotalRecords = totalRecords,
                TotalPages = totalPages,
                Transactions = transactions
            };
        }

    }
}
