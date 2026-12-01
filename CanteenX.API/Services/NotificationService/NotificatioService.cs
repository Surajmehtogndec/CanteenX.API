using CanteenX.API.Data;
using CanteenX.API.DTOs.CanteenOwner;
using CanteenX.API.Model;
using CanteenX.API.Services.Audit;
using Microsoft.EntityFrameworkCore;

namespace CanteenX.API.Services.NotificationService
{
    public class NotificatioService : INotificationService
    {
        private readonly CanteenxdbContext _context;
        private readonly IAuditLogService _auditLog;

        public NotificatioService(
            CanteenxdbContext context,
            IAuditLogService auditLog)
        {
            _context = context;
            _auditLog = auditLog;
        }

        private async Task<string> ResolveUserNameAsync(
            string? userId,
            string fallback,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return fallback;

            var user = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.FullName, u.Email })
                .FirstOrDefaultAsync(ct);

            var name = !string.IsNullOrWhiteSpace(user?.FullName)
                ? user.FullName
                : user?.Email;

            return string.IsNullOrWhiteSpace(name) ? fallback : name;
        }

        // ==================== CANTEEN OWNER ====================

        public async Task<CanteenNotificationsResponseDto?> GetOwnerNotificationsAsync(
            string ownerUserId,
            string? filter = null,
            CancellationToken ct = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);

            if (canteen == null) return null;

            var query = _context.CanteenNotifications
                .AsNoTracking()
                .Where(n => n.CanteenId == canteen.CanteenId
                         && n.ParentNotificationId == null
                         && !n.IsClearedByOwner);

            var allThreads = await query
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => new
                {
                    n.NotificationId,
                    n.CanteenId,
                    n.SenderRole,
                    n.Title,
                    n.Message,
                    n.IsReadByOwner,
                    n.CreatedAt,
                    Replies = n.Replies
                        .OrderBy(r => r.CreatedAt)
                        .Select(r => new
                        {
                            r.NotificationId,
                            r.SenderRole,
                            r.Message,
                            r.IsReadByOwner,
                            r.CreatedAt
                        }).ToList()
                })
                .ToListAsync(ct);

            var mapped = allThreads.Select(t =>
            {
                bool hasUnreadReply = t.Replies.Any(r => r.SenderRole == "Admin" && !r.IsReadByOwner);
                bool isThreadRead = t.IsReadByOwner && !hasUnreadReply;
                var latestActivity = t.Replies.Any() ? t.Replies.Max(r => r.CreatedAt) : t.CreatedAt;

                return new
                {
                    LatestActivity = latestActivity,
                    Dto = new NotificationThreadDto
                    {
                        NotificationId = t.NotificationId,
                        CanteenId = t.CanteenId,
                        CanteenName = canteen.CanteenName,
                        SenderRole = t.SenderRole,
                        Title = t.Title,
                        Message = t.Message,
                        IsRead = isThreadRead,
                        CreatedAt = t.CreatedAt,
                        Replies = t.Replies.Select(r => new NotificationReplyDto
                        {
                            NotificationId = r.NotificationId,
                            SenderRole = r.SenderRole,
                            Message = r.Message,
                            CreatedAt = r.CreatedAt
                        }).ToList()
                    }
                };
            })
            .OrderByDescending(x => x.LatestActivity)
            .Select(x => x.Dto)
            .ToList();

            int unreadCount = mapped.Count(t => !t.IsRead);

            if (!string.IsNullOrWhiteSpace(filter))
            {
                if (filter.Equals("Unread", StringComparison.OrdinalIgnoreCase))
                    mapped = mapped.Where(t => !t.IsRead).ToList();
                else if (filter.Equals("Admin", StringComparison.OrdinalIgnoreCase))
                    mapped = mapped.Where(t => t.SenderRole == "Admin").ToList();
                else if (filter.Equals("Sent", StringComparison.OrdinalIgnoreCase))
                    mapped = mapped.Where(t => t.SenderRole == "CanteenOwner").ToList();
            }

            return new CanteenNotificationsResponseDto
            {
                CanteenId = canteen.CanteenId,
                CanteenName = canteen.CanteenName,
                UnreadCount = unreadCount,
                TotalThreadsCount = mapped.Count,
                Threads = mapped
            };
        }

        public async Task<int> GetOwnerUnreadCountAsync(string ownerUserId, CancellationToken ct = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);

            if (canteen == null) return 0;

            return await _context.CanteenNotifications
                .AsNoTracking()
                .Where(n => n.CanteenId == canteen.CanteenId
                         && n.ParentNotificationId == null
                         && !n.IsClearedByOwner
                         && (!n.IsReadByOwner || n.Replies.Any(r => r.SenderRole == "Admin" && !r.IsReadByOwner)))
                .CountAsync(ct);
        }

        public async Task<(bool Success, string Message)> SendOwnerMessageToAdminAsync(
            string ownerUserId,
            OwnerSendMessageDto dto,
            CancellationToken ct = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);

            if (canteen == null)
                return (false, "Canteen not found.");

            var entity = new CanteenNotification
            {
                CanteenId = canteen.CanteenId,
                ParentNotificationId = null,
                SenderRole = "CanteenOwner",
                SenderUserId = ownerUserId,
                Title = dto.Title.Trim(),
                Message = dto.Message.Trim(),
                IsReadByOwner = true,
                IsReadByAdmin = false,
                CreatedAt = DateTime.UtcNow
            };

            await _context.CanteenNotifications.AddAsync(entity, ct);
            await _context.SaveChangesAsync(ct);

            var ownerName = await ResolveUserNameAsync(ownerUserId, canteen.CanteenName, ct);
            await _auditLog.LogAsync(
                ownerUserId,
                ownerName,
                "CanteenOwner",
                "NotificationSent",
                "Notification",
                entity.NotificationId.ToString(),
                $"Sent message to Admin from '{canteen.CanteenName}': \"{entity.Title}\".",
                ct);

            return (true, "Message sent to Admin successfully.");
        }

        public async Task<(bool Success, string Message)> ReplyByOwnerAsync(
            string ownerUserId,
            int parentNotificationId,
            string message,
            CancellationToken ct = default)
        {
            var canteen = await _context.Canteens
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);

            if (canteen == null)
                return (false, "Canteen not found.");

            var parent = await _context.CanteenNotifications
                .Include(n => n.Replies)
                .FirstOrDefaultAsync(n => n.NotificationId == parentNotificationId
                                       && n.CanteenId == canteen.CanteenId
                                       && n.ParentNotificationId == null, ct);

            if (parent == null)
                return (false, "Original notification thread not found.");

            parent.IsReadByOwner = true;
            parent.IsReadByAdmin = false;
            parent.IsClearedByAdmin = false;
            foreach (var r in parent.Replies) r.IsReadByOwner = true;

            var reply = new CanteenNotification
            {
                CanteenId = canteen.CanteenId,
                ParentNotificationId = parent.NotificationId,
                SenderRole = "CanteenOwner",
                SenderUserId = ownerUserId,
                Title = $"Re: {parent.Title}",
                Message = message.Trim(),
                IsReadByOwner = true,
                IsReadByAdmin = false,
                CreatedAt = DateTime.UtcNow
            };

            await _context.CanteenNotifications.AddAsync(reply, ct);
            await _context.SaveChangesAsync(ct);

            var ownerName = await ResolveUserNameAsync(ownerUserId, canteen.CanteenName, ct);
            await _auditLog.LogAsync(
                ownerUserId,
                ownerName,
                "CanteenOwner",
                "NotificationReply",
                "Notification",
                parent.NotificationId.ToString(),
                $"Replied to Admin on thread \"{parent.Title}\" ({canteen.CanteenName}).",
                ct);

            return (true, "Reply sent to Admin.");
        }

        public async Task<bool> MarkReadByOwnerAsync(string ownerUserId, int notificationId, CancellationToken ct = default)
        {
            var canteen = await _context.Canteens.AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);
            if (canteen == null) return false;

            var thread = await _context.CanteenNotifications
                .Include(n => n.Replies)
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId && n.CanteenId == canteen.CanteenId, ct);

            if (thread == null) return false;

            thread.IsReadByOwner = true;
            foreach (var r in thread.Replies) r.IsReadByOwner = true;

            await _context.SaveChangesAsync(ct);
            return true;
        }

        public async Task<bool> MarkAllReadByOwnerAsync(string ownerUserId, CancellationToken ct = default)
        {
            var canteen = await _context.Canteens.AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);
            if (canteen == null) return false;

            var unreadItems = await _context.CanteenNotifications
                .Where(n => n.CanteenId == canteen.CanteenId && !n.IsReadByOwner)
                .ToListAsync(ct);

            foreach (var item in unreadItems)
                item.IsReadByOwner = true;

            await _context.SaveChangesAsync(ct);
            return true;
        }

        public async Task<bool> ClearByOwnerAsync(string ownerUserId, int notificationId, CancellationToken ct = default)
        {
            var canteen = await _context.Canteens.AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);
            if (canteen == null) return false;

            var thread = await _context.CanteenNotifications
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId
                                       && n.CanteenId == canteen.CanteenId
                                       && n.ParentNotificationId == null, ct);

            if (thread == null) return false;

            thread.IsClearedByOwner = true;
            thread.IsReadByOwner = true;
            await _context.SaveChangesAsync(ct);
            return true;
        }

        public async Task<bool> ClearAllByOwnerAsync(string ownerUserId, CancellationToken ct = default)
        {
            var canteen = await _context.Canteens.AsNoTracking()
                .FirstOrDefaultAsync(c => c.UserId == ownerUserId, ct);
            if (canteen == null) return false;

            var threads = await _context.CanteenNotifications
                .Where(n => n.CanteenId == canteen.CanteenId
                         && n.ParentNotificationId == null
                         && !n.IsClearedByOwner)
                .ToListAsync(ct);

            foreach (var t in threads)
            {
                t.IsClearedByOwner = true;
                t.IsReadByOwner = true;
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }

        // ==================== ADMIN ====================

        public async Task<List<NotificationThreadDto>> GetAdminNotificationsAsync(int? canteenId = null, CancellationToken ct = default)
        {
            var query = _context.CanteenNotifications
                .AsNoTracking()
                .Where(n => n.ParentNotificationId == null && !n.IsClearedByAdmin);

            if (canteenId.HasValue && canteenId.Value > 0)
                query = query.Where(n => n.CanteenId == canteenId.Value);

            var rows = await query
                .OrderByDescending(n => n.CreatedAt)
                .Select(n => new
                {
                    n.NotificationId,
                    n.CanteenId,
                    CanteenName = n.Canteen.CanteenName,
                    n.SenderRole,
                    n.Title,
                    n.Message,
                    n.IsReadByAdmin,
                    n.CreatedAt,
                    Replies = n.Replies
                        .OrderBy(r => r.CreatedAt)
                        .Select(r => new
                        {
                            r.NotificationId,
                            r.SenderRole,
                            r.Message,
                            r.IsReadByAdmin,
                            r.CreatedAt
                        }).ToList()
                })
                .ToListAsync(ct);

            return rows.Select(t => new NotificationThreadDto
            {
                NotificationId = t.NotificationId,
                CanteenId = t.CanteenId,
                CanteenName = t.CanteenName,
                SenderRole = t.SenderRole,
                Title = t.Title,
                Message = t.Message,
                IsRead = t.IsReadByAdmin && !t.Replies.Any(r => r.SenderRole == "CanteenOwner" && !r.IsReadByAdmin),
                CreatedAt = t.CreatedAt,
                Replies = t.Replies.Select(r => new NotificationReplyDto
                {
                    NotificationId = r.NotificationId,
                    SenderRole = r.SenderRole,
                    Message = r.Message,
                    CreatedAt = r.CreatedAt
                }).ToList()
            }).ToList();
        }

        public async Task<(bool Success, string Message)> SendAdminNotificationAsync(
            string adminUserId,
            AdminSendNotificationDto dto,
            CancellationToken ct = default)
        {
            var adminName = await ResolveUserNameAsync(adminUserId, "Admin", ct);

            // Broadcast Mode: CanteenId == 0 -> Send to ALL registered canteens
            if (dto.CanteenId == 0)
            {
                var allCanteenIds = await _context.Canteens
                    .AsNoTracking()
                    .Select(c => c.CanteenId)
                    .ToListAsync(ct);

                if (!allCanteenIds.Any())
                    return (false, "No canteens found to broadcast.");

                var nowUtc = DateTime.UtcNow;
                var cleanTitle = dto.Title.Trim();
                var batch = allCanteenIds.Select(cid => new CanteenNotification
                {
                    CanteenId = cid,
                    ParentNotificationId = null,
                    SenderRole = "Admin",
                    SenderUserId = adminUserId,
                    Title = $"[Broadcast] {cleanTitle}",
                    Message = dto.Message.Trim(),
                    IsReadByOwner = false,
                    IsReadByAdmin = true,
                    CreatedAt = nowUtc
                }).ToList();

                await _context.CanteenNotifications.AddRangeAsync(batch, ct);
                await _context.SaveChangesAsync(ct);

                await _auditLog.LogAsync(
                    adminUserId,
                    adminName,
                    "Admin",
                    "AdminBroadcast",
                    "Notification",
                    "ALL",
                    $"Broadcasted \"{cleanTitle}\" to all {batch.Count} canteens.",
                    ct);

                return (true, $"Broadcast sent to all {batch.Count} canteens successfully.");
            }

            // Single Canteen Mode
            var targetCanteen = await _context.Canteens
                .AsNoTracking()
                .Where(c => c.CanteenId == dto.CanteenId)
                .Select(c => new { c.CanteenId, c.CanteenName })
                .FirstOrDefaultAsync(ct);

            if (targetCanteen == null)
                return (false, "Selected canteen does not exist.");

            var entity = new CanteenNotification
            {
                CanteenId = dto.CanteenId,
                ParentNotificationId = null,
                SenderRole = "Admin",
                SenderUserId = adminUserId,
                Title = dto.Title.Trim(),
                Message = dto.Message.Trim(),
                IsReadByOwner = false,
                IsReadByAdmin = true,
                CreatedAt = DateTime.UtcNow
            };

            await _context.CanteenNotifications.AddAsync(entity, ct);
            await _context.SaveChangesAsync(ct);

            await _auditLog.LogAsync(
                adminUserId,
                adminName,
                "Admin",
                "NotificationSent",
                "Notification",
                entity.NotificationId.ToString(),
                $"Sent notification \"{entity.Title}\" to '{targetCanteen.CanteenName}'.",
                ct);

            return (true, "Notification sent to canteen successfully.");
        }

        public async Task<(bool Success, string Message)> ReplyByAdminAsync(
            string adminUserId,
            int parentNotificationId,
            string message,
            CancellationToken ct = default)
        {
            var parent = await _context.CanteenNotifications
                .Include(n => n.Replies)
                .Include(n => n.Canteen)
                .FirstOrDefaultAsync(n => n.NotificationId == parentNotificationId && n.ParentNotificationId == null, ct);

            if (parent == null)
                return (false, "Notification thread not found.");

            parent.IsReadByAdmin = true;
            parent.IsReadByOwner = false;
            parent.IsClearedByOwner = false;
            foreach (var r in parent.Replies) r.IsReadByAdmin = true;

            var reply = new CanteenNotification
            {
                CanteenId = parent.CanteenId,
                ParentNotificationId = parent.NotificationId,
                SenderRole = "Admin",
                SenderUserId = adminUserId,
                Title = $"Re: {parent.Title}",
                Message = message.Trim(),
                IsReadByOwner = false,
                IsReadByAdmin = true,
                CreatedAt = DateTime.UtcNow
            };

            await _context.CanteenNotifications.AddAsync(reply, ct);
            await _context.SaveChangesAsync(ct);

            var adminName = await ResolveUserNameAsync(adminUserId, "Admin", ct);
            await _auditLog.LogAsync(
                adminUserId,
                adminName,
                "Admin",
                "NotificationReply",
                "Notification",
                parent.NotificationId.ToString(),
                $"Replied to '{parent.Canteen?.CanteenName ?? "Canteen"}' on thread \"{parent.Title}\".",
                ct);

            return (true, "Reply sent to Canteen Owner.");
        }

        public async Task<bool> ClearByAdminAsync(int notificationId, CancellationToken ct = default)
        {
            var thread = await _context.CanteenNotifications
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId && n.ParentNotificationId == null, ct);

            if (thread == null) return false;

            thread.IsClearedByAdmin = true;
            thread.IsReadByAdmin = true;
            await _context.SaveChangesAsync(ct);
            return true;
        }

        public async Task<List<CanteenDropdownDto>> GetCanteensDropdownAsync(CancellationToken ct = default)
        {
            return await _context.Canteens
                .AsNoTracking()
                .OrderBy(c => c.CanteenName)
                .Select(c => new CanteenDropdownDto
                {
                    CanteenId = c.CanteenId,
                    CanteenName = c.CanteenName
                })
                .ToListAsync(ct);
        }

        public async Task<bool> MarkReadByAdminAsync(int notificationId, CancellationToken ct = default)
        {
            var thread = await _context.CanteenNotifications
                .Include(n => n.Replies)
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId && n.ParentNotificationId == null, ct);

            if (thread == null) return false;

            thread.IsReadByAdmin = true;
            foreach (var r in thread.Replies)
                r.IsReadByAdmin = true;

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}