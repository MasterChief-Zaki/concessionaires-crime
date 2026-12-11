using System;
using Xunit;

namespace Concessionaire.Llm.Tests;

/// <summary>A fact that runs only on Windows and is reported as skipped elsewhere, for tests of Windows-only APIs such as DPAPI.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Windows only.";
        }
    }
}
