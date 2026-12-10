using System;

namespace Concessionaire.Core.Dialogue;

/// <summary>The dialogue JSON does not match the expected shape. Path locates the problem.</summary>
public sealed class DialogueFormatException : Exception
{
    public DialogueFormatException()
    {
        Path = "$";
    }

    public DialogueFormatException(string message)
        : base(message)
    {
        Path = "$";
    }

    public DialogueFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
        Path = "$";
    }

    public DialogueFormatException(string path, string message)
        : base($"{path}: {message}")
    {
        Path = path;
    }

    public string Path { get; }
}
