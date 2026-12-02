using CanteenX.API.Data;
using CanteenX.API.DTOs.Orders;
using CanteenX.API.Model;
using CanteenX.API.Services.Audit;
using CanteenX.API.Services.Order;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Security.Claims;

namespace CanteenX.API.Services
{
    public class OrderService : IOrderService
    {
        private readonly CanteenxdbContext _context;
        private readonly IAuditLogService _auditLog;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public OrderService(
            CanteenxdbContext context,
            IAuditLogService auditLog,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _auditLog = auditLog;
            _httpContextAccessor = httpContextAccessor;
        }

        // Zero-DB-call helper: JWT Claims se direct user details nikalta hai (0 ms)
        private (string ActorId, string ActorName, string ActorRole) GetCurrentActor(
            string fallbackId = "system",
            string fallbackName = "User",
            string fallbackRole = "Student")
        {
            var httpUser = _httpContextAccessor.HttpContext?.User;
            if (httpUser?.Identity?.IsAuthenticated == true)
            {
                var id = httpUser.FindFirstValue(ClaimTypes.NameIdentifier) ?? fallbackId;
                var name = httpUser.Identity?.Name
                           ?? httpUser.FindFirstValue(ClaimTypes.Email)
                           ?? fallbackName;
                var role = httpUser.FindFirstValue(ClaimTypes.Role) ?? fallbackRole;

                var normalizedRole = string.Equals(role, "CanteenStaff", StringComparison.OrdinalIgnoreCase)
                    ? "CanteenOwner"
                    : role;

                return (id, name, normalizedRole);
            }

            return (fallbackId, fallbackName, fallbackRole);
        }

        // ==========================================
        // 1. CREATE ORDER (OPTIMIZED SINGLE ROUND-TRIP)
        // ==========================================
        public async Task<OrderResponseDto> CreateOrderAsync(
            string userId,
            CheckoutRequestDto request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("Invalid user.");

            if (request == null || request.Items == null || !request.Items.Any())
                throw new ArgumentException("Your cart is empty.");

            if (request.Items.Count > 50)
                throw new ArgumentException("Maximum 50 cart entries are allowed.");

            // Combine duplicate menu items
            var requestedItems = request.Items
                .GroupBy(x => x.MenuItemId)
                .Select(g => new
                {
                    MenuItemId = g.Key,
                    Quantity = g.Sum(x => x.Quantity)
                })
                .ToList();

            if (requestedItems.Any(x => x.MenuItemId <= 0 ||
                                        x.Quantity <= 0 ||
                                        x.Quantity > 50))
            {
                throw new ArgumentException("Invalid cart item or quantity.");
            }

            // Platform Maintenance Mode Check (Before opening DB transaction)
            bool isMaintenance = await _context.SystemSettings
                .AsNoTracking()
                .OrderBy(s => s.SettingId)
                .Select(s => s.IsMaintenanceMode)
                .FirstOrDefaultAsync(cancellationToken);

            if (isMaintenance)
            {
                var maintenanceMsg = await _context.SystemSettings
                    .AsNoTracking()
                    .OrderBy(s => s.SettingId)
                    .Select(s => s.MaintenanceMessage)
                    .FirstOrDefaultAsync(cancellationToken);

                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(maintenanceMsg)
                        ? "CanteenX is currently under scheduled maintenance. Ordering will resume shortly."
                        : maintenanceMsg);
            }

            var menuItemIds = requestedItems
                .Select(x => x.MenuItemId)
                .ToList();

            // Read-only fetch BEFORE transaction to avoid holding locks longer than needed
            var menuItems = await _context.MenuItems
                .AsNoTracking()
                .Include(x => x.Canteen)
                .Where(x => menuItemIds.Contains(x.MenuItemId))
                .ToListAsync(cancellationToken);

            if (menuItems.Count != requestedItems.Count)
                throw new InvalidOperationException("One or more menu items were not found.");

