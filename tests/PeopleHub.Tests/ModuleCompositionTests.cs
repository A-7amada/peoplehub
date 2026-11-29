using Microsoft.Extensions.DependencyInjection;
using PeopleHub.Web.Composition;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>One DI extension per module (ADR-0006): each registers only types from its own module, and Program.cs calls them all.</summary>
public class ModuleCompositionTests
{
    static IEnumerable<System.Reflection.MethodInfo> Extensions() =>
        typeof(AttendanceModule).Assembly.GetTypes().Where(t => t.Namespace == "PeopleHub.Web.Composition" && t.IsAbstract && t.IsSealed)
            .Select(t => t.GetMethods().Single(m => m.Name.StartsWith("Add") && m.Name.EndsWith("Module")));
    [Fact] public void EachModuleExtensionRegistersOnlyItsOwnModulesServices()
    {
        var bad = new List<string>(); var total = 0;
        foreach (var m in Extensions())
        {
            var module = m.Name[3..^6]; var s = new ServiceCollection(); m.Invoke(null, [s]);
            Assert.NotEmpty(s);
            foreach (var d in s) { total++; if (d.ServiceType.Namespace != $"PeopleHub.Application.Modules.{module}") bad.Add($"{module}: {d.ServiceType.FullName}"); }
        }
        Assert.True(bad.Count == 0, string.Join("; ", bad)); Assert.True(total >= 58, "registrations: " + total);
    }
    [Fact] public void ProgramCallsEveryModuleExtension()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !File.Exists(Path.Combine(d.FullName, "src", "PeopleHub.Web", "Program.cs"))) d = d.Parent;
        var program = File.ReadAllText(Path.Combine(d!.FullName, "src", "PeopleHub.Web", "Program.cs"));
        foreach (var m in Extensions()) Assert.Contains($"{m.Name}()", program);
    }
}
