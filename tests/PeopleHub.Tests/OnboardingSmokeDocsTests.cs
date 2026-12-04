using System.Text.RegularExpressions;
using Xunit;
namespace PeopleHub.Tests;

/// <summary>NEW-09: the onboarding smoke runbook and script stay in step and carry no secrets. TC-NEW-09-3 (secret scan of the runbook and script), AC3 (script covers login, language, employee add, leave, approval, attendance, payroll preview, export, cleanup) and TC-NEW-09-2 (a failing step is reported by name and stops the run). The live run (TC-NEW-09-1, TC-NEW-09-2 end to end) is done by hand against staging and recorded in docs/ONBOARDING-SMOKE-RUNBOOK.md.</summary>
public class OnboardingSmokeDocsTests
{
 static string? Find(string rel) { var d = new DirectoryInfo(AppContext.BaseDirectory); while (d != null && !File.Exists(Path.Combine(d.FullName, rel))) d = d.Parent; return d == null ? null : Path.Combine(d.FullName, rel); }
 [Fact] public void RunbookAndScriptContainNoSecrets()
 {
  foreach (var rel in new[] { "docs/ONBOARDING-SMOKE-RUNBOOK.md", "scripts/onboarding-smoke.cjs" })
  {
   var p = Find(rel); Assert.NotNull(p); var t = File.ReadAllText(p!);
   Assert.DoesNotMatch(@"(?i)(password|token|secret|api[_-]?key)\s*[:=]\s*['""]?[A-Za-z0-9+/_\-]{12,}", t);
   Assert.DoesNotMatch(@"ghp_[A-Za-z0-9]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY", t);
  }
 }
 [Fact] public void ScriptCoversTheRequiredStepsInOrderAndReportsFailuresByName()
 {
  var p = Find("scripts/onboarding-smoke.cjs"); Assert.NotNull(p); var t = File.ReadAllText(p!);
  var names = Regex.Matches(t, @"step\('(\d+) ([^']+)'").Select(m => m.Groups[2].Value.ToLowerInvariant()).ToList();
  string[] required = { "login", "language", "employee", "leave request", "approval", "attendance", "payroll", "export", "cleanup" };
  var at = -1;
  foreach (var r in required) { var i = names.FindIndex(at + 1, n => n.Contains(r)); Assert.True(i > at, "step '" + r + "' missing or out of order"); at = i; }
  Assert.Contains("'FAIL ' + name", t); Assert.Contains("SMOKE FAILED at step", t); Assert.Contains("PEOPLEHUB_SMOKE_BREAK", t);
 }
}
