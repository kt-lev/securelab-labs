using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureLab.Api.Data;
using SecureLab.Api.Data.Entities;
using Xunit.Abstractions;

namespace SecureLab.Api.Tests;

// Завдання на захист
public sealed class PasswordHashDefenseTests(SecureLabApiFactory factory, ITestOutputHelper output)
    : IClassFixture<SecureLabApiFactory>
{
    private static readonly PasswordHasher<ApplicationUser> Hasher = new();

    private static string StudyPassword =>
        Environment.GetEnvironmentVariable("SeedUsers__Password")
        ?? throw new InvalidOperationException("Set local SeedUsers__Password outside Git.");

    private async Task<(ApplicationUser Alice, ApplicationUser Bob)> LoadUsersAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecureLabDbContext>();
        var alice = await db.Users.AsNoTracking().SingleAsync(user => user.Id == DbSeeder.AliceId);
        var bob = await db.Users.AsNoTracking().SingleAsync(user => user.Id == DbSeeder.BobId);
        return (alice, bob);
    }

    private static bool Accepted(PasswordVerificationResult result) =>
        result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;

    [Fact]
    public async Task StoredHashes_SamePassword_DifferAndAliceHashVerifiesForBob()
    {
        var (alice, bob) = await LoadUsersAsync();
        var password = StudyPassword;

        var storedDiffer = !string.Equals(alice.PasswordHash, bob.PasswordHash, StringComparison.Ordinal);
        var isV3 = Convert.FromBase64String(alice.PasswordHash!)[0] == 0x01;
        var crossResult = Hasher.VerifyHashedPassword(bob, alice.PasswordHash!, password);
        var ownResult = Hasher.VerifyHashedPassword(alice, alice.PasswordHash!, password);

        output.WriteLine($"stored_hashes_differ={storedDiffer}");
        output.WriteLine($"alice_hash_is_v3={isV3}");
        output.WriteLine($"alice_hash_with_bob_object={crossResult}");
        output.WriteLine($"alice_hash_with_alice_object={ownResult}");

        Assert.True(storedDiffer);
        Assert.True(isV3);
        Assert.True(Accepted(crossResult));
        Assert.True(Accepted(ownResult));
    }

    [Fact]
    public async Task NewHashes_OfSameAlicePassword_DifferAndBothVerify()
    {
        var (alice, bob) = await LoadUsersAsync();
        var password = StudyPassword;

        var first = Hasher.HashPassword(alice, password);
        var second = Hasher.HashPassword(alice, password);

        var newDiffer = !string.Equals(first, second, StringComparison.Ordinal);
        var firstResult = Hasher.VerifyHashedPassword(alice, first, password);
        var secondResult = Hasher.VerifyHashedPassword(alice, second, password);
        var firstForBob = Hasher.VerifyHashedPassword(bob, first, password);
        var wrongResult = Hasher.VerifyHashedPassword(alice, first, password + "x");

        output.WriteLine($"new_hashes_differ={newDiffer}");
        output.WriteLine($"first_verify={firstResult}");
        output.WriteLine($"second_verify={secondResult}");
        output.WriteLine($"first_hash_with_bob_object={firstForBob}");
        output.WriteLine($"wrong_password_verify={wrongResult}");

        Assert.True(newDiffer);
        Assert.True(Accepted(firstResult));
        Assert.True(Accepted(secondResult));
        Assert.True(Accepted(firstForBob));
        Assert.Equal(PasswordVerificationResult.Failed, wrongResult);
    }

    [Fact]
    public async Task Timing_OneVerification_VersusThousandSha256()
    {
        var (alice, _) = await LoadUsersAsync();
        var password = StudyPassword;
        var bytes = Encoding.UTF8.GetBytes(password);

        Hasher.VerifyHashedPassword(alice, alice.PasswordHash!, password);

        var verifyWatch = Stopwatch.StartNew();
        var verifyResult = Hasher.VerifyHashedPassword(alice, alice.PasswordHash!, password);
        verifyWatch.Stop();

        var shaWatch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++) SHA256.HashData(bytes);
        shaWatch.Stop();

        output.WriteLine($"one_verify_result={verifyResult}");
        output.WriteLine($"one_verify_ms={verifyWatch.Elapsed.TotalMilliseconds:F3}");
        output.WriteLine($"sha256_x1000_ms={shaWatch.Elapsed.TotalMilliseconds:F3}");

        Assert.True(Accepted(verifyResult));
        Assert.True(verifyWatch.ElapsedTicks > 0);
        Assert.True(shaWatch.ElapsedTicks > 0);
    }
}