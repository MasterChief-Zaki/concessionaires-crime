namespace Concessionaire.Core.Dialogue;

public enum DialogueProblemCode
{
    UnknownReference,
    MissingDefaultAnswer,
    UnreachableAnswer,
    DuplicateId,
}

/// <summary>A content problem. Path points into the definition, for example questions[2].answers[0].</summary>
public sealed record DialogueProblem(DialogueProblemCode Code, string Path, string Message);
