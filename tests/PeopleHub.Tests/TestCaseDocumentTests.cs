using System.Text.RegularExpressions;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-08 AC3 (TC-NEW-08-2): every test class named in docs/TEST-CASES-PER-STORY.md must exist, so a renamed or deleted class fails the build instead of leaving a stale claim. Criterion-level mapping (AC1) and Epic ordering (AC2) are not done yet.</summary>
public class TestCaseDocumentTests
{
 static string? Find() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !File.Exists(Path.Combine(d.FullName, "docs", "TEST-CASES-PER-STORY.md"))) d = d.Parent; return d == null ? null : Path.Combine(d.FullName, "docs", "TEST-CASES-PER-STORY.md"); }
 [Fact] public void EveryTestClassNamedInTheDocumentExists()
 {
  var path = Find(); Assert.NotNull(path);
  var existing = typeof(TestCaseDocumentTests).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
  var named = File.ReadAllLines(path!).Where(l => l.StartsWith("- Test classes:")).SelectMany(l => Regex.Matches(l, @"`([A-Za-z0-9_]+)`").Select(m => m.Groups[1].Value)).Distinct().ToList();
  Assert.NotEmpty(named);
  var missing = named.Where(n => !existing.Contains(n)).ToList();
  Assert.True(missing.Count == 0, "Test classes named in the document that do not exist: " + string.Join(", ", missing));
 }
 [Fact] public void TheCheckDetectsAMissingName()
 {
  var existing = typeof(TestCaseDocumentTests).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
  Assert.DoesNotContain("NoSuchClassAnywhere", existing); Assert.Contains("TestCaseDocumentTests", existing);
 }
}
