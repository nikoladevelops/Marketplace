using System.ComponentModel.DataAnnotations;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Chat;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Database;
using Marketplace.Api.Infrastructure.Storage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.Features.Admin;

public sealed record AdminUserResponse(
    string Id,
    string UserName,
    string Email,
    IReadOnlyList<string> Roles,
    AccountStatus Status,
    string? BanReason,
    DateTime? BannedAtUtc,
    DateTime CreatedAtUtc,
    int AdCount,
    int ReportCount,
    int PendingReportCount,
    int BlockedByCount);

public sealed record AdminUserQuery(
    [FromQuery(Name = "search")] string? Search,
    [FromQuery(Name = "role")] string? Role,
    [FromQuery(Name = "reported")] bool? Reported,
    [FromQuery(Name = "banned")] bool? Banned,
    [FromQuery(Name = "page")] int? Page,
    [FromQuery(Name = "pageSize")] int? PageSize);

public sealed record BanRequest([property: StringLength(AppUser.BanReasonMax)] string? Reason);

public sealed record ReportResponse(
    int Id,
    string ReporterUserName,
    string ReportedUserName,
    int AdId,
    string AdTitle,
    ReportReason Reason,
    string Description,
    ReportStatus Status,
    DateTime CreatedAtUtc,
    string? ReviewedByUserName,
    DateTime? ReviewedAtUtc,
    ReportAction? ActionTaken);

public sealed record ReportChatLogResponse(ReportResponse Report, IReadOnlyList<ChatMessageResponse> Messages);

public sealed record ResolveReportRequest(ReportAction Action);

public sealed record BanHistoryResponse(BanAction Action, string? Reason, string? AdminUserName, DateTime PerformedAtUtc);

