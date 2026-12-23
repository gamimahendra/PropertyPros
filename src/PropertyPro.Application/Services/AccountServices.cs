using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Services;

public class AuthService(IAppDbContext db, ITokenService tokens, IPasswordService passwords, IAuditService audit, ICurrentUser currentUser, ISessionGuard sessions,
    ISubscriptionAccess access)
{
    /// <summary>Token plus the user's organization and subscription state.</summary>
    private async Task<LoginResponse> IssueAsync(User user, string role, CancellationToken ct)
    {
        var dto = await DtoAsync(user, role, ct);
        var (token, expires) = tokens.CreateToken(user, role, dto.Organization?.IsInternal == true);
        return new LoginResponse(token, expires, dto);
    }

    private async Task<CurrentUserDto> DtoAsync(User user, string role, CancellationToken ct)
    {
        OrganizationSummaryDto? org = null;
        if (user.OrganizationId is { } orgId && await access.GetAsync(orgId, ct) is { } a)
            org = new OrganizationSummaryDto(a.OrganizationId, a.Name, a.OrganizationType, a.IsInternal, a.Status, a.State, a.PlanName, a.StartDate, a.EndDate,
                a.RemainingDays, (a.IsInternal ? PlanFeatures.All : PlanFeatures.All.Where(a.Features.Contains)).ToList());
        return new CurrentUserDto(user.Id, user.FullName, user.Email, role, user.AgentId, user.Phone, org,
            role == RoleNames.Admin && org?.IsInternal == true, user.MustChangePassword);
    }

    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    /// <summary>Verified against unknown emails so response time does not reveal which accounts exist.</summary>
    private static string? _dummyHash;

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var normalized = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.IgnoreTenant().Include(u => u.Role).FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        const string invalid = "Invalid email or password.";
        if (user is null)
        {
            _dummyHash ??= passwords.Hash(new User(), Guid.NewGuid().ToString("N"));
            passwords.Verify(new User { PasswordHash = _dummyHash }, request.Password);
            throw new ValidationException("email", invalid);
        }
        if (user.LockoutEnd.HasValue && user.LockoutEnd > DateTime.UtcNow)
            throw new ValidationException("email", "Too many failed attempts. Try again in a few minutes.");
        if (!passwords.Verify(user, request.Password))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.Add(LockoutDuration);
                user.FailedLoginCount = 0;
            }
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("LoginFailed", nameof(User), user.Id, user.Email, ct);
            throw new ValidationException("email", invalid);
        }
        if (!user.IsActive) throw new ValidationException("email", "This account has been deactivated. Please contact the administrator.");
        var roleName = user.Role?.Name ?? RoleNames.Sales;
        if (roleName != RoleNames.Customer)
        {
            // Staff always belong to an organization; its status decides whether they may sign in at all.
            var org = user.OrganizationId is { } orgId ? await access.GetAsync(orgId, ct) : null;
            if (org is null) throw new ValidationException("email", "This account is not linked to an organization. Please contact PropertyPro.");
            switch (org.State)
            {
                case AccessStates.PendingApproval:
                    throw new ValidationException("email", "Your registration is waiting for approval. Our team will contact you shortly.");
                case AccessStates.Rejected:
                    throw new ValidationException("email", "Your registration was not approved. Please contact PropertyPro for details.");
                case AccessStates.Suspended:
                    throw new ValidationException("email", "Your organization's account is suspended. Please contact PropertyPro.");
            }
        }

        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.LastLoginDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        var role = roleName;
        await audit.LogAsync("Login", nameof(User), user.Id, $"{user.Email} ({role})", ct, user.Id, user.FullName);
        return await IssueAsync(user, role, ct);
    }

    /// <summary>Public sign-up for website visitors (Customer role: favourites, pre-filled enquiries — no admin access).</summary>
    public async Task<LoginResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        PasswordPolicy.Validate(request.Password, "password");
        var email = request.Email.Trim();
        var normalized = email.ToUpperInvariant();
        if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == normalized, ct))
            throw new ValidationException("email", "An account with this email already exists. Try signing in instead.");
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == RoleNames.Customer, ct) ?? throw new InvalidOperationException("Customer role is missing — run the database setup script.");
        var user = new User
        {
            FullName = request.FullName.Trim(), Email = email, NormalizedEmail = normalized, Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            RoleId = role.Id, IsActive = true, LastLoginDate = DateTime.UtcNow
        };
        user.PasswordHash = passwords.Hash(user, request.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Registered", nameof(User), user.Id, user.Email, ct, user.Id, user.FullName);
        var (token, expires) = tokens.CreateToken(user, role.Name);
        return new LoginResponse(token, expires, new CurrentUserDto(user.Id, user.FullName, user.Email, role.Name, null, user.Phone));
    }

    public async Task<CurrentUserDto> UpdateProfileAsync(UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct) ?? throw new NotFoundException("User", currentUser.UserId ?? 0);
        user.FullName = request.FullName.Trim();
        user.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        user.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await DtoAsync(user, user.Role?.Name ?? "", ct);
    }

    public async Task<CurrentUserDto> MeAsync(CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct)
                   ?? throw new NotFoundException("User", currentUser.UserId ?? 0);
        if (!user.IsActive) throw new ForbiddenException("Your account is disabled.");
        return await DtoAsync(user, user.Role?.Name ?? "", ct);
    }

    /// <summary>
    /// Changes the caller's password, signs out every other session of the account and returns a fresh token
    /// for the current browser so the person stays signed in here.
    /// </summary>
    public async Task<LoginResponse> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == currentUser.UserId, ct) ?? throw new NotFoundException("User", currentUser.UserId ?? 0);
        if (!passwords.Verify(user, request.CurrentPassword)) throw new ValidationException("currentPassword", "Current password is incorrect.");
        PasswordPolicy.Validate(request.NewPassword, "newPassword");
        if (passwords.Verify(user, request.NewPassword)) throw new ValidationException("newPassword", "Choose a password different from the current one.");
        user.PasswordHash = passwords.Hash(user, request.NewPassword);
        user.MustChangePassword = false;
        user.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await sessions.RevokeAllAsync(user.Id, ct);
        await audit.LogAsync("PasswordChanged", nameof(User), user.Id, null, ct);
        return await IssueAsync(user, user.Role?.Name ?? RoleNames.Sales, ct);
    }

    /// <summary>Server-side sign-out: every token issued to the caller so far stops working.</summary>
    public async Task LogoutAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not { } id) return;
        await sessions.RevokeAllAsync(id, ct);
        await audit.LogAsync("Logout", nameof(User), id, null, ct);
    }
}

