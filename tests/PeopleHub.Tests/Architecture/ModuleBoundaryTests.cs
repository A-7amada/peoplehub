using System.Text.RegularExpressions;
using Xunit;
namespace PeopleHub.Tests.Architecture;

/// <summary>Module boundary ratchet (ADR-0006). Application modules may only reference each other along the edges recorded here.
/// The list is the current dependency graph, measured from the source. It can shrink; a new edge fails the gate until someone
/// decides, in the open, to add it (or routes the call through an interface in Application/Common or a domain event).
/// Cycles removed 2026-11-29: ShiftCalendar moved to Application/Common (was Attendance), ReportService no longer calls PayrollService.Csv. The graph must stay acyclic (ModuleGraphHasNoCycles).</summary>
public class ModuleBoundaryTests
{
    static readonly Dictionary<string, string[]> Allowed = new()
    {
        ["Attendance"] = ["Organization", "Platform", "Requests"],
        ["Leave"] = ["Organization", "Requests"],
        ["Employees"] = ["Platform"],
        ["Identity"] = ["Platform"], // sign-in throttling reads Settings values and recovery-code hashing (decided 2026-11-26); Platform does not reference Identity, so no cycle
        ["Payroll"] = ["Attendance", "Reporting"],
        ["Platform"] = [],
        ["Relations"] = ["Platform"],
        ["Reporting"] = ["Attendance", "Employees", "Leave", "Requests"],
        ["Requests"] = ["Platform"],
        ["Talent"] = ["Payroll", "Platform"],
    };
    static string Root()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "src", "PeopleHub.Application", "Modules"))) d = d.Parent;
        Assert.NotNull(d); return Path.Combine(d!.FullName, "src", "PeopleHub.Application", "Modules");
    }
    static readonly Regex Use = new(@"^using PeopleHub\.Application\.Modules\.(\w+)", RegexOptions.Multiline);

    [Fact] public void ModulesOnlyReferenceEachOtherAlongRecordedEdges()
    {
        var violations = new List<string>();
        foreach (var dir in Directory.GetDirectories(Root()))
        {
            var module = Path.GetFileName(dir);
            var allowed = Allowed.GetValueOrDefault(module) ?? [];
            foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Use.Matches(File.ReadAllText(f)))
                {
                    var target = m.Groups[1].Value;
                    if (target != module && !allowed.Contains(target)) violations.Add($"{module} -> {target} ({Path.GetFileName(f)})");
                }
        }
        Assert.True(violations.Count == 0, "New module dependency: " + string.Join("; ", violations.Distinct()));
    }
    [Fact] public void ModuleGraphHasNoCycles()
    {
        var state = new Dictionary<string, int>(); var path = new List<string>(); string? found = null;
        void Visit(string m)
        {
            if (found != null) return;
            if (state.GetValueOrDefault(m) == 2) return;
            if (state.GetValueOrDefault(m) == 1) { found = string.Join(" -> ", path.SkipWhile(x => x != m).Append(m)); return; }
            state[m] = 1; path.Add(m);
            foreach (var n in Allowed.GetValueOrDefault(m) ?? []) Visit(n);
            path.RemoveAt(path.Count - 1); state[m] = 2;
        }
        foreach (var m in Allowed.Keys) Visit(m);
        Assert.True(found == null, "Module dependency cycle: " + found);
    }
    [Fact] public void EveryModuleFolderHasNamespaceMatchingItsFolder()
    {
        var bad = new List<string>();
        foreach (var dir in Directory.GetDirectories(Root()))
            foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var ns = Regex.Match(File.ReadAllText(f), @"^namespace\s+([\w.]+)", RegexOptions.Multiline).Groups[1].Value;
                if (ns != $"PeopleHub.Application.Modules.{Path.GetFileName(dir)}") bad.Add($"{Path.GetFileName(f)}: {ns}");
            }
        Assert.True(bad.Count == 0, string.Join("; ", bad));
    }
}
