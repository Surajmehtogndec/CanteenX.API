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

            var query = _context.AdminAuditLogs.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(role) && !role.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                if (role.Equals("CanteenOwner", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(a => a.UserRole == "CanteenOwner" || a.UserRole == "CanteenStaff");
                else
                    query = query.Where(a => a.UserRole == role);
            }

            if (!string.IsNullOrWhiteSpace(actionType) && !actionType.Equals("All", StringComparison.OrdinalIgnoreCase))
                query = query.Where(a => a.ActionType == actionType);

            if (!string.IsNullOrWhiteSpace(fromDate) &&
                DateTime.TryParseExact(fromDate.Trim(), "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var parsedFrom))
            {
                var fromUtc = parsedFrom.Date.AddMinutes(-330);
                query = query.Where(a => a.CreatedAt >= fromUtc);
            }

            if (!string.IsNullOrWhiteSpace(toDate) &&
                DateTime.TryParseExact(toDate.Trim(), "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var parsedTo))
            {
                var toUtcExclusive = parsedTo.Date.AddDays(1).AddMinutes(-330);
                query = query.Where(a => a.CreatedAt < toUtcExclusive);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(a =>
                    a.AdminName.ToLower().Contains(term) ||
                    a.UserRole.ToLower().Contains(term) ||
                    a.ActionType.ToLower().Contains(term) ||
                    a.EntityName.ToLower().Contains(term) ||
                    (a.TargetId != null && a.TargetId.ToLower().Contains(term)) ||
                    a.Details.ToLower().Contains(term));
            }

            return await query
                .OrderByDescending(a => a.CreatedAt)
                .Take(limit)
                .Select(a => new AdminAuditLogDto
                {
                    AuditLogId = a.AuditLogId,
                    AdminName = a.AdminName,
                    UserRole = a.UserRole,
                    ActionType = a.ActionType,
                    EntityName = a.EntityName,
                    TargetId = a.TargetId,
                    Details = a.Details,
                    CreatedAt = a.CreatedAt
                })
                .ToListAsync(cancellationToken);
        }
    }
}