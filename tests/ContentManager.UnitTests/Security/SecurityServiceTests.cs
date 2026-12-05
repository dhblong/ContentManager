using System.Security;
using ContentManager.Application.Security;
using ContentManager.Domain.Security;

namespace ContentManager.UnitTests.Security;

public sealed class SecurityServiceTests
{
    [Fact]
    public async Task LoginAsync_StoresOnlyVerifierAndAuditsSuccessAndFailure()
    {
        var fixture = new Fixture();
        using var password = ToSecureString("123456");
        using var confirmation = ToSecureString("123456");
        using var incorrectPassword = ToSecureString("654321");

        await fixture.Service.InitializeAsync();
        await fixture.Service.CreateMasterPasswordAsync(
            password,
            confirmation,
            "My phrase");
        fixture.Session.Clear();

        Assert.False(await fixture.Service.LoginAsync(incorrectPassword));
        Assert.True(await fixture.Service.LoginAsync(password));

        var profile = Assert.IsType<SecurityProfile>(fixture.Repository.Data.Profile);
        Assert.NotEqual("123456", profile.PasswordHash);
        Assert.Equal(0, profile.AutoLockMinutes);
        Assert.Equal(0, profile.FailedAttempts);
        Assert.Equal(
            [nameof(LoginSucceededEvent), nameof(LoginFailedEvent), nameof(LoginSucceededEvent)],
            (await fixture.Service.GetAuditEntriesAsync()).Select(entry => entry.Action));
    }

    [Fact]
    public async Task LockAsync_PersistsLockStateUntilCorrectPasswordUnlock()
    {
        var fixture = new Fixture();
        using var password = ToSecureString("123456");
        using var confirmation = ToSecureString("123456");

        await fixture.Service.InitializeAsync();
        await fixture.Service.CreateMasterPasswordAsync(
            password,
            confirmation,
            string.Empty);
        await fixture.Service.LockAsync();

        var lockedProfile = Assert.IsType<SecurityProfile>(fixture.Repository.Data.Profile);
        Assert.True(lockedProfile.IsLocked);
        Assert.True(await fixture.Service.UnlockAsync(password));

        var unlockedProfile = Assert.IsType<SecurityProfile>(fixture.Repository.Data.Profile);
        Assert.False(unlockedProfile.IsLocked);
        Assert.True(fixture.Session.IsAuthenticated);
        Assert.False(fixture.Session.IsLocked);
    }

    [Fact]
    public async Task LoginAsync_TemporarilyRejectsAttemptsAfterFiveFailures()
    {
        var fixture = new Fixture();
        using var password = ToSecureString("123456");
        using var confirmation = ToSecureString("123456");
        using var incorrectPassword = ToSecureString("654321");

        await fixture.Service.InitializeAsync();
        await fixture.Service.CreateMasterPasswordAsync(
            password,
            confirmation,
            string.Empty);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            Assert.False(await fixture.Service.LoginAsync(incorrectPassword));
        }

        var exception = await Assert.ThrowsAsync<SecurityValidationException>(() =>
            fixture.Service.LoginAsync(incorrectPassword));

        Assert.Contains("nhập sai quá nhiều lần", exception.Message, StringComparison.Ordinal);
        Assert.Equal(5, fixture.Repository.Data.Profile?.FailedAttempts);
        Assert.True(fixture.Repository.Data.Profile?.LockoutUntilUtc is { } lockoutUntil
                    && lockoutUntil > DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    public async Task CreateMasterPasswordAsync_RequiresExactlySixDigits(string input)
    {
        var fixture = new Fixture();
        using var pin = ToSecureString(input);
        using var confirmation = ToSecureString(input);

        var exception = await Assert.ThrowsAsync<SecurityValidationException>(() =>
            fixture.Service.CreateMasterPasswordAsync(pin, confirmation, string.Empty));

        Assert.NotEmpty(exception.Message);
        Assert.Null(fixture.Repository.Data.Profile);
    }

    private static SecureString ToSecureString(string value)
    {
        var result = new SecureString();
        foreach (var character in value)
        {
            result.AppendChar(character);
        }

        result.MakeReadOnly();
        return result;
    }

    private sealed class Fixture
    {
        public InMemorySecurityRepository Repository { get; } = new();

        public SecuritySession Session { get; } = new();

        public SecurityService Service { get; }

        public Fixture()
        {
            Service = new SecurityService(
                Repository,
                new Pbkdf2PasswordHasher(),
                Session,
                new SecurityEventPublisher());
        }
    }

    private sealed class InMemorySecurityRepository : ISecurityRepository
    {
        public SecurityVaultData Data { get; private set; } = SecurityVaultData.Empty;

        public Task<SecurityVaultData> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Data);

        public Task SaveAsync(SecurityVaultData data, CancellationToken cancellationToken = default)
        {
            Data = data;
            return Task.CompletedTask;
        }
    }

}
