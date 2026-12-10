using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Case;

/// <summary>Case generation failed; <see cref="Problems"/> lists what the last attempt got wrong.</summary>
public sealed class CaseGenerationException(string message, IReadOnlyList<string> problems) : Exception(message)
{
    public IReadOnlyList<string> Problems { get; } = problems;
}