public static class PasswordPolicy
{
    public static void Validate(string password, string field)
    {
        var ok = password.Length >= 8 && password.Any(char.IsUpper) && password.Any(char.IsLower) && password.Any(char.IsDigit);
        if (!ok) throw new ValidationException(field, "Password must be at least 8 characters and include upper-case, lower-case and a number.");
    }
}

public class UserService(IAppDbContext db, IPasswordService passwords, IAuditService audit, ICurrentUser currentUser, ISessionGuard sessions, SubscriptionLimits limits)
{
    public static readonly Dictionary<string, string[]> RolePermissions = new()
    {
        [RoleNames.Admin] = ["Full access", "Dashboard", "Properties (all)", "Leads (all)", "Customers", "Site Visits", "Follow-ups", "Agents", "Reports", "Documents", "Master Data", "Users & Roles", "Audit Log", "Settings"],
        [RoleNames.Agent] = ["Dashboard (own)", "Properties (assigned)", "Leads (assigned)", "Customers (own)", "Site Visits (own)", "Follow-ups (own)", "Documents (assigned properties)"],
        [RoleNames.Sales] = ["Dashboard", "Properties (view)", "Leads (all)", "Customers", "Site Visits", "Follow-ups"],
    };

    public async Task<IReadOnlyList<UserDto>> ListAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().OrderBy(u => u.FullName)
            .Select(u => new UserDto(u.Id, u.FullName, u.Email, u.Phone, u.Role != null ? u.Role.Name : "", u.RoleId, u.AgentId,
                u.Agent != null ? u.Agent.FullName : null, u.IsActive, u.LastLoginDate, u.CreatedDate))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<RoleDto>> RolesAsync(CancellationToken ct)
    {
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.Name, r.Description, Count = r.Users.Count() }).ToListAsync(ct);
        return roles.Select(r => new RoleDto(r.Id, r.Name, r.Description, r.Count, RolePermissions.GetValueOrDefault(r.Name, []))).ToList();
    }

    public async Task<UserDto> CreateAsync(UserUpsertDto dto, CancellationToken ct)
    {
        Guard.Against(string.IsNullOrWhiteSpace(dto.Password), nameof(dto.Password), "Password is required for new users.");
        PasswordPolicy.Validate(dto.Password!, nameof(dto.Password));
        var normalized = dto.Email.Trim().ToUpperInvariant();
        if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == normalized, ct)) throw new ConflictException("A user with this email already exists.");
        if (dto.IsActive) await limits.EnsureCanAddAsync(SubscriptionLimits.Users, ct);
        // New staff join the administrator's own organization.
        var user = new User { OrganizationId = currentUser.OrganizationId ?? throw new ForbiddenException("Your account is not linked to an organization.") };
        await ApplyAsync(user, dto, ct);
        user.PasswordHash = passwords.Hash(user, dto.Password!);
        user.MustChangePassword = true; // the administrator knows this password, so the new user picks their own at first sign-in
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(User), user.Id, user.Email, ct);
        return (await ListAsync(ct)).First(u => u.Id == user.Id);
    }

    public async Task<UserDto> UpdateAsync(int id, UserUpsertDto dto, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("User", id);
        var normalized = dto.Email.Trim().ToUpperInvariant();
        if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == normalized && u.Id != id, ct)) throw new ConflictException("Another user already uses this email.");
        if (!user.IsActive && dto.IsActive) await limits.EnsureCanAddAsync(SubscriptionLimits.Users, ct);
        if (id == currentUser.UserId && (!dto.IsActive || await RoleNameAsync(dto.RoleId, ct) != RoleNames.Admin))
            throw new ValidationException(nameof(dto.RoleId), "You cannot remove your own administrator access.");
        await ApplyAsync(user, dto, ct);
        var passwordReset = !string.IsNullOrWhiteSpace(dto.Password);
        if (passwordReset)
        {
            PasswordPolicy.Validate(dto.Password!, nameof(dto.Password));
            user.PasswordHash = passwords.Hash(user, dto.Password!);
            if (id != currentUser.UserId) user.MustChangePassword = true;
        }
        user.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        // A reset password or a deactivated account ends existing sessions; a role change is picked up on the next request.
        if (passwordReset || !user.IsActive) await sessions.RevokeAllAsync(id, ct);
        else sessions.Forget(id);
        await audit.LogAsync("Updated", nameof(User), id, user.Email, ct);
        return (await ListAsync(ct)).First(u => u.Id == id);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        Guard.Against(id == currentUser.UserId, "id", "You cannot delete your own account.");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("User", id);
        user.IsActive = false; // users are deactivated, never physically removed, to keep the audit trail intact
        user.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await sessions.RevokeAllAsync(id, ct);
        await audit.LogAsync("Deactivated", nameof(User), id, user.Email, ct);
    }

    private async Task<string?> RoleNameAsync(int roleId, CancellationToken ct) =>
        await db.Roles.Where(r => r.Id == roleId).Select(r => r.Name).FirstOrDefaultAsync(ct);

    private async Task ApplyAsync(User user, UserUpsertDto dto, CancellationToken ct)
    {
        var roleName = await RoleNameAsync(dto.RoleId, ct) ?? throw new ValidationException(nameof(dto.RoleId), "Select a valid role.");
        if (roleName == RoleNames.Agent)
        {
            Guard.Against(dto.AgentId is null, nameof(dto.AgentId), "Link the agent profile for users with the Agent role.");
            Guard.Against(!await db.Agents.AnyAsync(a => a.Id == dto.AgentId, ct), nameof(dto.AgentId), "Agent profile not found.");
            Guard.Against(await db.Users.AnyAsync(u => u.AgentId == dto.AgentId && u.Id != user.Id, ct), nameof(dto.AgentId), "This agent already has a login.");
        }
        user.FullName = dto.FullName.Trim();
        user.Email = dto.Email.Trim().ToLowerInvariant();
        user.NormalizedEmail = user.Email.ToUpperInvariant();
        user.Phone = dto.Phone?.Trim();
        user.RoleId = dto.RoleId;
        user.AgentId = roleName == RoleNames.Agent ? dto.AgentId : null;
        user.IsActive = dto.IsActive;
    }
}

