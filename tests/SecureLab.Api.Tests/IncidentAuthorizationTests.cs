using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using SecureLab.Api.Data;

namespace SecureLab.Api.Tests;

public sealed class IncidentAuthorizationTests(SecureLabApiFactory factory)
    : IClassFixture<SecureLabApiFactory>
{
    private const string BobIncidentTitle = "Невідома спроба входу";
    private const string BobDisplayName = "Боб Мельник";

    private static string StudyPassword =>
        Environment.GetEnvironmentVariable("SeedUsers__Password")
        ?? throw new InvalidOperationException("Set local SeedUsers__Password outside Git.");

    [Fact]
    public async Task GetDetails_AsAnonymous_Returns401_WithoutRedirect()
    {
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var response = await anonymous.GetAsync($"/api/incidents/{DbSeeder.BobIncidentId}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain(BobIncidentTitle, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetDetails_AsOwner_ReturnsOwnIncident()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);

        using var response = await alice.GetAsync($"/api/incidents/{DbSeeder.AliceIncidentId}");
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DbSeeder.AliceIncidentId.ToString(), body!["id"]!.GetValue<string>());
        Assert.Equal("Аліса Коваль", body["ownerDisplayName"]!.GetValue<string>());
        Assert.False(body.ContainsKey("ownerUserId"));
    }

    [Fact]
    public async Task GetDetails_AsOtherReporter_ReturnsNotFound_AndDoesNotLeakIncident()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);

        using var response = await alice.GetAsync($"/api/incidents/{DbSeeder.BobIncidentId}");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(BobIncidentTitle, text);
        Assert.DoesNotContain(BobDisplayName, text);
        Assert.DoesNotContain(DbSeeder.BobIncidentId.ToString(), text);
    }

    [Fact]
    public async Task GetDetails_BobToAlice_ReturnsNotFound()
    {
        using var bob = await factory.LoginAsync("bob", StudyPassword);

        using var response = await bob.GetAsync($"/api/incidents/{DbSeeder.AliceIncidentId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain("Аліса Коваль", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetDetails_AsAnalyst_ReturnsForeignIncidentForAnalysis()
    {
        using var morgan = await factory.LoginAsync("morgan", StudyPassword);

        using var response = await morgan.GetAsync($"/api/incidents/{DbSeeder.AliceIncidentId}");
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DbSeeder.AliceIncidentId.ToString(), body!["id"]!.GetValue<string>());
    }

    [Fact]
    public async Task GetDetails_ForeignAndUnknownIds_ReturnIndistinguishable404()
    {
        using var alice = await factory.LoginAsync("alice", StudyPassword);

        using var foreign = await alice.GetAsync($"/api/incidents/{DbSeeder.BobIncidentId}");
        using var unknown = await alice.GetAsync($"/api/incidents/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(unknown.StatusCode, foreign.StatusCode);
        Assert.Equal(
            unknown.Content.Headers.ContentType?.ToString(),
            foreign.Content.Headers.ContentType?.ToString());

        var foreignBody = await foreign.Content.ReadFromJsonAsync<JsonObject>();
        var unknownBody = await unknown.Content.ReadFromJsonAsync<JsonObject>();
        foreignBody!.Remove("traceId");
        unknownBody!.Remove("traceId");
        Assert.True(JsonNode.DeepEquals(unknownBody, foreignBody));
    }
}
