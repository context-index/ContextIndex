namespace ContextIndex.Web.Components.UI;

/// <summary>A notification shown by <see cref="ToastHost"/>.</summary>
public sealed record Toast(long Id, string Message, ToastLevel Level);

/// <summary>
/// Notifications (per circuit). Messages are announced in a polite live region; errors in
/// an assertive one. Success messages are only raised after the operation completed.
/// </summary>
public sealed class ToastService
{
    private readonly List<Toast> items = [];
    private readonly Lock gate = new();
    private long next;

    public event Action? Changed;

    public IReadOnlyList<Toast> Items
    {
        get
        {
            lock (gate) return items.ToList();
        }
    }

    public void Add(string message, ToastLevel level = ToastLevel.Info)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        lock (gate)
        {
            items.Add(new Toast(++next, message, level));
            if (items.Count > 5) items.RemoveAt(0);
        }
        Changed?.Invoke();
    }

    public void Success(string message) => Add(message, ToastLevel.Success);
    public void Info(string message) => Add(message, ToastLevel.Info);
    public void Warning(string message) => Add(message, ToastLevel.Warning);
    public void Error(string message) => Add(message, ToastLevel.Error);

    public void Dismiss(long id)
    {
        lock (gate) items.RemoveAll(t => t.Id == id);
        Changed?.Invoke();
    }
}
