namespace ContextIndex.Web.Components.Shared.Chat;

/// <summary>What the conversation list shows next to a conversation (<see cref="ChatConversationState"/>).</summary>
public static class ChatConversationStates
{
    /// <summary>An answer is being written ("Answering…").</summary>
    public const string Generating = "generating";
    /// <summary>The question waits for a free chat slot of its model.</summary>
    public const string Queued = "queued";
    /// <summary>A complete answer (or an access request) the owner has not seen yet.</summary>
    public const string Unseen = "unseen";
    /// <summary>The last answer failed and the owner has not seen it.</summary>
    public const string Failed = "failed";
    /// <summary>The server restarted during the last answer and the owner has not seen it.</summary>
    public const string Interrupted = "interrupted";
    /// <summary>The last answer was stopped (for example from another tab) and the owner has not seen it.</summary>
    public const string Stopped = "stopped";
}
