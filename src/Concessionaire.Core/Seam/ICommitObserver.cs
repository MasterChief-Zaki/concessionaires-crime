namespace Concessionaire.Core.Seam;

/// <summary>
/// Implemented by a rule that tracks conversation state, such as the floor. The seam calls
/// it for each committed message before any participant receives it, so sends made from
/// receive callbacks are validated against the updated state.
/// </summary>
public interface ICommitObserver
{
    void OnCommitted(ConversationMessage message);
}