public class AuditQueryService(IAppDbContext db)
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditQuery q, CancellationToken ct)
    {
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Action)) query = query.Where(a => a.Action == q.Action);
        if (!string.IsNullOrWhiteSpace(q.EntityType)) query = query.Where(a => a.EntityType == q.EntityType);
        if (q.UserId.HasValue) query = query.Where(a => a.UserId == q.UserId);
        if (q.From.HasValue) query = query.Where(a => a.Timestamp >= q.From);
        if (q.To.HasValue) { var to = DateRange.EndExclusive(q.To.Value); query = query.Where(a => a.Timestamp < to); }
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var t = $"%{q.Q.Trim()}%";
            query = query.Where(a => (a.Details != null && EF.Functions.Like(a.Details, t)) || (a.UserName != null && EF.Functions.Like(a.UserName, t)));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id).Skip(q.Skip).Take(q.PageSize)
            .Select(a => new AuditLogDto(a.Id, a.Timestamp, a.UserId, a.UserName, a.Action, a.EntityType, a.EntityId, a.Details, a.IpAddress))
            .ToListAsync(ct);
        return PagedResult<AuditLogDto>.Create(items, total, q.Page, q.PageSize);
    }

    public async Task<object> FacetsAsync(CancellationToken ct) => new
    {
        Actions = await db.AuditLogs.Select(a => a.Action).Distinct().OrderBy(a => a).ToListAsync(ct),
        EntityTypes = await db.AuditLogs.Select(a => a.EntityType).Distinct().OrderBy(a => a).ToListAsync(ct)
    };
}
