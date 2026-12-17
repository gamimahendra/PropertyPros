using Microsoft.Extensions.Configuration;
using PropertyPro.Api;
using PropertyPro.Application.Common;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Services;

namespace PropertyPro.Tests;

/// <summary>Regression tests for audit finding C-1: the password check must actually check the password.</summary>
public class PasswordServiceTests
{
    private readonly PasswordService _service = new();
    private User NewUser(string password)
    {
        var user = new User { Id = 7, Email = "someone@example.test", FullName = "Test User" };
        user.PasswordHash = _service.Hash(user, password);
        return user;
    }

    [Fact] public void Correct_password_is_accepted() => Assert.True(_service.Verify(NewUser("Correct123"), "Correct123"));
    [Fact] public void Wrong_password_is_rejected() => Assert.False(_service.Verify(NewUser("Correct123"), "Wrong12345"));
    [Fact] public void Empty_password_is_rejected() => Assert.False(_service.Verify(NewUser("Correct123"), ""));
    [Fact] public void Account_without_a_hash_cannot_sign_in() => Assert.False(_service.Verify(new User { PasswordHash = "" }, "Anything123"));
    [Fact] public void Malformed_hash_counts_as_failure() => Assert.False(_service.Verify(new User { PasswordHash = "disabled-in-test-copy" }, "Anything123"));
    [Fact] public void Hash_is_salted() { var u = new User(); Assert.NotEqual(_service.Hash(u, "Same12345"), _service.Hash(u, "Same12345")); }
}

public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Short1A")]
    [InlineData("alllowercase1")]
    [InlineData("ALLUPPERCASE1")]
    [InlineData("NoDigitsHere")]
    public void Weak_passwords_are_rejected(string password) =>
        Assert.Throws<ValidationException>(() => PasswordPolicy.Validate(password, "password"));

    [Fact] public void Strong_password_is_accepted() => PasswordPolicy.Validate("Good1234", "password");
}

public class PasswordResetTokenTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private readonly PasswordResetTokens _tokens = new(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "unit-test-signing-key-0123456789-abcdefghijklmnop" }).Build());

    [Fact]
    public void Fresh_token_is_valid_for_its_user()
    {
        var token = _tokens.Create(42, "hash-A", Now);
        Assert.Equal(42, PasswordResetTokens.ReadUserId(token));
        Assert.True(_tokens.IsValid(token, 42, "hash-A", Now.AddMinutes(29)));
    }

    [Fact] public void Token_expires_after_30_minutes() =>
        Assert.False(_tokens.IsValid(_tokens.Create(42, "hash-A", Now), 42, "hash-A", Now.AddMinutes(31)));

    [Fact] public void Token_is_single_use_because_the_password_hash_changes() =>
        Assert.False(_tokens.IsValid(_tokens.Create(42, "hash-A", Now), 42, "hash-B", Now.AddMinutes(1)));

    [Fact] public void Token_for_another_user_is_rejected() =>
        Assert.False(_tokens.IsValid(_tokens.Create(42, "hash-A", Now), 43, "hash-A", Now.AddMinutes(1)));

    [Fact]
    public void Tampered_or_garbage_tokens_are_rejected()
    {
        var token = _tokens.Create(42, "hash-A", Now);
        Assert.False(_tokens.IsValid(token[..^2] + "AA", 42, "hash-A", Now));
        Assert.Null(PasswordResetTokens.ReadUserId("not-a-token"));
        Assert.False(_tokens.IsValid("", 42, "hash-A", Now));
    }

    [Fact]
    public void Token_signed_with_another_key_is_rejected()
    {
        var other = new PasswordResetTokens(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "a-completely-different-key-0123456789-zyxwvu" }).Build());
        Assert.False(_tokens.IsValid(other.Create(42, "hash-A", Now), 42, "hash-A", Now));
    }
}

/// <summary>Audit finding L-5: oversize page sizes are capped, not silently reset.</summary>
public class PagingTests
{
    private sealed class Query : PagedQuery;

    [Theory]
    [InlineData(500, 200)]
    [InlineData(200, 200)]
    [InlineData(50, 50)]
    [InlineData(0, 12)]
    [InlineData(-3, 12)]
    public void Page_size_is_clamped(int requested, int expected) => Assert.Equal(expected, new Query { PageSize = requested }.PageSize);
}
