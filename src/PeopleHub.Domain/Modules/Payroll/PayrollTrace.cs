using System.Text.Json;

namespace PeopleHub.Domain.Entities;

/// <summary>US-D1-001: one bracket or rate slice inside a trace step (tax brackets, insurance min/cap).</summary>
public record TraceSlice(string Text, decimal Amount);

/// <summary>US-D1-001: one step of the payroll calculation with its inputs, formula text, optional slices and result.</summary>
public record TraceEntry(string Component, string Inputs, string Formula, List<TraceSlice>? Slices, decimal Result);

/// <summary>US-D1-001: the full calculation trail of one payroll line. Serialized to PayrollLine.TraceJson at run time,
/// so a locked run never recomputes. Component keys: basic, allowances, overtime, bonus, missionAllowance,
/// absence, late, insurance, martyrs, tax, advance, other.</summary>
public record PayrollTrace(string Pack, string PackEffectiveFrom, List<TraceEntry> Entries)
{
    public static readonly string[] EarningKeys = ["basic", "allowances", "overtime", "bonus", "missionAllowance"];
    public static readonly string[] DeductionKeys = ["absence", "late", "insurance", "martyrs", "tax", "advance", "other"];

    public decimal Sum(params string[] comps) => Entries.Where(e => comps.Contains(e.Component)).Sum(e => e.Result);
    public TraceEntry? this[string component] => Entries.FirstOrDefault(e => e.Component == component);

    static readonly JsonSerializerOptions J = new() { WriteIndented = false };
    public string ToJson() => JsonSerializer.Serialize(this, J);
    public static PayrollTrace? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<PayrollTrace>(json, J); } catch (JsonException) { return null; }
    }
}
