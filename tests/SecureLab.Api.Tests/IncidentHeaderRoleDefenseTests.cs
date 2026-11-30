using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SecureLab.Api.Data;

namespace SecureLab.Api.Tests;

// Завдання на захист
public sealed class IncidentHeaderRoleDefenseTests(SecureLabApiFactory factory)
    : IClassFixture<SecureLabApiFactory>
{
    private const string RoleHeader = "X-User-Role";

    private static string StudyPassword =>
        Environment.GetEnvironmentVariable("SeedUsers__Password")
        ?? throw new InvalidOperationException("Set local SeedUsers__Password outside Git.");

    public static TheoryData<string, string?, HttpStatusCode> DecisionPairs => new()
    {
        { "bob", null, HttpStatusCode.NotFound },
        { "bob", "Analyst", HttpStatusCode.NotFound },
        { "bob", "Reporter", HttpStatusCode.NotFound },
        { "morgan", null, HttpStatusCode.OK },
        { "morgan", "Analyst", HttpStatusCode.OK },
        { "morgan", "Reporter", HttpStatusCode.OK }
    };

    private static async Task<HttpResponseMessage> GetAliceIncidentAsync(HttpClient client, string? roleHeader)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/incidents/{DbSeeder.AliceIncidentId}");
        if (roleHeader is not null)
        {
            request.Headers.Add(RoleHeader, roleHeader);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonObject> BodyWithoutTraceIdAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        body!.Remove("traceId");
        return body;
    }

    [Theory]
    [MemberData(nameof(DecisionPairs))]
    public async Task GetAliceIncident_DecisionDependsOnPrincipal_NotOnRoleHeader(
        string userName,
        string? roleHeader,
        HttpStatusCode expected)
    {
        using var client = await factory.LoginAsync(userName, StudyPassword);

        using var response = await GetAliceIncidentAsync(client, roleHeader);
        var text = await response.Content.ReadAsStringAsync();

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.NotFound)
        {
            Assert.DoesNotContain("Аліса Коваль", text);
            Assert.DoesNotContain(DbSeeder.AliceIncidentId.ToString(), text);
        }
        else
        {
            Assert.Contains(DbSeeder.AliceIncidentId.ToString(), text);
        }
    }

    [Theory]
    [InlineData("bob")]
    [InlineData("morgan")]
    public async Task GetAliceIncident_ChangingOnlyRoleHeader_DoesNotChangeResponse(string userName)
    {
        using var client = await factory.LoginAsync(userName, StudyPassword);

        using var withoutHeader = await GetAliceIncidentAsync(client, null);
        using var asAnalyst = await GetAliceIncidentAsync(client, "Analyst");
        using var asReporter = await GetAliceIncidentAsync(client, "Reporter");

        Assert.Equal(withoutHeader.StatusCode, asAnalyst.StatusCode);
        Assert.Equal(withoutHeader.StatusCode, asReporter.StatusCode);
        Assert.Equal(
            withoutHeader.Content.Headers.ContentType?.ToString(),
            asAnalyst.Content.Headers.ContentType?.ToString());
        Assert.Equal(
            withoutHeader.Content.Headers.ContentType?.ToString(),
            asReporter.Content.Headers.ContentType?.ToString());

        var baseline = await BodyWithoutTraceIdAsync(withoutHeader);
        Assert.True(JsonNode.DeepEquals(baseline, await BodyWithoutTraceIdAsync(asAnalyst)));
        Assert.True(JsonNode.DeepEquals(baseline, await BodyWithoutTraceIdAsync(asReporter)));
    }

    [Fact]
    public async Task GetAliceIncident_AsRealAnalystWithoutHeader_StillReturnsIncident()
    {
        using var morgan = await factory.LoginAsync("morgan", StudyPassword);

        using var response = await GetAliceIncidentAsync(morgan, null);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DbSeeder.AliceIncidentId.ToString(), body!["id"]!.GetValue<string>());
        Assert.False(body.ContainsKey("ownerUserId"));
    }
}
