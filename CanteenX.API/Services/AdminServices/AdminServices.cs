using CanteenX.API.Data;
using CanteenX.API.DTOs.Admin;
using CanteenX.API.DTOs.Admin.Paginations;
using CanteenX.API.DTOs.CanteenOwner;
using CanteenX.API.Model;
using CanteenX.API.Services.Audit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Security.Claims;
using QuestPDF.Helpers;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace CanteenX.API.Services.AdminServices
{
    public class AdminServices : IAdminServices
    {
        private readonly CanteenxdbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IAuditLogService _auditLog;
        private readonly IHttpContextAccessor _httpContextAccessor;

        private const string RoleAdmin = "Admin";

        public AdminServices(
            CanteenxdbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment environment,
            IAuditLogService auditLog,
            IHttpContextAccessor httpContextAccessor)
        {
            _environment = environment;
            _context = context;
            _userManager = userManager;
            _auditLog = auditLog;
            _httpContextAccessor = httpContextAccessor;
        }

        private (string AdminId, string AdminName) GetCurrentAdmin()
        {
            var user = _httpContextAccessor.HttpContext?.User;
            var adminId = user?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "admin";
            var adminName = user?.Identity?.Name
                            ?? user?.FindFirstValue(ClaimTypes.Email)
                            ?? "Admin";

            return (adminId, adminName);
        }

        public async Task<List<CanteenStaffOptionDto>> GetAvailableCanteenStaffAsync()
        {
            var user = await _userManager.GetUsersInRoleAsync("CanteenStaff");

            var availableStaff = user
                .Select(u => new CanteenStaffOptionDto
                {
                    UserId = u.Id,
                    CanteenName = u.FullName
                })
                .ToList();

            return availableStaff;
        }

        public async Task<bool> AddCanteenAsync(CreateCanteenDto dto)
        {
            var user = await _userManager.FindByIdAsync(dto.UserId);
            if (user == null)
                return false;

            var role = await _userManager.GetRolesAsync(user);
            if (!role.Contains("CanteenStaff"))
                return false;

            var existingCanteen = await _context.Canteens
                .FirstOrDefaultAsync(x => x.UserId == dto.UserId);

            if (existingCanteen != null)
                return false;

            string? imageFile = null;

            if (dto.ImageUrl != null && dto.ImageUrl.Length > 0)
            {
                var allowedExtensions = new[] { ".jpg", ".jpeg", ".png" };
                var extension = Path.GetExtension(dto.ImageUrl?.FileName)?.ToLowerInvariant();

                if (!allowedExtensions.Contains(extension) || dto.ImageUrl?.Length > 5 * 1024 * 1024)
                    return false;

                var uploadFolder = Path.Combine(_environment.WebRootPath, "uploads", "canteens");
                if (!Directory.Exists(uploadFolder))
                    Directory.CreateDirectory(uploadFolder);

                var sanitizeName = string.IsNullOrWhiteSpace(user.FullName)
                    ? "canteen"
                    : new string(user.FullName.Where(char.IsLetterOrDigit).ToArray()).ToLower();

                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var fileName = $"{sanitizeName}_{timestamp}{extension}";
                var filePath = Path.Combine(uploadFolder, fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await dto.ImageUrl!.CopyToAsync(stream);
                }

                imageFile = $"/uploads/canteens/{fileName}";
            }

            var canteen = new Canteen
            {
                CanteenName = user.FullName,
                UserId = user.Id,
                Location = dto.Location,
                Description = dto.Description,
                ImageUrl = imageFile,
                IsActive = dto.IsActive
            };

            await _context.Canteens.AddAsync(canteen);
            await _context.SaveChangesAsync();

            var (adminId, adminName) = GetCurrentAdmin();
            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "AddCanteen",
                "Canteen",
                canteen.CanteenId.ToString(),
                $"Created canteen '{canteen.CanteenName}' at '{canteen.Location ?? "Campus"}' (Active: {canteen.IsActive == true}).");

            return true;
        }

        public async Task<UserProfileDtos?> GetProfileDataAsync(string userId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            return new UserProfileDtos
            {
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                PhoneNumber = user.PhoneNumber ?? string.Empty,
                IsActive = user.IsActive
            };
        }

        public async Task<IdentityResult?> UpdateProfileDataAsync(string userId, UserProfileDtos dto)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            user.FullName = dto.FullName;
            user.Email = dto.Email;
            user.PhoneNumber = dto.PhoneNumber;
            user.IsActive = dto.IsActive;

            var result = await _userManager.UpdateAsync(user);

            if (result.Succeeded)
            {
                var (adminId, adminName) = GetCurrentAdmin();
                await _auditLog.LogAsync(
                    adminId,
                    adminName,
                    RoleAdmin,
                    "ProfileUpdate",
                    "Account",
                    user.Id,
                    $"Updated admin profile for '{user.FullName}' ({user.Email}).");
            }

            return result;
        }

        public async Task<UserDirectoryResponseDto> GetUserDirectoryAsync(
            UserDirectoryRequestDto request,
            CancellationToken cancellationToken = default)
        {
            int pageNumber = Math.Max(1, request.PageNumber);
            int pageSize = Math.Clamp(request.PageSize, 1, 50);

            IQueryable<ApplicationUser> query = _context.Users.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                string search = request.SearchTerm.Trim();

                query = query.Where(u =>
                    u.FullName.Contains(search) ||
                    (u.Email != null && u.Email.Contains(search)) ||
                    (u.PhoneNumber != null && u.PhoneNumber.Contains(search)));
            }

            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                if (request.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(u => u.IsActive);
                else if (request.Status.Equals("Inactive", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(u => !u.IsActive);
            }

            if (!string.IsNullOrWhiteSpace(request.Role) &&
                !request.Role.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var userIdsWithRole =
                    from userRole in _context.UserRoles.AsNoTracking()
                    join role in _context.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                    where role.Name == request.Role
                    select userRole.UserId;

                query = query.Where(u => userIdsWithRole.Contains(u.Id));
            }

            int totalRecords = await query.CountAsync(cancellationToken);

            if (totalRecords == 0)
            {
                return new UserDirectoryResponseDto
                {
                    Items = new List<UserDirectoryItemDto>(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TotalRecords = 0,
                    TotalPages = 0
                };
            }

            int totalPages = (int)Math.Ceiling(totalRecords / (double)pageSize);
            pageNumber = Math.Min(pageNumber, totalPages);

            bool descending = string.Equals(request.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

            IOrderedQueryable<ApplicationUser> orderedQuery = request.SortBy?.Trim().ToLowerInvariant() switch
            {
                "email" => descending ? query.OrderByDescending(u => u.Email) : query.OrderBy(u => u.Email),
                "createdat" => descending ? query.OrderByDescending(u => u.CreatedAt) : query.OrderBy(u => u.CreatedAt),
                "isactive" => descending ? query.OrderByDescending(u => u.IsActive) : query.OrderBy(u => u.IsActive),
                _ => descending ? query.OrderByDescending(u => u.FullName) : query.OrderBy(u => u.FullName)
            };

            orderedQuery = orderedQuery.ThenBy(u => u.Id);

            var users = await orderedQuery
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new UserDirectoryItemDto
                {
                    Id = u.Id,
                    FullName = u.FullName,
                    Email = u.Email!,
                    PhoneNumber = u.PhoneNumber ?? "Not Provided",
                    IsActive = u.IsActive,
                    CreatedAt = u.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var userIds = users.Select(u => u.Id).ToList();

            var roles = await (
                from userRole in _context.UserRoles.AsNoTracking()
                join role in _context.Roles.AsNoTracking() on userRole.RoleId equals role.Id
                where userIds.Contains(userRole.UserId) && role.Name != null
                select new
                {
                    userRole.UserId,
                    RoleName = role.Name
                }
            ).ToListAsync(cancellationToken);

            var rolesLookup = roles.ToLookup(r => r.UserId, r => r.RoleName);

            foreach (var user in users)
            {
                var userRoles = rolesLookup[user.Id];
                user.Role = userRoles.Any() ? string.Join(", ", userRoles) : "No Role";
            }

            return new UserDirectoryResponseDto
            {
                Items = users,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalRecords = totalRecords,
                TotalPages = totalPages
            };
        }

        public async Task<IdentityResult?> UpdateUserDirectoryAsync(
            string userId,
            UserDirectoryItemDto dto,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);
            ArgumentNullException.ThrowIfNull(dto);

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            string newFullName = dto.FullName?.Trim() ?? string.Empty;
            string newEmail = dto.Email?.Trim() ?? string.Empty;
            string? targetRole = dto.Role?.Trim();

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                bool profileChanged =
                    !string.Equals(user.FullName, newFullName, StringComparison.Ordinal) ||
                    !string.Equals(user.Email, newEmail, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(user.UserName, newEmail, StringComparison.OrdinalIgnoreCase) ||
                    user.IsActive != dto.IsActive;

                if (profileChanged)
                {
                    user.FullName = newFullName;
                    user.Email = newEmail;
                    user.UserName = newEmail;
                    user.IsActive = dto.IsActive;

                    var updateResult = await _userManager.UpdateAsync(user);
                    if (!updateResult.Succeeded)
                        return updateResult;
                }

                if (!string.IsNullOrWhiteSpace(targetRole))
                {
                    var currentRoles = await _userManager.GetRolesAsync(user);

                    bool hasOnlyTargetRole = currentRoles.Count == 1 &&
                        currentRoles.Contains(targetRole, StringComparer.OrdinalIgnoreCase);

                    if (!hasOnlyTargetRole)
                    {
                        if (currentRoles.Count > 0)
                        {
                            var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                            if (!removeResult.Succeeded)
                                return removeResult;
                        }

                        var addResult = await _userManager.AddToRoleAsync(user, targetRole);
                        if (!addResult.Succeeded)
                            return addResult;
                    }
                }

                await transaction.CommitAsync(cancellationToken);

                var (adminId, adminName) = GetCurrentAdmin();
                await _auditLog.LogAsync(
                    adminId,
                    adminName,
                    RoleAdmin,
                    "UpdateUser",
                    "User",
                    user.Id,
                    $"Updated user '{user.FullName}' ({user.Email}), Role: '{targetRole ?? "Unchanged"}', Active: {user.IsActive}.",
                    cancellationToken);

                return IdentityResult.Success;
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        public async Task<IdentityResult?> DeleteUserDirectoryAsync(
            string userId,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user is null)
                return null;

            var deletedName = user.FullName;
            var deletedEmail = user.Email;

            var result = await _userManager.DeleteAsync(user);

            if (result.Succeeded)
            {
                var (adminId, adminName) = GetCurrentAdmin();
                await _auditLog.LogAsync(
                    adminId,
                    adminName,
                    RoleAdmin,
                    "DeleteUser",
                    "User",
                    userId,
                    $"Deleted user account '{deletedName}' ({deletedEmail}).",
                    cancellationToken);
            }

            return result;
        }

        public async Task<CanteenDirectoryResponseDto> GetCanteensDirectoryAsync(
            CanteenDirectoryRequestDto request,
            CancellationToken cancellationToken)
        {
            int pageNumber = Math.Max(1, request.PageNumber);
            int pageSize = Math.Clamp(request.PageSize, 1, 50);

            var query = _context.Canteens.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                string search = request.SearchTerm.Trim();
                query = query.Where(c =>
                    c.CanteenName.Contains(search) ||
                    (c.Location != null && c.Location.Contains(search)));
            }

            if (!string.IsNullOrWhiteSpace(request.Status) &&
                !request.Status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (request.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(c => c.IsActive == true);
                else if (request.Status.Equals("Inactive", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(c => c.IsActive == false || c.IsActive == null);
            }

            int totalRecords = await query.CountAsync(cancellationToken);
            if (totalRecords == 0)
            {
                return new CanteenDirectoryResponseDto
                {
                    Items = new List<CanteenDirectoryItemDto>(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TotalRecords = 0,
                    TotalPages = 0
                };
            }

            int totalPages = (int)Math.Ceiling(totalRecords / (double)pageSize);
            pageNumber = Math.Min(pageNumber, totalPages);

            var canteens = await query
                .OrderByDescending(c => c.CreatedAt)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new CanteenDirectoryItemDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName,
                    Location = c.Location!,
                    Description = c.Description!,
                    ImageUrl = c.ImageUrl!,
                    IsActive = c.IsActive ?? false,
                    CreatedAt = c.CreatedAt
                })
                .ToListAsync(cancellationToken);

            return new CanteenDirectoryResponseDto
            {
                Items = canteens,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalRecords = totalRecords,
                TotalPages = totalPages
            };
        }

        public async Task<IdentityResult?> DeleteCanteenDirectoryAsync(
            int canteenId,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var canteen = await _context.Canteens.FindAsync(canteenId);
                if (canteen is null)
                    return null;

                var deletedCanteenName = canteen.CanteenName;

                if (!string.IsNullOrWhiteSpace(canteen.ImageUrl))
                {
                    var imagePath = canteen.ImageUrl.TrimStart('/');
                    var physicalPath = Path.Combine(_environment.WebRootPath, imagePath);

                    if (System.IO.File.Exists(physicalPath))
                        System.IO.File.Delete(physicalPath);
                }

                _context.Canteens.Remove(canteen);
                await _context.SaveChangesAsync(cancellationToken);

                var (adminId, adminName) = GetCurrentAdmin();
                await _auditLog.LogAsync(
                    adminId,
                    adminName,
                    RoleAdmin,
                    "DeleteCanteen",
                    "Canteen",
                    canteenId.ToString(),
                    $"Deleted canteen '{deletedCanteenName}' from directory.",
                    cancellationToken);

                return IdentityResult.Success;
            }
            catch (Exception ex)
            {
                return IdentityResult.Failed(new IdentityError
                {
                    Description = $"An error occurred while deleting the canteen: {ex.Message}"
                });
            }
        }

        public async Task<AdminDashboardDto> GetDashboardAsync(
            int days = 7,
            CancellationToken cancellationToken = default)
        {
            days = days == 30 ? 30 : 7;

            static decimal ParseAmount(object? value) =>
                value != null && decimal.TryParse(
                    value.ToString(),
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount)
                    ? amount
                    : 0m;

            var nowIst = DateTime.UtcNow.AddMinutes(330);
            var todayIst = nowIst.Date;
            var todayStartUtc = todayIst.AddMinutes(-330);
            var yesterdayStartUtc = todayIst.AddDays(-1).AddMinutes(-330);
            var monthStartUtc = new DateTime(todayIst.Year, todayIst.Month, 1).AddMinutes(-330);
            var trendStartIst = todayIst.AddDays(-(days - 1));
            var trendStartUtc = trendStartIst.AddMinutes(-330);

            var canteens = await _context.Canteens
                .AsNoTracking()
                .Select(c => new
                {
                    c.CanteenId,
                    c.CanteenName,
                    c.Location,
                    c.UserId,
                    IsActive = c.IsActive == true
                })
                .ToListAsync(cancellationToken);

            var menuCountsByCanteen = await _context.MenuItems
                .AsNoTracking()
                .GroupBy(m => m.CanteenId)
                .Select(g => new { CanteenId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CanteenId, x => x.Count, cancellationToken);

            int totalMenuItems = menuCountsByCanteen.Values.Sum();
            int totalUsers = await _context.Users.AsNoTracking().CountAsync(cancellationToken);
            int canteenOwnersCount = canteens
                .Select(c => c.UserId)
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Distinct()
                .Count();
            int studentsCount = Math.Max(0, totalUsers - canteenOwnersCount);

            var allOrders = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.Order.IsActive)
                .Select(co => new
                {
                    co.CanteenOrderId,
                    co.OrderId,
                    co.CanteenId,
                    co.Subtotal,
                    co.CreatedAt,
                    co.OrderStatus,
                    PaymentStatus = co.Order.PaymentStatus,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null
                })
                .ToListAsync(cancellationToken);

            var paidOrders = allOrders
                .Where(o => string.Equals(o.PaymentStatus, "Paid", StringComparison.OrdinalIgnoreCase))
                .ToList();

            decimal todayRevenue = paidOrders
                .Where(o => o.CreatedAt >= todayStartUtc)
                .Sum(o => ParseAmount(o.Subtotal));

            decimal yesterdayRevenue = paidOrders
                .Where(o => o.CreatedAt >= yesterdayStartUtc && o.CreatedAt < todayStartUtc)
                .Sum(o => ParseAmount(o.Subtotal));

            decimal todayGrowthPercent = yesterdayRevenue > 0
                ? Math.Round(((todayRevenue - yesterdayRevenue) / yesterdayRevenue) * 100m, 1)
                : (todayRevenue > 0 ? 100m : 0m);

            decimal monthlyRevenue = paidOrders
                .Where(o => o.CreatedAt >= monthStartUtc)
                .Sum(o => ParseAmount(o.Subtotal));

            int todayOrdersCount = paidOrders.Count(o => o.CreatedAt >= todayStartUtc);

            int liveActiveOrdersCount = paidOrders.Count(o =>
            {
                var st = o.TrackingStage ?? o.OrderStatus;
                return !string.Equals(st, "Picked Up", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(st, "Cancelled", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(st, "Completed", StringComparison.OrdinalIgnoreCase);
            });

            int readyOrdersCount = paidOrders.Count(o =>
                string.Equals(o.TrackingStage ?? o.OrderStatus, "Ready", StringComparison.OrdinalIgnoreCase));

            int pendingPaymentsCount = allOrders.Count(o =>
                string.Equals(o.PaymentStatus, "Pending", StringComparison.OrdinalIgnoreCase));

            var paidTrendLookup = paidOrders
                .Where(o => o.CreatedAt >= trendStartUtc)
                .GroupBy(o => o.CreatedAt.AddMinutes(330).Date)
                .ToDictionary(g => g.Key, g => g.ToList());

            var dailyTrends = new List<AdminDailyTrendDto>(days);
            for (int i = 0; i < days; i++)
            {
                var dayIst = trendStartIst.AddDays(i);
                paidTrendLookup.TryGetValue(dayIst, out var dayRows);

                dailyTrends.Add(new AdminDailyTrendDto
                {
                    DateLabel = dayIst.ToString("dd MMM"),
                    PaidOrdersCount = dayRows?.Count ?? 0,
                    Revenue = dayRows?.Sum(x => ParseAmount(x.Subtotal)) ?? 0m
                });
            }

            var paidByCanteen = paidOrders
                .GroupBy(o => o.CanteenId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var canteenPerformance = canteens.Select(c =>
            {
                paidByCanteen.TryGetValue(c.CanteenId, out var cOrders);
                menuCountsByCanteen.TryGetValue(c.CanteenId, out var mCount);

                return new AdminCanteenPerformanceDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName,
                    Location = c.Location,
                    IsActive = c.IsActive,
                    TotalMenuItems = mCount,
                    TodayOrdersCount = cOrders?.Count(o => o.CreatedAt >= todayStartUtc) ?? 0,
                    TodayRevenue = cOrders?.Where(o => o.CreatedAt >= todayStartUtc).Sum(o => ParseAmount(o.Subtotal)) ?? 0m,
                    MonthlyRevenue = cOrders?.Where(o => o.CreatedAt >= monthStartUtc).Sum(o => ParseAmount(o.Subtotal)) ?? 0m,
                    TotalRevenue = cOrders?.Sum(o => ParseAmount(o.Subtotal)) ?? 0m
                };
            })
            .OrderByDescending(c => c.MonthlyRevenue)
            .ThenBy(c => c.CanteenName)
            .ToList();

            var recentOrderRows = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.Order.IsActive)
                .OrderByDescending(co => co.CreatedAt)
                .Take(8)
                .Select(co => new
                {
                    co.OrderId,
                    co.CanteenOrderId,
                    CanteenName = co.Canteen.CanteenName,
                    FullName = co.Order.User.FullName,
                    UserName = co.Order.User.UserName,
                    UserEmail = co.Order.User.Email,
                    ItemCount = co.OrderItems.Sum(i => i.Quantity),
                    co.Subtotal,
                    co.Order.PaymentStatus,
                    co.OrderStatus,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null,
                    co.CreatedAt
                })
                .ToListAsync(cancellationToken);

            var recentOrders = recentOrderRows.Select(r =>
            {
                var customer = !string.IsNullOrWhiteSpace(r.FullName)
                    ? r.FullName
                    : !string.IsNullOrWhiteSpace(r.UserEmail)
                        ? r.UserEmail.Split('@')[0]
                        : (r.UserName ?? "Student");

                return new AdminRecentOrderDto
                {
                    OrderId = r.OrderId,
                    CanteenOrderId = r.CanteenOrderId,
                    CanteenName = r.CanteenName,
                    CustomerName = customer,
                    ItemCount = r.ItemCount,
                    SubTotal = ParseAmount(r.Subtotal),
                    PaymentStatus = r.PaymentStatus,
                    CurrentStage = !string.IsNullOrWhiteSpace(r.TrackingStage) ? r.TrackingStage : r.OrderStatus,
                    CreatedAt = r.CreatedAt
                };
            }).ToList();

            var notificationRows = await _context.CanteenNotifications
                .AsNoTracking()
                .Where(n => n.ParentNotificationId == null && !n.IsClearedByAdmin)
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => new
                {
                    n.NotificationId,
                    CanteenName = n.Canteen.CanteenName,
                    n.Title,
                    n.Message,
                    n.IsReadByAdmin,
                    HasUnreadOwnerReply = n.Replies.Any(r => r.SenderRole == "CanteenOwner" && !r.IsReadByAdmin),
                    n.CreatedAt
                })
                .ToListAsync(cancellationToken);

            int unreadNotificationsCount = notificationRows.Count(n => !n.IsReadByAdmin || n.HasUnreadOwnerReply);

            var recentAlerts = notificationRows
                .OrderBy(n => n.IsReadByAdmin && !n.HasUnreadOwnerReply)
                .ThenByDescending(n => n.CreatedAt)
                .Take(5)
                .Select(n => new AdminDashboardAlertDto
                {
                    NotificationId = n.NotificationId,
                    CanteenName = n.CanteenName,
                    Title = n.Title,
                    Message = n.Message,
                    IsRead = n.IsReadByAdmin && !n.HasUnreadOwnerReply,
                    CreatedAt = n.CreatedAt
                })
                .ToList();

            return new AdminDashboardDto
            {
                RangeDays = days,
                TodayRevenue = todayRevenue,
                YesterdayRevenue = yesterdayRevenue,
                TodayGrowthPercent = todayGrowthPercent,
                MonthlyRevenue = monthlyRevenue,
                TodayOrdersCount = todayOrdersCount,
                LiveActiveOrdersCount = liveActiveOrdersCount,
                ReadyOrdersCount = readyOrdersCount,
                TotalCanteensCount = canteens.Count,
                ActiveCanteensCount = canteens.Count(c => c.IsActive),
                TotalMenuItemsCount = totalMenuItems,
                TotalUsersCount = totalUsers,
                CanteenOwnersCount = canteenOwnersCount,
                StudentsCount = studentsCount,
                PendingPaymentsCount = pendingPaymentsCount,
                UnreadNotificationsCount = unreadNotificationsCount,
                DailyTrends = dailyTrends,
                CanteenPerformance = canteenPerformance,
                RecentOrders = recentOrders,
                RecentAlerts = recentAlerts
            };
        }

        public async Task<(bool Success, string Message, bool IsActive)> ToggleCanteenStatusAsync(
            int canteenId,
            bool isActive,
            CancellationToken cancellationToken = default)
        {
            var canteen = await _context.Canteens
                .FirstOrDefaultAsync(c => c.CanteenId == canteenId, cancellationToken);

            if (canteen == null)
                return (false, "Canteen not found.", false);

            canteen.IsActive = isActive;
            canteen.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);

            var (adminId, adminName) = GetCurrentAdmin();
            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "ToggleCanteen",
                "Canteen",
                canteen.CanteenId.ToString(),
                $"Switched '{canteen.CanteenName}' {(isActive ? "OPEN (Accepting Orders)" : "OFFLINE")}.",
                cancellationToken);

            var msg = isActive
                ? $"{canteen.CanteenName} is now Open & Accepting Orders."
                : $"{canteen.CanteenName} has been switched Offline.";

            return (true, msg, isActive);
        }

        public async Task<(bool Success, string Message)> ForceOverrideOrderStageAsync(
            ForceOrderStageDto dto,
            CancellationToken cancellationToken = default)
        {
            var allowedStages = new[] { "Order Placed", "Preparing", "Ready", "Picked Up", "Cancelled" };
            var normalizedStage = allowedStages.FirstOrDefault(s =>
                s.Equals(dto.NewStage?.Trim(), StringComparison.OrdinalIgnoreCase));

            if (normalizedStage == null)
                return (false, "Invalid stage. Allowed: Order Placed, Preparing, Ready, Picked Up, Cancelled.");

            var canteenOrder = await _context.CanteenOrders
                .Include(co => co.Order)
                .Include(co => co.OrderTracking)
                .FirstOrDefaultAsync(co => co.CanteenOrderId == dto.CanteenOrderId, cancellationToken);

            if (canteenOrder == null)
                return (false, $"CanteenOrder #{dto.CanteenOrderId} not found.");

            var previousStage = canteenOrder.OrderTracking?.CurrentStage ?? canteenOrder.OrderStatus;
            var nowUtc = DateTime.UtcNow;
            canteenOrder.OrderStatus = normalizedStage == "Picked Up" ? "Completed" : normalizedStage;

            if (normalizedStage != "Cancelled")
            {
                if (canteenOrder.OrderTracking == null)
                {
                    canteenOrder.OrderTracking = new OrderTracking
                    {
                        CanteenOrderId = canteenOrder.CanteenOrderId,
                        CurrentStage = normalizedStage,
                        PlacedAt = canteenOrder.CreatedAt,
                        EstimatedReadyAt = nowUtc.AddMinutes(15),
                        PickupToken = $"CX-{canteenOrder.OrderId}-{canteenOrder.CanteenOrderId}-{Random.Shared.Next(1000, 9999)}"
                    };
                }
                else
                {
                    canteenOrder.OrderTracking.CurrentStage = normalizedStage;
                }

                if (normalizedStage is "Preparing" or "Ready" or "Picked Up")
                    canteenOrder.OrderTracking.PreparingAt ??= nowUtc;

                if (normalizedStage is "Ready" or "Picked Up")
                    canteenOrder.OrderTracking.ReadyAt ??= nowUtc;

                if (normalizedStage == "Picked Up")
                    canteenOrder.OrderTracking.PickedUpAt = nowUtc;
            }

            await _context.SaveChangesAsync(cancellationToken);

            var siblingStatuses = await _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.OrderId == canteenOrder.OrderId)
                .Select(co => co.OrderStatus)
                .ToListAsync(cancellationToken);

            if (siblingStatuses.All(s => s.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)))
                canteenOrder.Order.OrderStatus = "Cancelled";
            else if (siblingStatuses.All(s => s.Equals("Completed", StringComparison.OrdinalIgnoreCase) || s.Equals("Picked Up", StringComparison.OrdinalIgnoreCase)))
                canteenOrder.Order.OrderStatus = "Completed";
            else if (siblingStatuses.Any(s => s.Equals("Ready", StringComparison.OrdinalIgnoreCase)))
                canteenOrder.Order.OrderStatus = "Ready";
            else if (siblingStatuses.Any(s => s.Equals("Preparing", StringComparison.OrdinalIgnoreCase)))
                canteenOrder.Order.OrderStatus = "Preparing";
            else
                canteenOrder.Order.OrderStatus = "Confirmed";

            await _context.SaveChangesAsync(cancellationToken);

            var (adminId, adminName) = GetCurrentAdmin();
            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "ForceOrderStage",
                "CanteenOrder",
                canteenOrder.CanteenOrderId.ToString(),
                $"Overrode Order #{canteenOrder.OrderId} (Sub-Order #{canteenOrder.CanteenOrderId}) stage: '{previousStage}' -> '{normalizedStage}'.",
                cancellationToken);

            return (true, $"Order #{canteenOrder.OrderId} (Sub-Order #{canteenOrder.CanteenOrderId}) updated to '{normalizedStage}'.");
        }

        public async Task<(bool Success, string Message)> ReconcileOrderPaymentAsync(
            ReconcilePaymentDto dto,
            CancellationToken cancellationToken = default)
        {
            var allowedStatuses = new[] { "Paid", "Pending", "Failed", "Refunded" };
            var normalizedStatus = allowedStatuses.FirstOrDefault(s =>
                s.Equals(dto.PaymentStatus?.Trim(), StringComparison.OrdinalIgnoreCase));

            if (normalizedStatus == null)
                return (false, "Invalid payment status. Allowed: Paid, Pending, Failed, Refunded.");

            var order = await _context.Orders
                .Include(o => o.CanteenOrders)
                    .ThenInclude(co => co.OrderTracking)
                .Include(o => o.Payments)
                .FirstOrDefaultAsync(o => o.OrderId == dto.OrderId, cancellationToken);

            if (order == null)
                return (false, $"Order #{dto.OrderId} not found.");

            var oldPaymentStatus = order.PaymentStatus;
            var nowUtc = DateTime.UtcNow;
            order.PaymentStatus = normalizedStatus;

            if (normalizedStatus == "Paid")
            {
                if (string.Equals(order.OrderStatus, "Pending", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(order.OrderStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                {
                    order.OrderStatus = "Confirmed";
                }

                foreach (var co in order.CanteenOrders)
                {
                    if (string.Equals(co.OrderStatus, "Pending", StringComparison.OrdinalIgnoreCase))
                        co.OrderStatus = "Confirmed";

                    if (co.OrderTracking == null)
                    {
                        co.OrderTracking = new OrderTracking
                        {
                            CanteenOrderId = co.CanteenOrderId,
                            CurrentStage = "Order Placed",
                            PlacedAt = nowUtc,
                            EstimatedReadyAt = nowUtc.AddMinutes(15),
                            PickupToken = $"CX-{order.OrderId}-{co.CanteenOrderId}-{Random.Shared.Next(1000, 9999)}"
                        };
                    }
                }
            }
            else if (normalizedStatus == "Refunded")
            {
                order.OrderStatus = "Cancelled";
                foreach (var co in order.CanteenOrders)
                    co.OrderStatus = "Cancelled";
            }

            var latestPayment = order.Payments.OrderByDescending(p => p.PaymentId).FirstOrDefault();
            if (latestPayment != null)
            {
                latestPayment.PaymentStatus = normalizedStatus;
                if (!string.IsNullOrWhiteSpace(dto.TransactionReference))
                    latestPayment.RazorpayPaymentId = dto.TransactionReference.Trim();
            }

            await _context.SaveChangesAsync(cancellationToken);

            var (adminId, adminName) = GetCurrentAdmin();
            var refNote = string.IsNullOrWhiteSpace(dto.TransactionReference)
                ? string.Empty
                : $" (Ref: {dto.TransactionReference.Trim()})";

            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "ReconcilePayment",
                "Order",
                order.OrderId.ToString(),
                $"Reconciled payment for Order #{order.OrderId}: '{oldPaymentStatus}' -> '{normalizedStatus}'{refNote}.",
                cancellationToken);

            return (true, $"Order #{order.OrderId} payment status reconciled to '{normalizedStatus}'.");
        }

        public async Task<(bool Success, string Message)> ForceResetUserPasswordAsync(
            AdminForceResetPasswordDto dto)
        {
            var identifier = dto.UserIdentifier.Trim();

            var user = await _userManager.FindByEmailAsync(identifier)
                       ?? await _userManager.FindByIdAsync(identifier)
                       ?? await _userManager.FindByNameAsync(identifier);

            if (user == null)
                return (false, $"No user found matching '{identifier}'.");

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var resetResult = await _userManager.ResetPasswordAsync(user, resetToken, dto.NewPassword);

            if (!resetResult.Succeeded)
            {
                var errors = string.Join(" ", resetResult.Errors.Select(e => e.Description));
                return (false, string.IsNullOrWhiteSpace(errors) ? "Password reset failed." : errors);
            }

            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);

            var (adminId, adminName) = GetCurrentAdmin();
            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "ForcePasswordReset",
                "Account",
                user.Id,
                $"Force reset password and unlocked account for '{user.FullName}' ({user.Email ?? user.UserName}).");

            return (true, $"Password reset & account unlocked for {user.Email ?? user.UserName}.");
        }

        public async Task<(bool Success, string Message, int AffectedCount)> CleanupAbandonedOrdersAsync(
            int olderThanHours = 2,
            CancellationToken cancellationToken = default)
        {
            olderThanHours = Math.Clamp(olderThanHours, 1, 720);
            var cutoffUtc = DateTime.UtcNow.AddHours(-olderThanHours);

            var staleOrders = await _context.Orders
                .Include(o => o.CanteenOrders)
                .Where(o => o.IsActive
                         && o.PaymentStatus == "Pending"
                         && o.OrderStatus == "Pending"
                         && o.CreatedAt <= cutoffUtc)
                .ToListAsync(cancellationToken);

            if (!staleOrders.Any())
                return (true, $"No abandoned unpaid orders older than {olderThanHours} hour(s) found.", 0);

            foreach (var order in staleOrders)
            {
                order.OrderStatus = "Cancelled";
                order.PaymentStatus = "Failed";

                foreach (var co in order.CanteenOrders)
                    co.OrderStatus = "Cancelled";
            }

            await _context.SaveChangesAsync(cancellationToken);

            var (adminId, adminName) = GetCurrentAdmin();
            await _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "CleanupOrders",
                "Order",
                null,
                $"Cleaned up {staleOrders.Count} abandoned unpaid order(s) older than {olderThanHours} hour(s).",
                cancellationToken);

            return (true, $"Cleaned up {staleOrders.Count} abandoned unpaid order(s).", staleOrders.Count);
        }

        // Non-blocking background queue delegation (0 ms DB delay)
        public Task LogAdminActionAsync(
            string adminUserId,
            string adminName,
            string actionType,
            string entityName,
            string? targetId,
            string details,
            CancellationToken cancellationToken = default)
        {
            return _auditLog.LogAsync(
                adminUserId,
                adminName,
                RoleAdmin,
                actionType,
                entityName,
                targetId,
                details,
                cancellationToken);
        }

        public async Task<PlatformSettingsDto> GetPlatformSettingsAsync(CancellationToken cancellationToken = default)
        {
            var setting = await _context.SystemSettings
                .AsNoTracking()
                .OrderBy(s => s.SettingId)
                .FirstOrDefaultAsync(cancellationToken);

            if (setting == null)
            {
                return new PlatformSettingsDto
                {
                    IsMaintenanceMode = false,
                    MaintenanceMessage = "CanteenX is currently under scheduled maintenance. Ordering will resume shortly.",
                    IsAnnouncementActive = false,
                    AnnouncementBanner = string.Empty,
                    DefaultPrepTimeMinutes = 15,
                    PlatformCommissionPercent = 0m,
                    UpdatedBy = "System",
                    UpdatedAt = DateTime.UtcNow
                };
            }

            return new PlatformSettingsDto
            {
                IsMaintenanceMode = setting.IsMaintenanceMode,
                MaintenanceMessage = setting.MaintenanceMessage,
                IsAnnouncementActive = setting.IsAnnouncementActive,
                AnnouncementBanner = setting.AnnouncementBanner,
                DefaultPrepTimeMinutes = setting.DefaultPrepTimeMinutes,
                PlatformCommissionPercent = setting.PlatformCommissionPercent,
                UpdatedBy = setting.UpdatedBy,
                UpdatedAt = setting.UpdatedAt
            };
        }

        public async Task<(bool Success, string Message)> UpdatePlatformSettingsAsync(
            PlatformSettingsDto dto,
            string adminUserId,
            string adminName,
            CancellationToken cancellationToken = default)
        {
            var setting = await _context.SystemSettings
                .OrderBy(s => s.SettingId)
                .FirstOrDefaultAsync(cancellationToken);

            if (setting == null)
            {
                setting = new SystemSetting();
                await _context.SystemSettings.AddAsync(setting, cancellationToken);
            }

            setting.IsMaintenanceMode = dto.IsMaintenanceMode;
            setting.MaintenanceMessage = string.IsNullOrWhiteSpace(dto.MaintenanceMessage)
                ? "CanteenX is currently under scheduled maintenance."
                : dto.MaintenanceMessage.Trim();
            setting.IsAnnouncementActive = dto.IsAnnouncementActive;
            setting.AnnouncementBanner = string.IsNullOrWhiteSpace(dto.AnnouncementBanner)
                ? null
                : dto.AnnouncementBanner.Trim();
            setting.DefaultPrepTimeMinutes = Math.Clamp(dto.DefaultPrepTimeMinutes, 5, 120);
            setting.PlatformCommissionPercent = Math.Clamp(dto.PlatformCommissionPercent, 0m, 50m);
            setting.UpdatedBy = string.IsNullOrWhiteSpace(adminName) ? "Admin" : adminName;
            setting.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            await LogAdminActionAsync(
                adminUserId,
                adminName,
                "UpdateSettings",
                "SystemSettings",
                setting.SettingId.ToString(),
                $"Maintenance: {(setting.IsMaintenanceMode ? "ON" : "OFF")}, Banner: {(setting.IsAnnouncementActive ? "ON" : "OFF")}, PrepTime: {setting.DefaultPrepTimeMinutes}m, Commission: {setting.PlatformCommissionPercent}%",
                cancellationToken);

            return (true, "Platform settings updated successfully.");
        }
        public async Task<List<AdminAuditLogDto>> GetAuditLogsAsync(
    string? role = null,
    string? actionType = null,
    string? search = null,
    string? fromDate = null,
    string? toDate = null,
    int limit = 200,
    CancellationToken cancellationToken = default)
        {
            limit = Math.Clamp(limit, 10, 5000);
            var logsDir = Path.Combine(_environment.ContentRootPath, "App_Data", "AuditLogs");

            if (!Directory.Exists(logsDir))
                return new List<AdminAuditLogDto>();

            DateTime? parsedFrom = DateTime.TryParseExact(fromDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var f) ? f.Date : null;

            DateTime? parsedTo = DateTime.TryParseExact(toDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var t) ? t.Date : null;

            var jsonOpts = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var allLogs = new List<AdminAuditLogDto>();

            // Latest date files ko pehle read karein
            var files = Directory.GetFiles(logsDir, "audit-*.ndjson")
                .OrderByDescending(path => path)
                .ToList();

            foreach (var file in files)
            {
                var fileName = Path.GetFileNameWithoutExtension(file); // audit-2026-12-02
                if (fileName.Length >= 16 &&
                    DateTime.TryParseExact(fileName.Substring(6, 10), "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var fileDate))
                {
                    if (parsedFrom.HasValue && fileDate < parsedFrom.Value) continue;
                    if (parsedTo.HasValue && fileDate > parsedTo.Value) continue;
                }

                // FileShare.ReadWrite se live write ke dauran bhi zero lock error aayega
                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sr = new StreamReader(fs);

                string? line;
                while ((line = await sr.ReadLineAsync(cancellationToken)) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;

                    var item = System.Text.Json.JsonSerializer.Deserialize<AdminAuditLogDto>(line, jsonOpts);
                    if (item == null) continue;

                    // Role filter
                    if (!string.IsNullOrWhiteSpace(role) && !role.Equals("All", StringComparison.OrdinalIgnoreCase))
                    {
                        if (role.Equals("CanteenOwner", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!item.UserRole.Equals("CanteenOwner", StringComparison.OrdinalIgnoreCase) &&
                                !item.UserRole.Equals("CanteenStaff", StringComparison.OrdinalIgnoreCase))
                                continue;
                        }
                        else if (!item.UserRole.Equals(role, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }

                    // Action filter
                    if (!string.IsNullOrWhiteSpace(actionType) &&
                        !actionType.Equals("All", StringComparison.OrdinalIgnoreCase) &&
                        !item.ActionType.Equals(actionType, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    // Search filter
                    if (!string.IsNullOrWhiteSpace(search))
                    {
                        var term = search.Trim();
                        bool match =
                            item.AdminName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                            item.UserRole.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                            item.ActionType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                            item.EntityName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                            (item.TargetId != null && item.TargetId.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                            item.Details.Contains(term, StringComparison.OrdinalIgnoreCase);

                        if (!match) continue;
                    }

                    allLogs.Add(item);
                }

                // Agar koi search/role filter nahi hai aur limit poori ho gayi toh baaki files padhne ki zaroorat nahi
                if (string.IsNullOrWhiteSpace(search) &&
                    (string.IsNullOrWhiteSpace(role) || role == "All") &&
                    (string.IsNullOrWhiteSpace(actionType) || actionType == "All") &&
                    allLogs.Count >= limit)
                {
                    break;
                }
            }

            return allLogs
                .OrderByDescending(x => x.CreatedAt)
                .Take(limit)
                .ToList();
        }

        // ==================== PHASE 3: GLOBAL MENU MODERATION ====================

        public async Task<GlobalMenuModerationResponseDto> GetGlobalMenuItemsAsync(
            int? canteenId = null,
            string? status = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            static decimal ParsePrice(string? val) =>
                !string.IsNullOrWhiteSpace(val) && decimal.TryParse(
                    val,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var p) ? p : 0m;

            var canteens = await _context.Canteens
                .AsNoTracking()
                .OrderBy(c => c.CanteenName)
                .Select(c => new CanteenDropdownDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName
                })
                .ToListAsync(cancellationToken);

            var orderCountsByItem = await _context.OrderItems
                .AsNoTracking()
                .GroupBy(oi => oi.MenuItemId)
                .Select(g => new { MenuItemId = g.Key, TotalQty = g.Sum(x => x.Quantity) })
                .ToDictionaryAsync(x => x.MenuItemId, x => x.TotalQty, cancellationToken);

            var query = _context.MenuItems
                .AsNoTracking()
                .Include(m => m.Canteen)
                .AsQueryable();

            if (canteenId.HasValue && canteenId.Value > 0)
                query = query.Where(m => m.CanteenId == canteenId.Value);

            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (status.Equals("Available", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(m => m.IsAvailable == true);
                else if (status.Equals("OutOfStock", StringComparison.OrdinalIgnoreCase))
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
                    (m.Canteen != null && m.Canteen.CanteenName.Contains(term)));
            }

            var rows = await query
                .OrderByDescending(m => m.MenuItemId)
                .Select(m => new
                {
                    m.MenuItemId,
                    m.CanteenId,
                    CanteenName = m.Canteen != null ? m.Canteen.CanteenName : "Unknown Canteen",
                    CanteenIsActive = m.Canteen != null && m.Canteen.IsActive == true,
                    m.ItemName,
                    m.Price,
                    m.ImageUrl,
                    IsAvailable = m.IsAvailable == true
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(m =>
            {
                orderCountsByItem.TryGetValue(m.MenuItemId, out var orderedQty);
                return new GlobalMenuItemDto
                {
                    MenuItemId = m.MenuItemId,
                    CanteenId = m.CanteenId,
                    CanteenName = m.CanteenName,
                    CanteenIsActive = m.CanteenIsActive,
                    ItemName = m.ItemName,
                    Price = m.Price,
                    NumericPrice = ParsePrice(m.Price),
                    ImageUrl = m.ImageUrl,
                    IsAvailable = m.IsAvailable,
                    TotalOrdersCount = orderedQty
                };
            }).ToList();

            return new GlobalMenuModerationResponseDto
            {
                TotalItems = items.Count,
                AvailableItems = items.Count(i => i.IsAvailable),
                OutOfStockItems = items.Count(i => !i.IsAvailable),
                Canteens = canteens,
                Items = items
            };
        }

        public async Task<(bool Success, string Message, bool IsAvailable)> ToggleGlobalMenuItemAsync(
            int menuItemId,
            ModerateMenuItemDto dto,
            CancellationToken cancellationToken = default)
        {
            var menuItem = await _context.MenuItems
                .Include(m => m.Canteen)
                .FirstOrDefaultAsync(m => m.MenuItemId == menuItemId, cancellationToken);

            if (menuItem == null)
                return (false, "Menu item not found.", false);

            menuItem.IsAvailable = dto.IsAvailable;
            await _context.SaveChangesAsync(cancellationToken);

            var (adminId, adminName) = GetCurrentAdmin();
            var reasonNote = string.IsNullOrWhiteSpace(dto.Reason) ? string.Empty : $" | Reason: {dto.Reason.Trim()}";

            _ = _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "MenuModeration",
                "MenuItem",
                menuItem.MenuItemId.ToString(),
                $"Marked '{menuItem.ItemName}' ({menuItem.Canteen?.CanteenName}) as {(dto.IsAvailable ? "Available" : "Suspended / Out of Stock")}{reasonNote}.",
                CancellationToken.None);

            var msg = dto.IsAvailable
                ? $"'{menuItem.ItemName}' is now Available on menu."
                : $"'{menuItem.ItemName}' has been suspended (marked Out of Stock).";

            return (true, msg, dto.IsAvailable);
        }

        public async Task<(bool Success, string Message)> DeleteGlobalMenuItemAsync(
            int menuItemId,
            string? reason = null,
            CancellationToken cancellationToken = default)
        {
            var menuItem = await _context.MenuItems
                .Include(m => m.Canteen)
                .FirstOrDefaultAsync(m => m.MenuItemId == menuItemId, cancellationToken);

            if (menuItem == null)
                return (false, "Menu item not found.");

            bool hasOrders = await _context.OrderItems
                .AnyAsync(oi => oi.MenuItemId == menuItemId, cancellationToken);

            if (hasOrders)
                return (false, "This item has historical student orders and cannot be hard-deleted. Suspend (Out of Stock) it instead.");

            var deletedName = menuItem.ItemName;
            var canteenName = menuItem.Canteen?.CanteenName ?? "Canteen";
            var imageUrl = menuItem.ImageUrl;

            _context.MenuItems.Remove(menuItem);
            await _context.SaveChangesAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(imageUrl) &&
                imageUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
            {
                var physicalPath = Path.Combine(_environment.WebRootPath, imageUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (System.IO.File.Exists(physicalPath))
                    System.IO.File.Delete(physicalPath);
            }

            var (adminId, adminName) = GetCurrentAdmin();
            var reasonNote = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" | Reason: {reason.Trim()}";

            _ = _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "MenuModeration",
                "MenuItem",
                menuItemId.ToString(),
                $"Permanently deleted menu item '{deletedName}' from '{canteenName}'{reasonNote}.",
                CancellationToken.None);

            return (true, $"'{deletedName}' removed permanently.");
        }

        // ==================== PHASE 3: CANTEEN SETTLEMENTS & QUESTPDF ====================

        public async Task<CanteenSettlementsResponseDto> GetCanteenSettlementsAsync(
            string? fromDate = null,
            string? toDate = null,
            int? canteenId = null,
            CancellationToken cancellationToken = default)
        {
            static decimal ParseAmount(string? val) =>
                !string.IsNullOrWhiteSpace(val) && decimal.TryParse(
                    val,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var amount) ? amount : 0m;

            var nowIst = DateTime.UtcNow.AddMinutes(330);
            var defaultFromIst = new DateTime(nowIst.Year, nowIst.Month, 1);
            var defaultToIst = nowIst.Date;

            DateTime parsedFromIst = DateTime.TryParseExact(fromDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var f) ? f.Date : defaultFromIst;

            DateTime parsedToIst = DateTime.TryParseExact(toDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var t) ? t.Date : defaultToIst;

            if (parsedToIst < parsedFromIst)
                parsedToIst = parsedFromIst;

            var fromUtc = parsedFromIst.AddMinutes(-330);
            var toUtcExclusive = parsedToIst.AddDays(1).AddMinutes(-330);

            var commissionPercent = await _context.SystemSettings
                .AsNoTracking()
                .OrderBy(s => s.SettingId)
                .Select(s => s.PlatformCommissionPercent)
                .FirstOrDefaultAsync(cancellationToken);

            var canteensQuery = _context.Canteens
                .AsNoTracking()
                .Include(c => c.User)
                .AsQueryable();

            if (canteenId.HasValue && canteenId.Value > 0)
                canteensQuery = canteensQuery.Where(c => c.CanteenId == canteenId.Value);

            var canteens = await canteensQuery
                .OrderBy(c => c.CanteenName)
                .Select(c => new
                {
                    c.CanteenId,
                    c.CanteenName,
                    c.Location,
                    OwnerName = c.User != null ? c.User.FullName : "Canteen Owner",
                    OwnerEmail = c.User != null ? c.User.Email : string.Empty
                })
                .ToListAsync(cancellationToken);

            var paidOrdersQuery = _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.Order.IsActive
                          && co.Order.PaymentStatus == "Paid"
                          && co.OrderStatus != "Cancelled"
                          && co.CreatedAt >= fromUtc
                          && co.CreatedAt < toUtcExclusive);

            if (canteenId.HasValue && canteenId.Value > 0)
                paidOrdersQuery = paidOrdersQuery.Where(co => co.CanteenId == canteenId.Value);

            var paidOrders = await paidOrdersQuery
                .Select(co => new
                {
                    co.CanteenId,
                    co.Subtotal,
                    ItemsCount = co.OrderItems.Sum(i => i.Quantity)
                })
                .ToListAsync(cancellationToken);

            var ordersByCanteen = paidOrders
                .GroupBy(o => o.CanteenId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var settlementRows = canteens.Select(c =>
            {
                ordersByCanteen.TryGetValue(c.CanteenId, out var cOrders);

                decimal gross = cOrders?.Sum(x => ParseAmount(x.Subtotal)) ?? 0m;
                decimal commission = decimal.Round((gross * commissionPercent) / 100m, 2, MidpointRounding.AwayFromZero);
                decimal net = decimal.Round(gross - commission, 2, MidpointRounding.AwayFromZero);

                return new CanteenSettlementRowDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName,
                    Location = c.Location,
                    OwnerName = c.OwnerName,
                    OwnerEmail = c.OwnerEmail,
                    PaidOrdersCount = cOrders?.Count ?? 0,
                    ItemsSoldCount = cOrders?.Sum(x => x.ItemsCount) ?? 0,
                    GrossRevenue = gross,
                    CommissionPercent = commissionPercent,
                    CommissionAmount = commission,
                    NetPayable = net
                };
            })
            .OrderByDescending(r => r.NetPayable)
            .ThenBy(r => r.CanteenName)
            .ToList();

            return new CanteenSettlementsResponseDto
            {
                FromDate = parsedFromIst.ToString("yyyy-MM-dd"),
                ToDate = parsedToIst.ToString("yyyy-MM-dd"),
                PlatformCommissionPercent = commissionPercent,
                TotalPaidOrders = settlementRows.Sum(r => r.PaidOrdersCount),
                TotalGrossRevenue = settlementRows.Sum(r => r.GrossRevenue),
                TotalPlatformCommission = settlementRows.Sum(r => r.CommissionAmount),
                TotalNetPayable = settlementRows.Sum(r => r.NetPayable),
                Canteens = settlementRows
            };
        }

        public async Task<(byte[] PdfBytes, string FileName)> GenerateSettlementPdfAsync(
            string? fromDate = null,
            string? toDate = null,
            int? canteenId = null,
            CancellationToken cancellationToken = default)
        {
            var report = await GetCanteenSettlementsAsync(fromDate, toDate, canteenId, cancellationToken);
            var nowIst = DateTime.UtcNow.AddMinutes(330);
            var (adminId, adminName) = GetCurrentAdmin();

            QuestPDF.Settings.License = LicenseType.Community;

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(28);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor("#1e293b"));

                    // Header
                    page.Header().Column(col =>
                    {
                        col.Item().Background("#0f172a").Padding(18).Row(row =>
                        {
                            row.RelativeItem().Column(left =>
                            {
                                left.Item().Text("CANTEENX CAMPUS DINING").FontSize(9).SemiBold().FontColor("#94a3b8");
                                left.Item().PaddingTop(2).Text("Canteen Payout & Settlement Statement").FontSize(17).Bold().FontColor(Colors.White);
                                left.Item().PaddingTop(3).Text($"Period: {report.FromDate} to {report.ToDate} (IST)").FontSize(9.5f).FontColor("#cbd5e1");
                            });

                            row.ConstantItem(165).AlignRight().Column(right =>
                            {
                                right.Item().AlignRight().Text("GENERATED ON").FontSize(8).SemiBold().FontColor("#94a3b8");
                                right.Item().AlignRight().Text($"{nowIst:dd MMM yyyy, hh:mm tt}").FontSize(9.5f).Bold().FontColor(Colors.White);
                                right.Item().PaddingTop(4).AlignRight().Text($"By: {adminName}").FontSize(8.5f).FontColor("#cbd5e1");
                            });
                        });

                        col.Item().Height(14);
                    });

                    // Content
                    page.Content().Column(col =>
                    {
                        // KPI Summary Row
                        col.Item().Row(row =>
                        {
                            void KpiCard(string label, string value, string accentHex)
                            {
                                row.RelativeItem().Border(1).BorderColor("#e2e8f0").Background("#f8fafc").Padding(10).Column(c =>
                                {
                                    c.Item().Text(label.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor("#64748b");
                                    c.Item().PaddingTop(3).Text(value).FontSize(13).Bold().FontColor(accentHex);
                                });
                            }

                            KpiCard("Paid Orders", report.TotalPaidOrders.ToString("N0"), "#0f172a");
                            row.ConstantItem(8);
                            KpiCard("Gross Sales", $"Rs. {report.TotalGrossRevenue:N2}", "#2563eb");
                            row.ConstantItem(8);
                            KpiCard($"Platform Fee ({report.PlatformCommissionPercent:0.##}%)", $"Rs. {report.TotalPlatformCommission:N2}", "#d97706");
                            row.ConstantItem(8);
                            KpiCard("Net Payout Due", $"Rs. {report.TotalNetPayable:N2}", "#16a34a");
                        });

                        col.Item().PaddingTop(16).PaddingBottom(6).Text("CANTEEN-WISE PAYOUT BREAKDOWN").FontSize(9).Bold().FontColor("#475569");

                        // Settlement Table
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(28);   // #
                                columns.RelativeColumn(2.4f); // Canteen & Owner
                                columns.RelativeColumn(1f);   // Orders
                                columns.RelativeColumn(1.4f); // Gross
                                columns.RelativeColumn(1.3f); // Fee
                                columns.RelativeColumn(1.5f); // Net Payable
                            });

                            table.Header(header =>
                            {
                                IContainer HeaderCell(IContainer c) =>
                                    c.Background("#f1f5f9").BorderBottom(1).BorderColor("#cbd5e1").PaddingVertical(7).PaddingHorizontal(6);

                                header.Cell().Element(HeaderCell).Text("#").Bold().FontSize(8.5f);
                                header.Cell().Element(HeaderCell).Text("Canteen / Owner").Bold().FontSize(8.5f);
                                header.Cell().Element(HeaderCell).AlignRight().Text("Paid Orders").Bold().FontSize(8.5f);
                                header.Cell().Element(HeaderCell).AlignRight().Text("Gross Revenue").Bold().FontSize(8.5f);
                                header.Cell().Element(HeaderCell).AlignRight().Text("Commission").Bold().FontSize(8.5f);
                                header.Cell().Element(HeaderCell).AlignRight().Text("Net Payable").Bold().FontSize(8.5f);
                            });

                            int idx = 1;
                            foreach (var row in report.Canteens)
                            {
                                var bg = idx % 2 == 0 ? "#f8fafc" : "#ffffff";
                                IContainer DataCell(IContainer c) =>
                                    c.Background(bg).BorderBottom(1).BorderColor("#f1f5f9").PaddingVertical(7).PaddingHorizontal(6);

                                table.Cell().Element(DataCell).Text(idx.ToString()).FontColor("#64748b");
                                table.Cell().Element(DataCell).Column(c =>
                                {
                                    c.Item().Text(row.CanteenName).Bold().FontColor("#0f172a");
                                    c.Item().Text($"{row.OwnerName} • {row.Location ?? "Campus"}").FontSize(8).FontColor("#64748b");
                                });
                                table.Cell().Element(DataCell).AlignRight().Text($"{row.PaidOrdersCount} ({row.ItemsSoldCount} items)");
                                table.Cell().Element(DataCell).AlignRight().Text($"Rs. {row.GrossRevenue:N2}");
                                table.Cell().Element(DataCell).AlignRight().Text($"- Rs. {row.CommissionAmount:N2}").FontColor("#b45309");
                                table.Cell().Element(DataCell).AlignRight().Text($"Rs. {row.NetPayable:N2}").Bold().FontColor("#15803d");

                                idx++;
                            }

                            // Totals Footer Row
                            IContainer TotalCell(IContainer c) =>
                                c.Background("#0f172a").PaddingVertical(8).PaddingHorizontal(6);

                            table.Cell().Element(TotalCell).Text("");
                            table.Cell().Element(TotalCell).Text("TOTAL SETTLEMENT").Bold().FontColor(Colors.White);
                            table.Cell().Element(TotalCell).AlignRight().Text(report.TotalPaidOrders.ToString()).Bold().FontColor(Colors.White);
                            table.Cell().Element(TotalCell).AlignRight().Text($"Rs. {report.TotalGrossRevenue:N2}").Bold().FontColor(Colors.White);
                            table.Cell().Element(TotalCell).AlignRight().Text($"Rs. {report.TotalPlatformCommission:N2}").Bold().FontColor("#fbbf24");
                            table.Cell().Element(TotalCell).AlignRight().Text($"Rs. {report.TotalNetPayable:N2}").Bold().FontColor("#4ade80");
                        });

                        col.Item().PaddingTop(14).Background("#f8fafc").Border(1).BorderColor("#e2e8f0").Padding(10).Text(
                            "Note: Only confirmed orders with PaymentStatus = 'Paid' and non-cancelled status within the selected IST date window are included in this payout calculation.")
                            .FontSize(8.2f).FontColor("#64748b");
                    });

                    // Footer
                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.Span("CanteenX Automated Financial Governance Report • Page ").FontSize(8).FontColor("#94a3b8");
                        x.CurrentPageNumber().FontSize(8).FontColor("#64748b");
                        x.Span(" of ").FontSize(8).FontColor("#94a3b8");
                        x.TotalPages().FontSize(8).FontColor("#64748b");
                    });
                });
            });

            var pdfBytes = document.GeneratePdf();
            var scopeLabel = canteenId.HasValue && canteenId.Value > 0
                ? $"Canteen_{canteenId.Value}"
                : "AllCanteens";
            var fileName = $"CanteenX_Settlement_{scopeLabel}_{report.FromDate}_to_{report.ToDate}.pdf";

            _ = _auditLog.LogAsync(
                adminId,
                adminName,
                RoleAdmin,
                "ExportSettlementPdf",
                "Settlement",
                scopeLabel,
                $"Exported PDF settlement report ({report.FromDate} to {report.ToDate}), Net Payout: Rs. {report.TotalNetPayable:N2}.",
                CancellationToken.None);

            return (pdfBytes, fileName);
        }

        // ==================== ADMIN TRANSACTIONS LEDGER & CSV EXPORT ====================

        public async Task<AdminTransactionsResponseDto> GetAdminTransactionsAsync(
            string? fromDate = null,
            string? toDate = null,
            string? paymentStatus = null,
            string? search = null,
            CancellationToken cancellationToken = default)
        {
            static decimal ParseMoney(string? raw) =>
                !string.IsNullOrWhiteSpace(raw) && decimal.TryParse(
                    raw,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var val) ? val : 0m;

            var nowIst = DateTime.UtcNow.AddMinutes(330);
            var defaultFromIst = new DateTime(nowIst.Year, nowIst.Month, 1);
            var defaultToIst = nowIst.Date;

            DateTime parsedFromIst = DateTime.TryParseExact(fromDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var f) ? f.Date : defaultFromIst;

            DateTime parsedToIst = DateTime.TryParseExact(toDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var t) ? t.Date : defaultToIst;

            if (parsedToIst < parsedFromIst)
                parsedToIst = parsedFromIst;

            var fromUtc = parsedFromIst.AddMinutes(-330);
            var toUtcExclusive = parsedToIst.AddDays(1).AddMinutes(-330);

            var query = _context.Orders
                .AsNoTracking()
                .Include(o => o.User)
                .Include(o => o.CanteenOrders)
                    .ThenInclude(co => co.Canteen)
                .Where(o => o.IsActive && o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(paymentStatus) && !paymentStatus.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (paymentStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(o => o.PaymentStatus == "Paid");
                else if (paymentStatus.Equals("Pending", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(o => o.PaymentStatus == "Pending" || o.PaymentStatus == "Unpaid");
                else if (paymentStatus.Equals("Failed", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(o => o.PaymentStatus == "Failed" || o.PaymentStatus == "Cancelled" || o.PaymentStatus == "Refunded");
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var cleanIdText = term.Replace("TXN-", "", StringComparison.OrdinalIgnoreCase).TrimStart('#');
                bool isOrderId = int.TryParse(cleanIdText, out int parsedOrderId);

                query = query.Where(o =>
                    (isOrderId && o.OrderId == parsedOrderId) ||
                    (o.User != null && (o.User.FullName.Contains(term) || o.User.Email!.Contains(term))) ||
                    o.CanteenOrders.Any(co => co.Canteen != null && co.Canteen.CanteenName.Contains(term)));
            }

            var rawOrders = await query
        .OrderByDescending(o => o.OrderId)
        .Select(o => new
        {
            o.OrderId,
            o.TotalAmount,
            o.PaymentStatus,
            o.CreatedAt,
            StudentName = o.User != null ? o.User.FullName : "Student",
            StudentEmail = o.User != null ? o.User.Email : string.Empty,
            SubOrders = o.CanteenOrders
                .Select(co => new
                {
                    CanteenName = co.Canteen != null ? co.Canteen.CanteenName : null,
                    co.OrderStatus
                })
                .ToList()
        })
        .ToListAsync(cancellationToken);

            var rows = rawOrders.Select(o =>
            {
                var istTime = DateTime.SpecifyKind(o.CreatedAt, DateTimeKind.Utc).AddMinutes(330);

                var distinctCanteens = o.SubOrders
                    .Where(s => !string.IsNullOrWhiteSpace(s.CanteenName))
                    .Select(s => s.CanteenName!)
                    .Distinct()
                    .ToList();

                var distinctStatuses = o.SubOrders
                    .Where(s => !string.IsNullOrWhiteSpace(s.OrderStatus))
                    .Select(s => s.OrderStatus)
                    .Distinct()
                    .ToList();

                var orderSummary = distinctStatuses.Count == 1
                    ? distinctStatuses[0]
                    : (distinctStatuses.Count > 1 ? string.Join(" / ", distinctStatuses) : "Placed");

                return new AdminTransactionRowDto
                {
                    OrderId = o.OrderId,
                    TransactionRef = $"TXN-{istTime:yyyyMMdd}-{o.OrderId:D5}",
                    StudentName = o.StudentName,
                    StudentEmail = o.StudentEmail,
                    CanteenNames = distinctCanteens.Any() ? string.Join(", ", distinctCanteens) : "Campus Canteen",
                    SubOrdersCount = o.SubOrders.Count,
                    Amount = ParseMoney(o.TotalAmount),
                    PaymentStatus = string.IsNullOrWhiteSpace(o.PaymentStatus) ? "Pending" : o.PaymentStatus,
                    OrderSummaryStatus = orderSummary,
                    CreatedAtUtc = o.CreatedAt,
                    CreatedAtIst = istTime.ToString("dd MMM yyyy, hh:mm tt")
                };
            }).ToList();
            var paidRows = rows.Where(r => r.PaymentStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase)).ToList();
            var pendingRows = rows.Where(r =>
                r.PaymentStatus.Equals("Pending", StringComparison.OrdinalIgnoreCase) ||
                r.PaymentStatus.Equals("Unpaid", StringComparison.OrdinalIgnoreCase)).ToList();
            var failedRows = rows.Where(r =>
                r.PaymentStatus.Equals("Failed", StringComparison.OrdinalIgnoreCase) ||
                r.PaymentStatus.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) ||
                r.PaymentStatus.Equals("Refunded", StringComparison.OrdinalIgnoreCase)).ToList();

            return new AdminTransactionsResponseDto
            {
                FromDate = parsedFromIst.ToString("yyyy-MM-dd"),
                ToDate = parsedToIst.ToString("yyyy-MM-dd"),
                TotalTransactions = rows.Count,
                PaidCount = paidRows.Count,
                PendingCount = pendingRows.Count,
                FailedOrCancelledCount = failedRows.Count,
                TotalCollectedAmount = paidRows.Sum(r => r.Amount),
                TotalPendingAmount = pendingRows.Sum(r => r.Amount),
                Transactions = rows
            };
        }


        public async Task<AdminOrderHistoryResponseDto> GetAdminOrderHistoryAsync(
    int? canteenId = null,
    string? stage = null,
    string? fromDate = null,
    string? toDate = null,
    string? search = null,
    CancellationToken cancellationToken = default)
        {
            static decimal ParseMoney(string? raw) =>
                !string.IsNullOrWhiteSpace(raw) && decimal.TryParse(
                    raw,
                    System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var val) ? val : 0m;

            var canteensList = await _context.Canteens
                .AsNoTracking()
                .OrderBy(c => c.CanteenName)
                .Select(c => new AdminCanteenFilterOptionDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName
                })
                .ToListAsync(cancellationToken);

            var query = _context.CanteenOrders
                .AsNoTracking()
                .Where(co => co.Order.IsActive)
                .AsQueryable();

            if (canteenId.HasValue && canteenId.Value > 0)
            {
                query = query.Where(co => co.CanteenId == canteenId.Value);
            }

            string appliedFrom = string.Empty;
            string appliedTo = string.Empty;

            if (DateTime.TryParseExact(fromDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsedFromIst))
            {
                var fromUtc = parsedFromIst.Date.AddMinutes(-330);
                query = query.Where(co => co.CreatedAt >= fromUtc);
                appliedFrom = parsedFromIst.ToString("yyyy-MM-dd");
            }

            if (DateTime.TryParseExact(toDate?.Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsedToIst))
            {
                var toUtcExclusive = parsedToIst.Date.AddDays(1).AddMinutes(-330);
                query = query.Where(co => co.CreatedAt < toUtcExclusive);
                appliedTo = parsedToIst.ToString("yyyy-MM-dd");
            }

            if (!string.IsNullOrWhiteSpace(stage) && !stage.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                var targetStage = stage.Trim();
                query = query.Where(co =>
                    (co.OrderTracking != null && co.OrderTracking.CurrentStage == targetStage) ||
                    (co.OrderTracking == null && co.OrderStatus == targetStage));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                var numericText = term.TrimStart('#');
                bool isNumeric = int.TryParse(numericText, out int parsedId);

                query = query.Where(co =>
                    (isNumeric && (co.OrderId == parsedId || co.CanteenOrderId == parsedId)) ||
                    (co.Canteen != null && co.Canteen.CanteenName.Contains(term)) ||
                    (co.Order.User != null && (
                        co.Order.User.FullName.Contains(term) ||
                        co.Order.User.Email!.Contains(term))) ||
                    (co.OrderTracking != null && co.OrderTracking.PickupToken != null &&
                        co.OrderTracking.PickupToken.Contains(term)) ||
                    co.OrderItems.Any(oi => oi.ItemName.Contains(term)));
            }

            var rawRows = await query
                .OrderByDescending(co => co.CanteenOrderId)
                .Select(co => new
                {
                    co.CanteenOrderId,
                    co.OrderId,
                    co.CanteenId,
                    CanteenName = co.Canteen != null ? co.Canteen.CanteenName : "Campus Canteen",
                    co.Subtotal,
                    co.CreatedAt,
                    co.OrderStatus,
                    PaymentStatus = co.Order.PaymentStatus,
                    StudentName = co.Order.User != null ? co.Order.User.FullName : "Student",
                    StudentEmail = co.Order.User != null ? co.Order.User.Email : string.Empty,
                    TrackingStage = co.OrderTracking != null ? co.OrderTracking.CurrentStage : null,
                    PickupToken = co.OrderTracking != null ? co.OrderTracking.PickupToken : null,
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

            var orders = rawRows.Select(r =>
            {
                var lineItems = r.Items.Select(i => new AdminOrderItemDetailDto
                {
                    MenuItemId = i.MenuItemId,
                    ItemName = i.ItemName,
                    Quantity = i.Quantity,
                    UnitPrice = ParseMoney(i.UnitPrice),
                    SubTotal = ParseMoney(i.SubTotal)
                }).ToList();

                var placedUtc = r.PlacedAt ?? r.CreatedAt;
                var placedIst = DateTime.SpecifyKind(placedUtc, DateTimeKind.Utc).AddMinutes(330);
                string? estReadyIst = r.EstimatedReadyAt.HasValue
                    ? DateTime.SpecifyKind(r.EstimatedReadyAt.Value, DateTimeKind.Utc).AddMinutes(330).ToString("hh:mm tt")
                    : null;

                var currentStage = !string.IsNullOrWhiteSpace(r.TrackingStage)
                    ? r.TrackingStage
                    : (string.IsNullOrWhiteSpace(r.OrderStatus) ? "Order Placed" : r.OrderStatus);

                return new AdminOrderHistoryRowDto
                {
                    CanteenOrderId = r.CanteenOrderId,
                    OrderId = r.OrderId,
                    CanteenId = r.CanteenId,
                    CanteenName = r.CanteenName,
                    StudentName = string.IsNullOrWhiteSpace(r.StudentName) ? "Student" : r.StudentName,
                    StudentEmail = r.StudentEmail,
                    ItemsSummary = lineItems.Any()
                        ? string.Join(", ", lineItems.Select(i => $"{i.ItemName} x{i.Quantity}"))
                        : "No items",
                    TotalQuantity = lineItems.Sum(i => i.Quantity),
                    SubTotal = ParseMoney(r.Subtotal),
                    PaymentStatus = string.IsNullOrWhiteSpace(r.PaymentStatus) ? "Pending" : r.PaymentStatus,
                    CurrentStage = currentStage,
                    PickupToken = r.PickupToken,
                    PlacedAtUtc = placedUtc,
                    PlacedAtIst = placedIst.ToString("dd MMM yyyy, hh:mm tt"),
                    EstimatedReadyAtIst = estReadyIst,
                    Items = lineItems
                };
            }).ToList();

            int activeInProgress = orders.Count(o =>
                o.PaymentStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase) &&
                (o.CurrentStage.Equals("Order Placed", StringComparison.OrdinalIgnoreCase) ||
                 o.CurrentStage.Equals("Preparing", StringComparison.OrdinalIgnoreCase) ||
                 o.CurrentStage.Equals("Confirmed", StringComparison.OrdinalIgnoreCase)));

            int readyCount = orders.Count(o =>
                o.CurrentStage.Equals("Ready", StringComparison.OrdinalIgnoreCase));

            int pickedUpCount = orders.Count(o =>
                o.CurrentStage.Equals("Picked Up", StringComparison.OrdinalIgnoreCase) ||
                o.CurrentStage.Equals("Completed", StringComparison.OrdinalIgnoreCase));

            int cancelledOrUnpaid = orders.Count(o =>
                o.CurrentStage.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) ||
                !o.PaymentStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase));

            decimal totalPaidVal = orders
                .Where(o => o.PaymentStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase))
                .Sum(o => o.SubTotal);

            return new AdminOrderHistoryResponseDto
            {
                FromDate = appliedFrom,
                ToDate = appliedTo,
                TotalOrders = orders.Count,
                ActiveInProgressCount = activeInProgress,
                ReadyForPickupCount = readyCount,
                PickedUpCount = pickedUpCount,
                CancelledOrUnpaidCount = cancelledOrUnpaid,
                TotalPaidOrderValue = totalPaidVal,
                Canteens = canteensList,
                Orders = orders
            };
        }




    }
}