// Everything here requires the Admin role. Admins cannot ban, delete or change the roles of
// themselves or other admins, so one compromised admin cannot lock everyone else out.
// Demoting an admin is done on the server: dotnet run -- user:remove-role --user x --role Admin.
public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/admin").WithTags("Admin").RequireAuthorization(p => p.RequireRole(Roles.Admin));

        admin.MapGet("/users", ListUsersAsync).WithName("AdminListUsers");
        admin.MapGet("/users/{userId}/ban-history", GetBanHistoryAsync).WithName("AdminGetBanHistory");
        admin.MapPost("/users/{userId}/ban", BanAsync).WithName("AdminBanUser").Produces(204).ProducesValidationProblem().ProducesProblem(403).ProducesProblem(409);
        admin.MapPost("/users/{userId}/unban", UnbanAsync).WithName("AdminUnbanUser").Produces(204).ProducesProblem(403).ProducesProblem(409);
        admin.MapPut("/users/{userId}/roles/{role}", AddRoleAsync).WithName("AdminAddRole").Produces(204).ProducesValidationProblem().ProducesProblem(403).ProducesProblem(409);
        admin.MapDelete("/users/{userId}/roles/{role}", RemoveRoleAsync).WithName("AdminRemoveRole").Produces(204).ProducesValidationProblem().ProducesProblem(403);
        admin.MapDelete("/users/{userId}", DeleteUserAsync).WithName("AdminDeleteUser").Produces(204).ProducesProblem(403);

        admin.MapGet("/reports", ListReportsAsync).WithName("AdminListReports");
        admin.MapGet("/reports/{id:int}/chat", GetReportChatAsync).WithName("AdminGetReportChat").Produces<ReportChatLogResponse>().ProducesProblem(404);
        admin.MapPost("/reports/{id:int}/resolve", ResolveReportAsync).WithName("AdminResolveReport").Produces(204).ProducesProblem(409);
    }

    private static async Task<Ok<PagedResult<AdminUserResponse>>> ListUsersAsync([AsParameters] AdminUserQuery query, AppDbContext db, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalize(query.Page, query.PageSize, 20, 100);
        IQueryable<AppUser> users = db.Users.AsNoTracking();

        string search = TextRules.Cut(TextRules.CleanLine(query.Search), Ads.AdEndpoints.MaxSearchLength);

        if (search.Length > 0)
        {
            string like = Ads.AdQueries.LikeContains(search);
            users = users.Where(u => EF.Functions.ILike(u.UserName!, like, @"\") || EF.Functions.ILike(u.Email!, like, @"\"));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            string? role = Roles.All.FirstOrDefault(r => r.Equals(query.Role.Trim(), StringComparison.OrdinalIgnoreCase));
            var members = db.UserIdsInRole(role ?? "");
            users = users.Where(u => members.Contains(u.Id));
        }

        if (query.Reported == true)
        {
            users = users.Where(u => db.ChatReports.Any(r => r.ReportedUserId == u.Id));
        }

        if (query.Banned is { } banned)
        {
            users = users.Where(u => (u.Status == AccountStatus.Banned) == banned);
        }

        int total = await users.CountAsync(ct);

        var rows = await users
            .OrderBy(u => u.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new
            {
                u.Id, u.UserName, u.Email, u.Status, u.BanReason, u.BannedAtUtc, u.CreatedAtUtc,
                Roles = db.UserRoles.Where(ur => ur.UserId == u.Id).Join(db.Roles, ur => ur.RoleId, r => r.Id, (_, r) => r.Name!).ToList(),
                AdCount = db.Ads.Count(a => a.OwnerId == u.Id),
                ReportCount = db.ChatReports.Count(r => r.ReportedUserId == u.Id),
                PendingReportCount = db.ChatReports.Count(r => r.ReportedUserId == u.Id && r.Status == ReportStatus.Pending),
                BlockedByCount = db.UserBlocks.Count(b => b.BlockedId == u.Id),
            })
            .ToListAsync(ct);

        var items = rows.Select(u => new AdminUserResponse(u.Id, u.UserName!, u.Email!, u.Roles.Order().ToList(), u.Status, u.BanReason,
            u.BannedAtUtc, u.CreatedAtUtc, u.AdCount, u.ReportCount, u.PendingReportCount, u.BlockedByCount)).ToList();

        return TypedResults.Ok(new PagedResult<AdminUserResponse>(items, page, pageSize, total));
    }

    private static async Task<Ok<List<BanHistoryResponse>>> GetBanHistoryAsync(string userId, AppDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.UserBanHistory.AsNoTracking()
            .Where(h => h.UserId == userId)
            .OrderByDescending(h => h.PerformedAtUtc)
            .Select(h => new BanHistoryResponse(h.Action, h.Reason, h.AdminUser != null ? h.AdminUser.UserName : null, h.PerformedAtUtc))
            .ToListAsync(ct));

    // The body is optional: a ban without a reason needs no JSON at all.
    private static async Task<IResult> BanAsync(
        string userId, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] BanRequest? request, HttpContext http, UserManager<AppUser> users, UserSessions sessions, AppDbContext db, IHubContext<ChatHub, IChatHubClient> hub)
    {
        string adminId = http.User.GetUserId();

        if (await GuardTargetAsync(userId, adminId, users) is { } refused)
        {
            return refused;
        }

        string? reason = string.IsNullOrWhiteSpace(request?.Reason) ? null : TextRules.Clean(request.Reason);

        if (reason?.Length > AppUser.BanReasonMax)
        {
            return Problems.Validation("reason", TextRules.TooLong(AppUser.BanReasonMax));
        }

        AppUser target = (await users.FindByIdAsync(userId))!;

        if (target.Status == AccountStatus.Banned)
        {
            return Problems.Conflict("already_banned", $"{target.UserName} is already banned.");
        }

        await BanUserAsync(target, reason, adminId, sessions, hub, db);

        return TypedResults.NoContent();
    }

    // Shared by "ban" and "resolve report with ban".
    private static async Task BanUserAsync(
        AppUser target, string? reason, string adminId, UserSessions sessions, IHubContext<ChatHub, IChatHubClient> hub, AppDbContext db)
    {
        RecordBan(target, reason, adminId, db);
        await db.SaveChangesAsync();
        await EndSuspendedSessionsAsync(target, sessions, hub);
    }

    private static void RecordBan(AppUser target, string? reason, string adminId, AppDbContext db)
    {
        target.Status = AccountStatus.Banned;
        target.BanReason = string.IsNullOrWhiteSpace(reason) ? null : reason;
        target.BannedAtUtc = DateTime.UtcNow;
        target.BannedByUserId = adminId;

        db.UserBanHistory.Add(new UserBanHistory { UserId = target.Id, AdminUserId = adminId, Action = BanAction.Ban, Reason = target.BanReason });
    }

    // Tell open browser tabs first (they show the "suspended" page), then end every session.
    private static async Task EndSuspendedSessionsAsync(AppUser target, UserSessions sessions, IHubContext<ChatHub, IChatHubClient> hub)
    {
        await hub.Clients.User(target.Id).AccountSuspended();
        await sessions.EndAllAsync(target);
    }

    private static async Task<IResult> UnbanAsync(string userId, HttpContext http, UserManager<AppUser> users, UserSessions sessions, AppDbContext db)
    {
        string adminId = http.User.GetUserId();

        if (await GuardTargetAsync(userId, adminId, users) is { } refused)
        {
            return refused;
        }

        AppUser target = (await users.FindByIdAsync(userId))!;

        if (target.Status == AccountStatus.Active)
        {
            return Problems.Conflict("not_banned", $"{target.UserName} is not banned.");
        }

        target.Status = AccountStatus.Active;
        target.BanReason = null;
        target.BannedAtUtc = null;
        target.BannedByUserId = null;

        db.UserBanHistory.Add(new UserBanHistory { UserId = target.Id, AdminUserId = adminId, Action = BanAction.Unban });
        await db.SaveChangesAsync();
        await sessions.EndAllAsync(target);

        return TypedResults.NoContent();
    }

    private static Task<IResult> AddRoleAsync(string userId, string role, HttpContext http, UserManager<AppUser> users, UserSessions sessions) =>
        ChangeRoleAsync(userId, role, add: true, http, users, sessions);

    private static Task<IResult> RemoveRoleAsync(string userId, string role, HttpContext http, UserManager<AppUser> users, UserSessions sessions) =>
        ChangeRoleAsync(userId, role, add: false, http, users, sessions);

    private static async Task<IResult> ChangeRoleAsync(string userId, string role, bool add, HttpContext http, UserManager<AppUser> users, UserSessions sessions)
    {
        string? roleName = Roles.All.FirstOrDefault(r => r.Equals(role, StringComparison.OrdinalIgnoreCase));

        if (roleName is null)
        {
            return Problems.Validation("role", $"Unknown role. Use one of: {string.Join(", ", Roles.All)}.");
        }

        if (await GuardTargetAsync(userId, http.User.GetUserId(), users) is { } refused)
        {
            return refused;
        }

        AppUser target = (await users.FindByIdAsync(userId))!;

        // Admins are protected from other admins, so a suspended admin could never be unsuspended here.
        if (add && roleName == Roles.Admin && target.Status == AccountStatus.Banned)
        {
            return Problems.Conflict("target_banned", "Unsuspend this account before making it an admin.");
        }

        bool has = await users.IsInRoleAsync(target, roleName);

        if (has == add)
        {
            return TypedResults.NoContent();
        }

        IdentityResult result = add ? await users.AddToRoleAsync(target, roleName) : await users.RemoveFromRoleAsync(target, roleName);

        if (!result.Succeeded)
        {
            return Problems.Validation("role", string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        // Role claims are baked into cookies/tokens: ending the sessions forces a fresh sign-in with the new roles.
        await sessions.EndAllAsync(target);

        return TypedResults.NoContent();
    }

    private static async Task<IResult> DeleteUserAsync(
        string userId, HttpContext http, UserManager<AppUser> users, AccountDeletion deletion, CancellationToken ct)
    {
        if (await GuardTargetAsync(userId, http.User.GetUserId(), users) is { } refused)
        {
            return refused;
        }

        AppUser target = (await users.FindByIdAsync(userId))!;

        return await deletion.DeleteAsync(target, ct) is { } error
            ? Problems.Conflict("delete_failed", error)
            : TypedResults.NoContent();
    }

    // Admins may not act on themselves or on other admins. Returns null when the target is fine.
    private static async Task<IResult?> GuardTargetAsync(string targetId, string adminId, UserManager<AppUser> users)
    {
        if (targetId == adminId)
        {
            return Problems.Forbidden("self_modification", "You cannot do this to your own account.");
        }

        AppUser? target = await users.FindByIdAsync(targetId);

        if (target is null)
        {
            return Problems.NotFound("No such user.");
        }

        return await users.IsInRoleAsync(target, Roles.Admin)
            ? Problems.Forbidden("admin_target", "Administrators can only be changed from the server command line (dotnet run -- user:remove-role).")
            : null;
    }

    private static IQueryable<ReportResponse> ProjectReports(IQueryable<ChatReport> reports) =>
        reports.Select(r => new ReportResponse(
            r.Id, r.Reporter.UserName!, r.ReportedUser.UserName!, r.AdId, r.Ad.Title, r.Reason, r.Description, r.Status,
            r.CreatedAtUtc, r.ReviewedByAdmin != null ? r.ReviewedByAdmin.UserName : null, r.ReviewedAtUtc, r.ActionTaken));

    private static async Task<Ok<PagedResult<ReportResponse>>> ListReportsAsync(
        ReportStatus? status, string? reportedUserId, int? page, int? pageSize, AppDbContext db, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize, 20, 100);
        IQueryable<ChatReport> reports = db.ChatReports.AsNoTracking();

        if (status is not null)
        {
            reports = reports.Where(r => r.Status == status);
        }

        if (!string.IsNullOrEmpty(reportedUserId))
        {
            reports = reports.Where(r => r.ReportedUserId == reportedUserId);
        }

        int total = await reports.CountAsync(ct);
        var items = await ProjectReports(reports.OrderByDescending(r => r.CreatedAtUtc).Skip((p - 1) * size).Take(size)).ToListAsync(ct);

        return TypedResults.Ok(new PagedResult<ReportResponse>(items, p, size, total));
    }

    // Admins can read a private chat only through a report about it.
    private static async Task<IResult> GetReportChatAsync(int id, AppDbContext db, ChatService chat, CancellationToken ct)
    {
        var report = await ProjectReports(db.ChatReports.AsNoTracking().Where(r => r.Id == id)).FirstOrDefaultAsync(ct);

        if (report is null)
        {
            return Problems.NotFound("No such report.");
        }

        var ids = await db.ChatReports.Where(r => r.Id == id).Select(r => new { r.ReporterId, r.ReportedUserId }).FirstAsync(ct);
        var (messages, _) = await chat.GetMessagesAsync(report.AdId, ids.ReporterId, ids.ReportedUserId, null, 200, ct);

        return TypedResults.Ok(new ReportChatLogResponse(report, messages));
    }

    private static async Task<IResult> ResolveReportAsync(
        int id, ResolveReportRequest request, HttpContext http, AppDbContext db, UserManager<AppUser> users, UserSessions sessions, IHubContext<ChatHub, IChatHubClient> hub)
    {
        string adminId = http.User.GetUserId();
        ChatReport? report = await db.ChatReports.FirstOrDefaultAsync(r => r.Id == id);

        if (report is null)
        {
            return Problems.NotFound("No such report.");
        }

        if (report.Status == ReportStatus.Resolved)
        {
            return Problems.Conflict("already_resolved", "This report was already resolved.");
        }

        AppUser? target = null;

        if (request.Action == ReportAction.Banned)
        {
            if (await GuardTargetAsync(report.ReportedUserId, adminId, users) is { } refused)
            {
                return refused;
            }

            target = (await users.FindByIdAsync(report.ReportedUserId))!;
        }

        // Two admins can open the same report. Only the first decision counts: the update below
        // takes the report only while it is still pending (the row lock makes the second wait and
        // then find it resolved). Without it, one could dismiss while the other suspended, and the
        // report would say "dismissed" about a suspended user.
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            DateTime now = DateTime.UtcNow;
            int taken = await db.ChatReports
                .Where(r => r.Id == id && r.Status == ReportStatus.Pending)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(r => r.Status, ReportStatus.Resolved)
                    .SetProperty(r => r.ActionTaken, request.Action)
                    .SetProperty(r => r.ReviewedByAdminId, adminId)
                    .SetProperty(r => r.ReviewedAtUtc, now));

            if (taken == 0)
            {
                return Problems.Conflict("already_resolved", "This report was already resolved.");
            }

            if (target is { Status: not AccountStatus.Banned })
            {
                RecordBan(target, $"Report #{report.Id}: {report.Reason}", adminId, db);
                await db.SaveChangesAsync();
            }
            else
            {
                target = null; // already suspended: nothing more to do
            }

            await transaction.CommitAsync();
        }

        if (target is not null)
        {
            await EndSuspendedSessionsAsync(target, sessions, hub);
        }

        return TypedResults.NoContent();
    }
}