            var itemLookup = requestedItems.ToDictionary(
                x => x.MenuItemId,
                x => x.Quantity);

            var orderLines = new List<(MenuItems Item, int Quantity, decimal UnitPrice, decimal Subtotal)>();

            foreach (var item in menuItems)
            {
                if (item.IsAvailable != true)
                    throw new InvalidOperationException($"{item.ItemName} is currently unavailable.");

                if (item.Canteen == null || item.Canteen.IsActive != true)
                    throw new InvalidOperationException($"The canteen for {item.ItemName} is not active.");

                if (!decimal.TryParse(
                    item.Price,
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out decimal unitPrice) || unitPrice < 0)
                {
                    throw new InvalidOperationException($"Invalid price configured for {item.ItemName}.");
                }

                int quantity = itemLookup[item.MenuItemId];
                decimal subtotal = decimal.Round(unitPrice * quantity, 2, MidpointRounding.AwayFromZero);

                orderLines.Add((item, quantity, unitPrice, subtotal));
            }

            decimal totalAmount = orderLines.Sum(x => x.Subtotal);
            var nowUtc = DateTime.UtcNow;

            // Build complete object graph in memory (Order -> CanteenOrders -> OrderItems)
            var order = new Model.Order
            {
                UserId = userId,
                TotalAmount = totalAmount.ToString("0.00", CultureInfo.InvariantCulture),
                OrderStatus = "Pending",
                PaymentStatus = "Pending",
                CreatedAt = nowUtc,
                CanteenOrders = orderLines
                    .GroupBy(x => x.Item.CanteenId)
                    .Select(group => new CanteenOrder
                    {
                        CanteenId = group.Key,
                        OrderStatus = "Pending",
                        Subtotal = group.Sum(x => x.Subtotal).ToString("0.00", CultureInfo.InvariantCulture),
                        CreatedAt = nowUtc,
                        OrderItems = group.Select(line => new OrderItems
                        {
                            MenuItemId = line.Item.MenuItemId,
                            ItemName = line.Item.ItemName,
                            UnitPrice = line.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture),
                            Quantity = line.Quantity,
                            SubTotal = line.Subtotal.ToString("0.00", CultureInfo.InvariantCulture)
                        }).ToList()
                    }).ToList()
            };

            // Single atomic SaveChangesAsync call (EF Core auto-wraps in a single transaction)
            _context.Orders.Add(order);
            await _context.SaveChangesAsync(cancellationToken);

            // Non-blocking audit log (0 ms DB wait, zero extra SELECT queries)
            var actor = GetCurrentActor(userId, "Student", "Student");
            var canteenNames = string.Join(", ",
                menuItems
                    .Select(m => m.Canteen?.CanteenName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct());

            _ = _auditLog.LogAsync(
                userId,
                actor.ActorName,
                "Student",
                "OrderPlaced",
                "Order",
                order.OrderId.ToString(),
                $"Placed Order #{order.OrderId} worth ₹{order.TotalAmount} ({orderLines.Sum(x => x.Quantity)} items: {canteenNames}).",
                CancellationToken.None);

            return new OrderResponseDto
            {
                OrderId = order.OrderId,
                TotalAmount = order.TotalAmount,
                OrderStatus = order.OrderStatus,
                PaymentStatus = order.PaymentStatus,
                CreatedAt = order.CreatedAt,
                Message = "Order created successfully. Proceed to payment."
            };
        }

