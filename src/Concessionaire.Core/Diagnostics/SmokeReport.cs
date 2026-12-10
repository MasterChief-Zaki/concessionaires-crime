using System.Collections.Generic;
using System.Text;

namespace Concessionaire.Core.Diagnostics;

/// <summary>One check in a <see cref="SmokeReport"/>.</summary>
public sealed record SmokeItem(string Name, bool Passed, string Detail);

/// <summary>
/// Collects the results of the release smoke check. It passes only when at least one check ran
/// and every check passed, so a run that checked nothing still fails.
/// </summary>
public sealed class SmokeReport
{
    private readonly List<SmokeItem> _items = [];

    public IReadOnlyList<SmokeItem> Items => _items;

    /// <summary>0 if every check passed and at least one ran, otherwise 1.</summary>
    public int ExitCode => _items.Count > 0 && _items.TrueForAll(item => item.Passed) ? 0 : 1;

    public void Pass(string name, string detail = "") => _items.Add(new(name, true, detail ?? string.Empty));

    public void Fail(string name, string detail) => _items.Add(new(name, false, detail ?? string.Empty));

    /// <summary>"SMOKE OK" or "SMOKE FAIL", then one line per check.</summary>
    public string Format()
    {
        var text = new StringBuilder(ExitCode == 0 ? "SMOKE OK" : "SMOKE FAIL");
        foreach (var item in _items)
        {
            text.Append('\n').Append(item.Passed ? "  ok   " : "  FAIL ").Append(item.Name);
            if (item.Detail.Length > 0)
            {
                text.Append(": ").Append(item.Detail);
            }
        }

        return text.ToString();
    }
}
