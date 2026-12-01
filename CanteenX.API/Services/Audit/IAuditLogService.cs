namespace CanteenX.API.Services.Audit
{
    public interface IAuditLogService
    {
        Task LogAsync(
            string userId,
            string userName,
            string userRole,
            string actionType,
            string entityName,
            string? targetId,
            string details,
            CancellationToken cancellationToken = default);
    }
}