        // ==========================================
        // 2. GET ORDER BY ID
        // ==========================================
        public async Task<OrderDetailsResponseDto?> GetOrderByIdAsync(
            int orderId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var order = await _context.Orders
                .AsNoTracking()
                .Include(x => x.CanteenOrders)
                    .ThenInclude(x => x.Canteen)
                .Include(x => x.CanteenOrders)
                    .ThenInclude(x => x.OrderItems)
                .FirstOrDefaultAsync(
                    x => x.OrderId == orderId && x.UserId == userId,
                    cancellationToken);

            if (order == null)
                return null;

            return new OrderDetailsResponseDto
            {
                OrderId = order.OrderId,
                TotalAmount = order.TotalAmount,
                OrderStatus = order.OrderStatus,
                PaymentStatus = order.PaymentStatus,
                CreatedAt = order.CreatedAt,

                CanteenOrders = order.CanteenOrders.Select(co =>
                    new CanteenOrderResponseDto
                    {
                        CanteenOrderId = co.CanteenOrderId,
                        CanteenId = co.CanteenId,
                        CanteenName = co.Canteen != null ? co.Canteen.CanteenName : "Canteen",
                        SubTotal = co.Subtotal,
                        OrderStatus = co.OrderStatus,

                        Items = co.OrderItems.Select(oi =>
                            new OrderItemResponseDto
                            {
                                OrderItemId = oi.OrderItemId,
                                MenuItemId = oi.MenuItemId,
                                ItemName = oi.ItemName,
                                UnitPrice = oi.UnitPrice ?? "0.00",
                                Quantity = oi.Quantity,
                                SubTotal = oi.SubTotal
                            }).ToList()
                    }).ToList()
            };
        }

        // ==========================================
        // 3. GET MY ORDERS
        // ==========================================
        public async Task<List<OrderDetailsResponseDto>> GetMyOrdersAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException("Invalid Users..");

