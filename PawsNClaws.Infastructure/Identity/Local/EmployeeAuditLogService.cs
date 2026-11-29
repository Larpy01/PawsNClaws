using Microsoft.EntityFrameworkCore;
using PawsNClaws.Application;
using PawsNClaws.Application.Features.Employees.DTOs;
using PawsNClaws.Application.Features.Employees.Interfaces;
using PawsNClaws.Infastructure.Persistence.Local;

namespace PawsNClaws.Infastructure.Identity.Local;

public sealed class EmployeeAuditLogService
    : IEmployeeAuditLogService
{
    private readonly LocalDbContext _db;

    public EmployeeAuditLogService(LocalDbContext db)
    {
        _db = db;
    }

    public Task<EmployeeAuditLogPageDto> GetPageAsync(
        int page,
        int pageSize,
        string? name,
        string? action,
        DateTime? fromUtc,
        DateTime? untilUtc,
        CancellationToken cancellationToken = default) =>
        ReadPageAsync(page, pageSize, false, null, name, action, fromUtc, untilUtc, cancellationToken);

    public Task<EmployeeAuditLogPageDto> GetSystemPageAsync(int page, Guid? account, string? action,
        DateTime? fromUtc, DateTime? untilUtc, CancellationToken token) =>
        ReadPageAsync(page, TablePagination.PageSize, true, account, null, action, fromUtc, untilUtc, token);

    private async Task<EmployeeAuditLogPageDto> ReadPageAsync(int page, int pageSize, bool system,
        Guid? account, string? name, string? action, DateTime? fromUtc, DateTime? untilUtc, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.EmployeeAuditLogs
            .AsNoTracking();
        if (!system)
        {
            var technicalUsers = from membership in _db.UserRoles
                                 join role in _db.Roles on membership.RoleId equals role.Id
                                 where role.Name == LocalRoles.SuperAdmin
                                 select membership.UserId;
            query = query.Where(log => !log.Action.StartsWith("Security.") &&
                !technicalUsers.Contains(log.ActorUserId) && !technicalUsers.Contains(log.TargetUserId));
        }
        if (account.HasValue) query = query.Where(log => log.ActorUserId == account || log.TargetUserId == account);
        if (!string.IsNullOrEmpty(name))
        {
            var matchingUsers = _db.Users.Where(user => (user.FirstName + " " + user.LastName).Contains(name))
                .Select(user => user.Id);
            query = query.Where(log => matchingUsers.Contains(log.ActorUserId) || matchingUsers.Contains(log.TargetUserId));
        }
        if (!string.IsNullOrEmpty(action)) query = query.Where(log => log.Action == action);
        if (fromUtc.HasValue) query = query.Where(log => log.CreatedAtUtc >= fromUtc);
        if (untilUtc.HasValue) query = query.Where(log => log.CreatedAtUtc < untilUtc);

        var totalCount = await query.CountAsync(cancellationToken);

        // Avoid integer overflow from an untrusted page parameter.
        long skip = ((long)page - 1) * pageSize;

        if (skip >= totalCount)
        {
            return new EmployeeAuditLogPageDto(
                Array.Empty<EmployeeAuditLogDto>(),
                page,
                pageSize,
                totalCount);
        }

        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((int)skip)
            .Take(pageSize)
            .Select(x => new EmployeeAuditLogDto(
                x.Id,
                x.ActorUserId,
                x.TargetUserId,
                x.Action,
                x.OldValue,
                x.NewValue,
                x.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        var userIds = items.SelectMany(item => new[] { item.ActorUserId, item.TargetUserId }).Distinct().ToArray();
        var users = await _db.Users.AsNoTracking().Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName })
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim(), cancellationToken);
        string? NameFor(Guid id) => users.TryGetValue(id, out var name) && name.Length > 0 ? name : null;

        return new EmployeeAuditLogPageDto(
            items.Select(item => item with
            {
                ActorName = NameFor(item.ActorUserId),
                TargetName = NameFor(item.TargetUserId)
            }).ToArray(),
            page,
            pageSize,
            totalCount);
    }
}
