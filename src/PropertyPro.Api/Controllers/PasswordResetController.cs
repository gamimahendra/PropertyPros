using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Entities;
using ValidationException = PropertyPro.Application.Common.ValidationException;

namespace PropertyPro.Api.Controllers;

public record ForgotPasswordRequest([Required, EmailAddress, StringLength(150)] string Email);
public record ResetPasswordRequest([Required, StringLength(600)] string Token, [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

/// <summary>Self-service password reset by email. Responses never reveal whether an account exists.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth")]
public sealed class PasswordResetController(
    IAppDbContext db, IPasswordService passwords, ISessionGuard sessions, IAuditService audit,
    PasswordResetTokens tokens, MailSender mail, IConfiguration config, ILogger<PasswordResetController> logger) : ControllerBase
{
    private const string Generic = "If an account exists for that email, a reset link has been sent. It is valid for 30 minutes.";

    [HttpPost("forgot-password")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Forgot(ForgotPasswordRequest request, CancellationToken ct)
    {
        var normalized = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized && u.IsActive, ct);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash)) return Ok(new { message = Generic });

        if (!mail.IsConfigured)
        {
            logger.LogWarning("Password reset requested for user {UserId} but SMTP is not configured.", user.Id);
            return Ok(new { message = Generic });
        }
        var site = (config["Site:PublicUrl"] ?? "http://localhost:4200").TrimEnd('/');
        var link = $"{site}/reset-password?token={Uri.EscapeDataString(tokens.Create(user.Id, user.PasswordHash))}";
        var body = $"""
            Hello {user.FullName},

            We received a request to reset your PropertyPro password. Open this link within 30 minutes to choose a new one:

            {link}

            If you did not ask for this, ignore this email — your password stays the same.
            """;
        var email = user.Email;
        var userId = user.Id;
        // Send in the background so the response time does not reveal whether the account exists.
        _ = Task.Run(async () =>
        {
            try { await mail.SendAsync(email, "Reset your PropertyPro password", body, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning("Password reset email for user {UserId} not delivered: {Error}", userId, ex.Message); }
        }, CancellationToken.None);
        await audit.LogAsync("PasswordResetRequested", nameof(User), user.Id, null, ct, user.Id, user.FullName);
        return Ok(new { message = Generic });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Reset(ResetPasswordRequest request, CancellationToken ct)
    {
        const string invalid = "This reset link is invalid or has expired. Request a new one.";
        var userId = PasswordResetTokens.ReadUserId(request.Token) ?? throw new ValidationException("token", invalid);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !tokens.IsValid(request.Token, user.Id, user.PasswordHash))
            throw new ValidationException("token", invalid);
        PasswordPolicy.Validate(request.NewPassword, "newPassword");
        user.PasswordHash = passwords.Hash(user, request.NewPassword);
        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await sessions.RevokeAllAsync(user.Id, ct);
        await audit.LogAsync("PasswordReset", nameof(User), user.Id, null, ct, user.Id, user.FullName);
        return NoContent();
    }
}