            return await _context.Orders
                .AsNoTracking()
                .Where(x => x.UserId == userId && x.IsActive == true)
                .OrderByDescending(x => x.CreatedAt)
                .Select(order => new OrderDetailsResponseDto
                {
                    OrderId = order.OrderId,
                    TotalAmount = order.TotalAmount,
                    OrderStatus = order.OrderStatus,
                    PaymentStatus = order.PaymentStatus,
                    CreatedAt = order.CreatedAt,
                    CanteenOrders = order.CanteenOrders.Select(co => new CanteenOrderResponseDto
                    {
                        CanteenOrderId = co.CanteenOrderId,
                        CanteenId = co.CanteenId,
                        CanteenName = co.Canteen != null ? co.Canteen.CanteenName : "Canteen",
                        SubTotal = co.Subtotal,
                        OrderStatus = co.OrderStatus,
                        Items = co.OrderItems.Select(oi => new OrderItemResponseDto
                        {
                            OrderItemId = oi.OrderItemId,
                            MenuItemId = oi.MenuItemId,
                            ItemName = oi.ItemName,
                            UnitPrice = oi.UnitPrice ?? "0.00",
                            Quantity = oi.Quantity,
                            SubTotal = oi.SubTotal
                        }).ToList()
                    }).ToList()
                })
                .ToListAsync(cancellationToken);
        }

        // ==========================================
        // 4. CANCEL ORDER
        // ==========================================
        public async Task<bool> CancelOrderAsync(
            int orderId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var order = await _context.Orders
                .Include(x => x.CanteenOrders)
                .FirstOrDefaultAsync(
                    x => x.OrderId == orderId && x.UserId == userId,
                    cancellationToken);

            if (order == null)
                return false;

            if (order.OrderStatus != "Pending" ||
                order.PaymentStatus != "Pending")
            {
                return false;
            }

            order.OrderStatus = "Cancelled";
            order.UpdatedAt = DateTime.UtcNow;

            foreach (var canteenOrder in order.CanteenOrders)
            {
                canteenOrder.OrderStatus = "Cancelled";
                canteenOrder.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(cancellationToken);

            var actor = GetCurrentActor(userId, "Student", "Student");
            _ = _auditLog.LogAsync(
                userId,
                actor.ActorName,
                "Student",
                "OrderCancelled",
                "Order",
                orderId.ToString(),
                $"Cancelled unpaid Order #{orderId} (₹{order.TotalAmount}).",
                CancellationToken.None);

            return true;
        }

        public async Task<(bool Success, string Message)> DeleteOrderAsync(
            int orderId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var order = await _context.Orders
                .FirstOrDefaultAsync(
                    x => x.OrderId == orderId && x.UserId == userId && x.IsActive,
                    cancellationToken);

            if (order == null)
                return (false, "Order not found or already deleted.");

            if (string.Equals(order.OrderStatus, "Preparing", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(order.OrderStatus, "Ready", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Active orders currently being prepared cannot be deleted.");
            }

            order.IsActive = false;
            order.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            var actor = GetCurrentActor(userId, "Student", "Student");
            _ = _auditLog.LogAsync(
                userId,
                actor.ActorName,
                "Student",
                "OrderDeleted",
                "Order",
                orderId.ToString(),
                $"Removed Order #{orderId} from active order history.",
                CancellationToken.None);

            return (true, "Order deleted successfully.");
        }

        public async Task<List<OrderTrackingDto>> GetOrderTrackingAsync(
            int orderId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            return await _context.OrderTrackings
                .AsNoTracking()
                .Where(t => t.OrderId == orderId
                         && t.Order.UserId == userId
                         && t.Order.IsActive)
                .Select(t => new OrderTrackingDto
                {
                    TrackingId = t.TrackingId,
                    OrderId = t.OrderId,
                    CanteenOrderId = t.CanteenOrderId,
                    PickupToken = t.PickupToken,
                    CurrentStage = t.CurrentStage,
                    EstimatedReadyAt = t.EstimatedReadyAt,
                    PlacedAt = t.PlacedAt,
                    PreparingAt = t.PreparingAt,
                    ReadyAt = t.ReadyAt,
                    PickedUpAt = t.PickedUpAt
                })
                .ToListAsync(cancellationToken);
        }

        public async Task<(bool Success, string Message, VerifyPickupResponseDto? Data)> VerifyPickupQrAsync(
            string pickupToken,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(pickupToken))
                return (false, "Invalid QR code.", null);

            var cleanToken = pickupToken.Trim().ToUpperInvariant();

            var tracking = await _context.OrderTrackings
                .Include(t => t.Order)
                .Include(t => t.CanteenOrder)
                .FirstOrDefaultAsync(
                    t => t.PickupToken == cleanToken && t.Order.IsActive,
                    cancellationToken);

            if (tracking == null)
                return (false, "QR code not found or invalid.", null);

            if (!string.Equals(tracking.Order.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                return (false, "Order payment is not completed yet.", null);

            if (string.Equals(tracking.CurrentStage, "Picked Up", StringComparison.OrdinalIgnoreCase))
                return (false, $"Order #{tracking.OrderId} has already been picked up.", null);

            var nowUtc = DateTime.UtcNow;
            tracking.CurrentStage = "Picked Up";
            tracking.PreparingAt ??= nowUtc;
            tracking.ReadyAt ??= nowUtc;
            tracking.PickedUpAt = nowUtc;
            tracking.UpdatedAt = nowUtc;

            await _context.SaveChangesAsync(cancellationToken);

            var actor = GetCurrentActor("canteen-owner", "Canteen Owner", "CanteenOwner");
            _ = _auditLog.LogAsync(
                actor.ActorId,
                actor.ActorName,
                actor.ActorRole,
                "PickupVerified",
                "Order",
                tracking.OrderId.ToString(),
                $"Verified pickup QR '{cleanToken}' and marked Order #{tracking.OrderId} (Sub-Order #{tracking.CanteenOrderId}) as Picked Up.",
                CancellationToken.None);

            return (true, $"Order #{tracking.OrderId} marked as Picked Up!", new VerifyPickupResponseDto
            {
                OrderId = tracking.OrderId,
                CanteenOrderId = tracking.CanteenOrderId,
                CurrentStage = tracking.CurrentStage,
                PickedUpAt = nowUtc
            });
        }
    }
}