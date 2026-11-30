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
        private readonly UserManager<ApplicationUser> _userManager;

        

        public CanteenOwnerService(CanteenxdbContext context, IWebHostEnvironment environment, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _environment = environment;
            _userManager = userManager;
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


        public async Task<CanteenTransactionsResponseDto?> GetTransactionsAsync(string ownerUserId,string? paymentStatus = null,string? search = null,int page = 1,int pageSize = 10,CancellationToken cancellationToken = default)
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
                .Where(co => co.CanteenId == canteen.CanteenId && co.Order.IsActive);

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


        public async Task<CanteenOrderHistoryResponseDto?> GetOrderHistoryAsync(string ownerUserId,string? stage = null,string? search = null,int page = 1,int pageSize = 10,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 100);

            static decimal ParseAmount(string? value) =>
                !string.IsNullOrWhiteSpace(value) && decimal.TryParse(
                    value,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount)
                    ? amount
                    : 0m;

            // Sirf confirmed / paid orders ko Order History mein include karein
            var baseQuery = _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.CanteenId == canteen.CanteenId
                         );

          
            var todayStartUtc = DateTime.UtcNow.AddMinutes(330).Date.AddMinutes(-330);

            // 1. Overall KPI Summary
            var summaryRows = await baseQuery
                
                .Select(co => new
                {
                    co.Subtotal,
                    co.CreatedAt,
                    co.OrderStatus,
                    co.Order.PaymentStatus,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null
                })
                .ToListAsync(cancellationToken);

            int totalOrdersCount = summaryRows.Count;
            int pickedUpCount = summaryRows.Count(r =>
                string.Equals(r.TrackingStage ?? r.OrderStatus, "Picked Up", StringComparison.OrdinalIgnoreCase));
            int inProgressCount = summaryRows.Count(r =>
            {
                var st = r.TrackingStage ?? r.OrderStatus;
                return st == "Order Placed" || st == "Preparing" || st == "Ready" || st == "Confirmed";
            });
            decimal totalOrderValue = summaryRows
                .Where(r =>
                {
                    var stage = r.TrackingStage ?? r.OrderStatus;
                    bool isConfirmed = string.Equals(r.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase)
                                       && !string.Equals(stage, "Pending", StringComparison.OrdinalIgnoreCase)
                                       && !string.Equals(stage, "Cancelled", StringComparison.OrdinalIgnoreCase);

                    return r.CreatedAt >= todayStartUtc && isConfirmed;
                }).Sum(r => ParseAmount(r.Subtotal));

            // 2. Stage & Search Filters
            var query = baseQuery;

            if (!string.IsNullOrWhiteSpace(stage) &&
                !stage.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var targetStage = stage.Trim();
                query = query.Where(co =>
                    (co.OrderTracking != null && co.OrderTracking.CurrentStage == targetStage) ||
                    (co.OrderTracking == null && co.OrderStatus == targetStage));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var numericIdText = term.TrimStart('#');
                bool isNumeric = int.TryParse(numericIdText, out int parsedId);

                query = query.Where(co =>
                    (isNumeric && (co.OrderId == parsedId || co.CanteenOrderId == parsedId)) ||
                    co.OrderItems.Any(oi => oi.ItemName.Contains(term)) ||
                    (co.Order.User.FullName != null && co.Order.User.FullName.Contains(term)) ||
                    (co.Order.User.UserName != null && co.Order.User.UserName.Contains(term)) ||
                    (co.Order.User.Email != null && co.Order.User.Email.Contains(term)));
            }

            // 3. Pagination Metadata
            int totalRecords = await query.CountAsync(cancellationToken);
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalRecords / (double)pageSize));
            if (page > totalPages) page = totalPages;

            // 4. Current Page Data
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
                    co.OrderStatus,
                    co.Order.PaymentStatus,
                    FullName = co.Order.User.FullName,
                    UserName = co.Order.User.UserName,
                    UserEmail = co.Order.User.Email,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null,
                    PlacedAt = co.OrderTracking != null ? (DateTime?)co.OrderTracking.PlacedAt : null,
                    EstimatedReadyAt = co.OrderTracking != null ? (DateTime?)co.OrderTracking.EstimatedReadyAt : null,
                    Items = co.OrderItems.Select(oi => new
                    {
                        oi.MenuItemId,
                        oi.ItemName,
                        oi.Quantity,
                        oi.UnitPrice,
                        oi.SubTotal
                    }).ToList()
                })
                .ToListAsync(cancellationToken);

            var orders = pagedRows.Select(r =>
            {
                var lineItems = r.Items.Select(i => new OrderHistoryLineItemDto
                {
                    MenuItemId = i.MenuItemId,
                    ItemName = i.ItemName,
                    Quantity = i.Quantity,
                    UnitPrice = ParseAmount(i.UnitPrice),
                    SubTotal = ParseAmount(i.SubTotal)
                }).ToList();

                var customerDisplay = !string.IsNullOrWhiteSpace(r.FullName)
                    ? r.FullName
                    :!string.IsNullOrWhiteSpace(r.UserName)
                    ? r.UserEmail!.Split('@')[0]
                    : (r.UserName ?? "Student");

                return new CanteenOrderHistoryItemDto
                {
                    CanteenOrderId = r.CanteenOrderId,
                    OrderId = r.OrderId,
                    CustomerName = customerDisplay,
                    CustomerEmail = r.UserEmail,
                    ItemsSummary = string.Join(", ", lineItems.Select(i => $"{i.ItemName} x{i.Quantity}")),
                    TotalQuantity = lineItems.Sum(i => i.Quantity),
                    SubTotal = ParseAmount(r.Subtotal),
                    PaymentStatus = r.PaymentStatus,
                    CurrentStage = !string.IsNullOrWhiteSpace(r.TrackingStage) ? r.TrackingStage : r.OrderStatus,
                    PlacedAt = r.PlacedAt ?? r.CreatedAt,
                    EstimatedReadyAt = r.EstimatedReadyAt,
                    Items = lineItems
                };
            }).ToList();

            return new CanteenOrderHistoryResponseDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                TotalOrdersCount = totalOrdersCount,
                PickedUpCount = pickedUpCount,
                InProgressCount = inProgressCount,
                TotalOrderValue = totalOrderValue,
                CurrentPage = page,
                PageSize = pageSize,
                TotalRecords = totalRecords,
                TotalPages = totalPages,
                Orders = orders
            };
        }


        public async Task<CanteenMenuItemsResponseDto?> GetAllMenuItemsAsync( string ownerUserId,string? availability = null,string? search = null,int page = 1,int pageSize = 10,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 100);

            static decimal ParsePrice(string? val) =>
                !string.IsNullOrWhiteSpace(val) && decimal.TryParse(
                    val,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var p)
                    ? p
                    : 0m;

            var baseQuery = _context.MenuItems
                .AsNoTracking()
                .Where(m => m.CanteenId == canteen.CanteenId);

            // 1. Overall KPI Counts
            var allFlags = await baseQuery
                .Select(m => m.IsAvailable == true)
                .ToListAsync(cancellationToken);

            int totalItemsCount = allFlags.Count;
            int availableItemsCount = allFlags.Count(x => x);
            int outOfStockItemsCount = totalItemsCount - availableItemsCount;

            // 2. Availability & Search Filters
            var query = baseQuery;

            if (!string.IsNullOrWhiteSpace(availability) &&
                !availability.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (availability.Equals("Available", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(m => m.IsAvailable == true);
                else if (availability.Equals("OutOfStock", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(m => m.IsAvailable != true);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var numericText = term.TrimStart('#');
                bool isId = int.TryParse(numericText, out int parsedId);

                query = query.Where(m =>
                    (isId && m.MenuItemId == parsedId) ||
                    m.ItemName.Contains(term) ||
                    m.Price.Contains(term));
            }

            // 3. Pagination Metadata
            int totalRecords = await query.CountAsync(cancellationToken);
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalRecords / (double)pageSize));
            if (page > totalPages) page = totalPages;

            // 4. Current Page Items
            var rows = await query
                .OrderByDescending(m => m.MenuItemId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(m => new
                {
                    m.MenuItemId,
                    m.CanteenId,
                    m.ItemName,
                    m.Price,
                    m.ImageUrl,
                    IsAvailable = m.IsAvailable == true
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(m => new CanteenMenuItemDto
            {
                MenuItemId = m.MenuItemId,
                CanteenId = m.CanteenId,
                ItemName = m.ItemName,
                Price = m.Price,
                NumericPrice = ParsePrice(m.Price),
                ImageUrl = m.ImageUrl,
                IsAvailable = m.IsAvailable
            }).ToList();

            return new CanteenMenuItemsResponseDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                TotalItemsCount = totalItemsCount,
                AvailableItemsCount = availableItemsCount,
                OutOfStockItemsCount = outOfStockItemsCount,
                CurrentPage = page,
                PageSize = pageSize,
                TotalRecords = totalRecords,
                TotalPages = totalPages,
                Items = items
            };
        }

        public async Task<(bool Success, string Message)> UpdateMenuItemAsync(string ownerUserId,int menuItemId,UpdateMenuItemDto dto,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return (false, "Canteen profile not found.");

            var menuItem = await _context.MenuItems
                .FirstOrDefaultAsync(m => m.MenuItemId == menuItemId && m.CanteenId == canteen.CanteenId, cancellationToken);

            if (menuItem == null)
                return (false, "Menu item not found or access denied.");

            // Agar nayi image upload hui hai toh validate karke save karein
            if (dto.ImageFile != null && dto.ImageFile.Length > 0)
            {
                const int maxFileSize = 5 * 1024 * 1024;
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                var extension = Path.GetExtension(dto.ImageFile.FileName)?.ToLowerInvariant();

                if (string.IsNullOrEmpty(extension) ||
                    !allowedExtensions.Contains(extension) ||
                    dto.ImageFile.Length > maxFileSize)
                {
                    return (false, "Invalid image file. Only JPG, PNG, or WEBP up to 5MB are allowed.");
                }

                var uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads", "items");
                if (!Directory.Exists(uploadsFolder))
                    Directory.CreateDirectory(uploadsFolder);

                var sanitizedName = string.IsNullOrWhiteSpace(dto.ItemName)
                    ? "menuitem"
                    : new string(dto.ItemName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

                var fileName = $"{sanitizedName}_{canteen.CanteenId}_{DateTime.Now:yyyyMMdd_HHmmss}{extension}";
                var filePath = Path.Combine(uploadsFolder, fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await dto.ImageFile.CopyToAsync(stream, cancellationToken);
                }

                // Purani image file delete karein
                if (!string.IsNullOrWhiteSpace(menuItem.ImageUrl) &&
                    menuItem.ImageUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
                {
                    var oldPath = Path.Combine(_environment.WebRootPath, menuItem.ImageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(oldPath))
                        File.Delete(oldPath);
                }

                menuItem.ImageUrl = $"/uploads/items/{fileName}";
            }

            menuItem.ItemName = dto.ItemName.Trim();
            menuItem.Price = dto.Price.Trim();
            menuItem.IsAvailable = dto.IsAvailable;

            await _context.SaveChangesAsync(cancellationToken);
            return (true, "Menu item updated successfully.");
        }



        public async Task<(bool Success, string Message)> DeleteMenuItemAsync(string ownerUserId,int menuItemId,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return (false, "Canteen profile not found.");

            var menuItem = await _context.MenuItems
                .FirstOrDefaultAsync(m => m.MenuItemId == menuItemId && m.CanteenId == canteen.CanteenId, cancellationToken);

            if (menuItem == null)
                return (false, "Menu item not found or access denied.");

            // Check karein ki item pehle kisi order mein use toh nahi hua hai
            bool hasOrders = await _context.OrderItems
                .AnyAsync(oi => oi.MenuItemId == menuItemId, cancellationToken);

            if (hasOrders)
            {
                return (false, "Cannot delete this item because students have already ordered it. Mark it as 'Out of Stock' instead.");
            }

            var imageUrl = menuItem.ImageUrl;
            _context.MenuItems.Remove(menuItem);
            await _context.SaveChangesAsync(cancellationToken);

            // Physical image cleanup
            if (!string.IsNullOrWhiteSpace(imageUrl) &&
                imageUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
            {
                var filePath = Path.Combine(_environment.WebRootPath, imageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(filePath))
                    File.Delete(filePath);
            }

            return (true, "Menu item deleted successfully.");
        }


        public async Task<CanteenMonthlyReportDto?> GetMonthlyReportAsync(string ownerUserId,int? year = null,int? month = null,CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            static decimal ParseAmount(string? value) =>
                !string.IsNullOrWhiteSpace(value) && decimal.TryParse(
                    value,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount)
                    ? amount
                    : 0m;

            var nowIst = DateTime.UtcNow.AddMinutes(330);
            int targetYear = year.HasValue && year.Value >= 2020 && year.Value <= 2100 ? year.Value : nowIst.Year;
            int targetMonth = month.HasValue && month.Value >= 1 && month.Value <= 12 ? month.Value : nowIst.Month;

            var monthStartIst = new DateTime(targetYear, targetMonth, 1);
            var nextMonthStartIst = monthStartIst.AddMonths(1);
            var prevMonthStartIst = monthStartIst.AddMonths(-1);

            var monthStartUtc = monthStartIst.AddMinutes(-330);
            var nextMonthStartUtc = nextMonthStartIst.AddMinutes(-330);
            var prevMonthStartUtc = prevMonthStartIst.AddMinutes(-330);

            // Current aur Previous dono mahine ka data ek hi query mein fetch karein
            var rawOrders = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.CanteenId == canteen.CanteenId
                          && co.CreatedAt >= prevMonthStartUtc
                          && co.CreatedAt < nextMonthStartUtc)
                .Select(co => new
                {
                    co.CanteenOrderId,
                    co.OrderId,
                    co.Subtotal,
                    co.CreatedAt,
                    OrderPaymentStatus = co.Order.PaymentStatus,
                    Items = co.OrderItems.Select(oi => new
                    {
                        oi.MenuItemId,
                        oi.ItemName,
                        oi.Quantity,
                        oi.SubTotal
                    }).ToList(),
                    Payments = co.Order.Payments.Select(p => new
                    {
                        p.PaymentId,
                        p.Provider,
                        p.PaymentMethod
                    }).ToList()
                })
                .ToListAsync(cancellationToken);

            var prevMonthPaid = rawOrders
                .Where(o => o.CreatedAt < monthStartUtc
                         && string.Equals(o.OrderPaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var currentMonthAll = rawOrders
                .Where(o => o.CreatedAt >= monthStartUtc)
                .ToList();

            var currentMonthPaid = currentMonthAll
                .Where(o => string.Equals(o.OrderPaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                .ToList();

            decimal totalRevenue = currentMonthPaid.Sum(o => ParseAmount(o.Subtotal));
            decimal prevRevenue = prevMonthPaid.Sum(o => ParseAmount(o.Subtotal));

            decimal growthPercent = prevRevenue > 0
                ? Math.Round(((totalRevenue - prevRevenue) / prevRevenue) * 100m, 1)
                : (totalRevenue > 0 ? 100m : 0m);

            int paidOrdersCount = currentMonthPaid.Count;
            int pendingOrFailedCount = currentMonthAll.Count - paidOrdersCount;
            int totalItemsSold = currentMonthPaid.Sum(o => o.Items.Sum(i => i.Quantity));
            decimal avgOrderValue = paidOrdersCount > 0 ? Math.Round(totalRevenue / paidOrdersCount, 2) : 0m;

            // 1. Day-by-day stats (1 se month ke last day tak)
            int daysInMonth = DateTime.DaysInMonth(targetYear, targetMonth);
            var paidByIstDay = currentMonthPaid
                .GroupBy(o => o.CreatedAt.AddMinutes(330).Day)
                .ToDictionary(g => g.Key, g => g.ToList());

            var dailyStats = new List<MonthlyDailyStatDto>(daysInMonth);
            for (int d = 1; d <= daysInMonth; d++)
            {
                var dateObj = new DateTime(targetYear, targetMonth, d);
                paidByIstDay.TryGetValue(d, out var dayOrders);

                dailyStats.Add(new MonthlyDailyStatDto
                {
                    Day = d,
                    DateLabel = dateObj.ToString("dd MMM"),
                    FullDate = dateObj.ToString("dd MMM yyyy (ddd)"),
                    PaidOrdersCount = dayOrders?.Count ?? 0,
                    ItemsSold = dayOrders?.Sum(x => x.Items.Sum(i => i.Quantity)) ?? 0,
                    Revenue = dayOrders?.Sum(x => ParseAmount(x.Subtotal)) ?? 0m
                });
            }

            var peakDay = dailyStats
                .OrderByDescending(d => d.Revenue)
                .FirstOrDefault(d => d.Revenue > 0);

            // 2. Top 5 Selling Items of the Month
            var topItems = currentMonthPaid
                .SelectMany(o => o.Items)
                .GroupBy(i => new { i.MenuItemId, i.ItemName })
                .Select(g =>
                {
                    decimal itemRev = g.Sum(x => ParseAmount(x.SubTotal));
                    return new MonthlyTopItemDto
                    {
                        MenuItemId = g.Key.MenuItemId,
                        ItemName = g.Key.ItemName,
                        TotalSoldQty = g.Sum(x => x.Quantity),
                        TotalRevenue = itemRev,
                        RevenueSharePercent = totalRevenue > 0 ? Math.Round((itemRev / totalRevenue) * 100m, 1) : 0m
                    };
                })
                .OrderByDescending(x => x.TotalSoldQty)
                .ThenByDescending(x => x.TotalRevenue)
                .Take(5)
                .ToList();

            // 3. Payment Method Breakdown
            var paymentMethods = currentMonthPaid
                .Select(o =>
                {
                    var pay = o.Payments.OrderByDescending(p => p.PaymentId).FirstOrDefault();
                    var method = !string.IsNullOrWhiteSpace(pay?.PaymentMethod)
                        ? pay.PaymentMethod.ToUpperInvariant()
                        : (pay?.Provider ?? "RAZORPAY").ToUpperInvariant();

                    return new { Method = method, Amount = ParseAmount(o.Subtotal) };
                })
                .GroupBy(x => x.Method)
                .Select(g => new MonthlyPaymentMethodDto
                {
                    Method = g.Key,
                    OrdersCount = g.Count(),
                    TotalAmount = g.Sum(x => x.Amount)
                })
                .OrderByDescending(x => x.TotalAmount)
                .ToList();

            return new CanteenMonthlyReportDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                Year = targetYear,
                Month = targetMonth,
                MonthName = monthStartIst.ToString("MMMM yyyy"),
                TotalRevenue = totalRevenue,
                PreviousMonthRevenue = prevRevenue,
                RevenueGrowthPercent = growthPercent,
                PaidOrdersCount = paidOrdersCount,
                PendingOrFailedOrdersCount = pendingOrFailedCount,
                TotalItemsSold = totalItemsSold,
                AverageOrderValue = avgOrderValue,
                PeakDayLabel = peakDay?.DateLabel ?? "No sales yet",
                PeakDayRevenue = peakDay?.Revenue ?? 0m,
                DailyStats = dailyStats,
                TopItems = topItems,
                PaymentMethods = paymentMethods
            };
        }


        public async Task<CanteenOwnerMyProfileDto?> GetFullProfileAsync(
    string ownerUserId,
    CancellationToken cancellationToken = default)
        {
            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == ownerUserId, cancellationToken);

            if (user == null)
                return null;

            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return null;

            int totalMenuItems = await _context.MenuItems
                .AsNoTracking()
                .CountAsync(m => m.CanteenId == canteen.CanteenId, cancellationToken);

            return new CanteenOwnerMyProfileDto
            {
                UserId = user.Id,
                FullName = user.FullName ?? string.Empty,
                UserName = user.UserName ?? string.Empty,
                Email = user.Email ?? string.Empty,
                PhoneNumber = user.PhoneNumber ?? string.Empty,
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                Location = canteen.Location,
                Description = canteen.Description,
                ImageUrl = canteen.ImageUrl,
                IsActive = canteen.IsActive ?? false,
                CreatedAt = canteen.CreatedAt,
                TotalMenuItems = totalMenuItems
            };
        }

        public async Task<(bool Success, string Message, string? NewImageUrl)> UpdateProfileAsync(string ownerUserId,UpdateCanteenOwnerProfileDto dto,CancellationToken cancellationToken = default)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.Id == ownerUserId, cancellationToken);

            if (user == null)
                return (false, "Owner user account not found.", null);

            var canteen = await _context.Canteens
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return (false, "Canteen record not found.", null);

            // Optional Canteen Image Upload
            if (dto.ImageFile != null && dto.ImageFile.Length > 0)
            {
                const int maxFileSize = 5 * 1024 * 1024;
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
                var extension = Path.GetExtension(dto.ImageFile.FileName)?.ToLowerInvariant();

                if (string.IsNullOrEmpty(extension) ||
                    !allowedExtensions.Contains(extension) ||
                    dto.ImageFile.Length > maxFileSize)
                {
                    return (false, "Invalid image. Only JPG, PNG, or WEBP up to 5MB are allowed.", canteen.ImageUrl);
                }

                var uploadsFolder = Path.Combine(_environment.WebRootPath, "uploads", "canteens");
                if (!Directory.Exists(uploadsFolder))
                    Directory.CreateDirectory(uploadsFolder);

                var sanitizedName = string.IsNullOrWhiteSpace(dto.CanteenName)
                    ? "canteen"
                    : new string(dto.CanteenName.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

                var fileName = $"{sanitizedName}_{canteen.CanteenId}_{DateTime.Now:yyyyMMdd_HHmmss}{extension}";
                var filePath = Path.Combine(uploadsFolder, fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await dto.ImageFile.CopyToAsync(stream, cancellationToken);
                }

                // Purani uploaded image delete karein
                if (!string.IsNullOrWhiteSpace(canteen.ImageUrl) &&
                    canteen.ImageUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
                {
                    var oldPath = Path.Combine(
                        _environment.WebRootPath,
                        canteen.ImageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(oldPath))
                        File.Delete(oldPath);
                }

                canteen.ImageUrl = $"/uploads/canteens/{fileName}";
            }

            // Update User fields
            user.FullName = dto.FullName.Trim();
            user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim();

            // Update Canteen fields
            canteen.CanteenName = dto.CanteenName.Trim();
            canteen.Location = string.IsNullOrWhiteSpace(dto.Location) ? null : dto.Location.Trim();
            canteen.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            canteen.IsActive = dto.IsActive;
            canteen.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            return (true, "Profile updated successfully.", canteen.ImageUrl);
        }

        public async Task<(bool Success, string Message, bool IsActive)> ToggleCanteenStatusAsync(
            string ownerUserId,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, cancellationToken);

            if (canteen == null)
                return (false, "Canteen not found.", false);

            canteen.IsActive = isActive;
            canteen.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);

            var msg = isActive
                ? "Canteen is now Open & Accepting Orders."
                : "Canteen is now marked as Offline.";

            return (true, msg, isActive);
        }

        public async Task<(bool Success, string Message)> ChangePasswordAsync(
            string ownerUserId,
            ChangeOwnerPasswordDto dto)
        {
            var user = await _userManager.FindByIdAsync(ownerUserId);
            if (user == null)
                return (false, "User account not found.");

            var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
            if (!result.Succeeded)
            {
                var errorMsg = string.Join(" ", result.Errors.Select(e => e.Description));
                return (false, string.IsNullOrWhiteSpace(errorMsg) ? "Failed to change password." : errorMsg);
            }

            return (true, "Password changed successfully.");
        }

    }
}
