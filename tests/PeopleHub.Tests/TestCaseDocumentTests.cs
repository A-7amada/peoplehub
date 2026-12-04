using System.Text.RegularExpressions;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-08 AC3 (TC-NEW-08-2): every test class named in docs/TEST-CASES-PER-STORY.md must exist, so a renamed or deleted class fails the build instead of leaving a stale claim. Epic ordering and the generator (AC2, AC3) are covered by the by-epic tests below; criterion-level mapping (AC1) is still story level.</summary>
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

 static string? FindDoc(string name) { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !File.Exists(Path.Combine(d.FullName, "docs", name))) d = d.Parent; return d == null ? null : Path.Combine(d.FullName, "docs", name); }
 static List<string> Ids(string path, string rx) => File.ReadAllLines(path).Select(l => Regex.Match(l, rx)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
 /// <summary>TC-NEW-08-1 and TC-NEW-08-3: the generated Epic > Feature > Sprint document lists every story of the backlog structure file exactly once and in the same order.</summary>
 [Fact] public void ByEpicDocumentListsEveryBacklogStoryInStructureOrder()
 {
  var backlog = FindDoc("BACKLOG-EPICS-FEATURES-SPRINTS.md"); var gen = FindDoc("TEST-CASES-BY-EPIC.md"); Assert.NotNull(backlog); Assert.NotNull(gen);
  var expected = Ids(backlog!, @"^- ((?:US-[A-Z0-9]+-\d+|NEW-\d+)) .* \| (?:S\d|SB)");
  var actual = Ids(gen!, @"^#### ((?:US-[A-Z0-9]+-\d+|NEW-\d+)) ");
  Assert.True(expected.Count >= 69, "backlog should list all 60 stories plus NEW-01..NEW-09");
  Assert.Equal(expected, actual);
 }
 /// <summary>TC-NEW-08-2 for the generated document: a test class it names that does not exist fails the build. Also checks the last-gate line is present (AC4).</summary>
 [Fact] public void ByEpicDocumentNamesOnlyExistingClassesAndStatesTheLastGate()
 {
  var gen = FindDoc("TEST-CASES-BY-EPIC.md"); Assert.NotNull(gen);
  var existing = typeof(TestCaseDocumentTests).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
  var lines = File.ReadAllLines(gen!);
  var named = lines.Where(l => l.StartsWith("- Test classes:")).SelectMany(l => Regex.Matches(l, @"`([A-Za-z0-9_]+)`").Select(m => m.Groups[1].Value)).Distinct().ToList();
  Assert.NotEmpty(named);
  Assert.Empty(named.Where(n => !existing.Contains(n)));
  Assert.Contains(lines, l => l.StartsWith("Last full gate:") && Regex.IsMatch(l, @"\d+ classes, \d+ tests on [0-9a-f]{7}"));
 }
}
