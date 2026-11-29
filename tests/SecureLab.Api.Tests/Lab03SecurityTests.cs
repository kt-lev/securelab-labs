using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureLab.Api.Data;

namespace SecureLab.Api.Tests;

public sealed class Lab03SecurityTests(SecureLabApiFactory factory) : IClassFixture<SecureLabApiFactory>
{
    private static string StudyPassword =>
        Environment.GetEnvironmentVariable("SeedUsers__Password")
        ?? throw new InvalidOperationException("Set local SeedUsers__Password outside Git.");

    private static object NewIncident(string title, Guid? forgedOwner = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["title"] = title,
            ["description"] = "Synthetic lab 03 incident",
            ["severity"] = "Low",
            ["occurredAtUtc"] = DateTimeOffset.UtcNow.AddMinutes(-5)
        };
        if (forgedOwner is not null) body["ownerUserId"] = forgedOwner;
        return body;
    }

    private async Task<Guid> OwnerOfAsync(string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecureLabDbContext>();
        var incident = await db.Incidents.AsNoTracking().SingleAsync(item => item.Title == title);
        return incident.OwnerUserId;
    }

    private static async Task<Guid> ProfileIdAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task A01_AnonymousCreate_Returns401_NotRedirect()
    {
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false, HandleCookies = true
        });

        using var response = await anonymous.PostAsJsonAsync(
            "/api/incidents", NewIncident("a01-" + Guid.NewGuid().ToString("N")[..8]));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Empty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task A01_AnonymousMe_Returns401()
    {
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var response = await anonymous.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A02_LoginAsAlice_Me_ReturnsAlice()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);

        using var response = await alice.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(DbSeeder.AliceId, json.GetProperty("id").GetGuid());
        Assert.Equal("alice", json.GetProperty("userName").GetString());
        Assert.False(json.TryGetProperty("passwordHash", out _));
        Assert.False(json.TryGetProperty("securityStamp", out _));
        Assert.False(json.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task A03_ForeignDemoHeader_DoesNotChangeMe()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me");
        request.Headers.Add("X-Demo-UserId", DbSeeder.BobId.ToString());

        using var response = await alice.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DbSeeder.AliceId, await ProfileIdAsync(response));
    }

    [Fact]
    public async Task A04_CreateWithoutOwner_UsesPrincipal()
    {
        using var bob = await factory.LoginAsync("bob", StudyPassword);
        var title = "a04-" + Guid.NewGuid().ToString("N")[..8];

        using var response = await bob.PostAsJsonAsync("/api/incidents", NewIncident(title));

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(DbSeeder.BobId, await OwnerOfAsync(title));
    }

    [Fact]
    public async Task A05_ForgedOwnerInJson_IsIgnored()
    {
        using var bob = await factory.LoginAsync("bob", StudyPassword);
        var title = "a05-" + Guid.NewGuid().ToString("N")[..8];

        using var response = await bob.PostAsJsonAsync(
            "/api/incidents", NewIncident(title, DbSeeder.AliceId));

        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(DbSeeder.BobId, await OwnerOfAsync(title));
    }

    [Fact]
    public async Task A06_Logout_ThenMeReturns401()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);
        using var before = await alice.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        using var logout = await alice.PostAsync("/api/auth/logout", null);
        Assert.True(logout.IsSuccessStatusCode);

        using var after = await alice.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    [Fact]
    public async Task A07_UnknownUserAndWrongPassword_LookTheSame()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var wrong = "Wr0ng!" + Guid.NewGuid().ToString("N")[..8];

        using var unknown = await client.PostAsJsonAsync(
            "/api/auth/login", new { userName = "nobody" + Guid.NewGuid().ToString("N")[..6], password = wrong });
        using var badPassword = await client.PostAsJsonAsync(
            "/api/auth/login", new { userName = "alice", password = wrong });

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(unknown.StatusCode, badPassword.StatusCode);
        Assert.Equal(unknown.Content.Headers.ContentType?.MediaType,
            badPassword.Content.Headers.ContentType?.MediaType);
        Assert.Equal(await StableBodyAsync(unknown), await StableBodyAsync(badPassword));
    }

    private static async Task<string> StableBodyAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return Regex.Replace(body, "\"traceId\"\\s*:\\s*\"[^\"]*\"", "\"traceId\":\"-\"");
    }

    [Fact]
    public async Task T02_DuplicateRegistration_Returns409_WithSafeBody()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        var name = "reg" + Guid.NewGuid().ToString("N")[..8];
        var payload = new
        {
            userName = name, email = name + "@example.test", displayName = "Reg Test",
            password = StudyPassword
        };

        using var first = await client.PostAsJsonAsync("/api/auth/register", payload);
        using var second = await client.PostAsJsonAsync("/api/auth/register", payload);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(created.TryGetProperty("password", out _));
        Assert.False(created.TryGetProperty("passwordHash", out _));
        Assert.False(created.TryGetProperty("securityStamp", out _));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.DoesNotContain(StudyPassword, await second.Content.ReadAsStringAsync());
    }
}
