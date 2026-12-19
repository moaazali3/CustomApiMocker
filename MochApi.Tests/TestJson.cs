using System.Net;
using System.Text.Json;

namespace MochApi.Tests;

internal static class TestJson
{
    public static async Task<JsonElement> GetJsonAsync(HttpClient client, string url, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(expected, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.Clone();
    }

    public static void AssertExactProperties(JsonElement obj, params string[] expectedNames)
    {
        Assert.Equal(JsonValueKind.Object, obj.ValueKind);
        var actual = obj.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var expected = expectedNames.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, actual);
    }

    public static DateTime AssertUtcIso8601(JsonElement value)
    {
        Assert.Equal(JsonValueKind.String, value.ValueKind);
        var raw = value.GetString();
        Assert.False(string.IsNullOrWhiteSpace(raw));
        Assert.EndsWith("Z", raw);
        var parsed = DateTime.Parse(raw, null, System.Globalization.DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, parsed.Kind);
        return parsed;
    }

    public static JsonElement EnvelopeFor(JsonElement array, string applianceId)
    {
        return array.EnumerateArray().Single(e => e.GetProperty("applianceId").GetString() == applianceId);
    }

    public static double Number(JsonElement parent, string name) => parent.GetProperty(name).GetDouble();
}
