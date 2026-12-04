using System.Text.Json;
using Xunit;

namespace PeopleHub.Tests;

/// <summary>TC-D2-008: the v1 event contract (docs/contracts/v1/events.json, byte-identical copy of the LedgerHub file, LH-135) is checked against its own samples. PeopleHub event builders must produce payloads this suite can validate.</summary>
public class IntegrationContractTests
{
    public static JsonDocument LoadContract()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "docs", "contracts", "v1", "events.json"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "docs", "contracts", "v1", "events.json")));
    }

    private static bool TypeOk(JsonElement v, string t) => t switch
    {
        "string" => v.ValueKind == JsonValueKind.String,
        "number" => v.ValueKind == JsonValueKind.Number,
        "array" => v.ValueKind == JsonValueKind.Array,
        "month" => v.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(v.GetString() + "-01", "yyyy-MM-dd", out _),
        "date" => v.ValueKind == JsonValueKind.String && DateOnly.TryParseExact(v.GetString(), "yyyy-MM-dd", out _),
        _ => false,
    };

    public static List<string> Validate(JsonElement contractEvent, JsonElement payload)
    {
        var errors = new List<string>();
        if (!payload.TryGetProperty("data", out var data)) { errors.Add("data missing"); return errors; }
        foreach (var f in contractEvent.GetProperty("required").EnumerateObject())
        {
            if (!data.TryGetProperty(f.Name, out var v)) errors.Add($"missing {f.Name}");
            else if (!TypeOk(v, f.Value.GetString()!)) errors.Add($"bad type {f.Name}");
        }
        foreach (var f in contractEvent.GetProperty("optional").EnumerateObject())
            if (data.TryGetProperty(f.Name, out var v) && !TypeOk(v, f.Value.GetString()!)) errors.Add($"bad type {f.Name}");
        return errors;
    }

    public static List<string> ValidateEvent(JsonDocument contract, string type, JsonElement payload)
    {
        foreach (var e in contract.RootElement.GetProperty("events").EnumerateObject())
            if (e.Name == type) return Validate(e.Value, payload);
        return new List<string> { $"unknown event type {type}" };
    }

    [Fact]
    public void T0_every_sample_matches_its_contract()
    {
        using var c = LoadContract();
        foreach (var e in c.RootElement.GetProperty("events").EnumerateObject())
            Assert.Empty(Validate(e.Value, e.Value.GetProperty("example")));
    }

    [Fact]
    public void T1_breaking_change_is_detected()
    {
        using var c = LoadContract();
        var emp = c.RootElement.GetProperty("events").GetProperty("employee.upsert");
        var node = System.Text.Json.Nodes.JsonNode.Parse(emp.GetProperty("example").GetRawText())!;
        node["data"]!.AsObject().Remove("basicSalary");
        using var variant = JsonDocument.Parse(node.ToJsonString());
        Assert.Contains("missing basicSalary", Validate(emp, variant.RootElement));
    }

    [Fact]
    public void T2_contract_covers_the_d2_events()
    {
        using var c = LoadContract();
        var names = c.RootElement.GetProperty("events").EnumerateObject().Select(e => e.Name).ToList();
        Assert.Contains("employee.upsert", names);
        Assert.Contains("employee.terminate", names);
        Assert.Contains("costcentre.upsert", names);
        Assert.Contains("payroll.posted", names);
    }
}
