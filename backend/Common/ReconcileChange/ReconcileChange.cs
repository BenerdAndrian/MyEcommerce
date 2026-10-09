public abstract class ReconcileChange<TSnapshot>
{
    public ReconcileChangeType Type { get; set; }

    public TSnapshot? OldValue { get; set; }

    public TSnapshot? NewValue { get; set; }

    public string? Message { get; set; }
}

public enum ReconcileChangeType
{
    NotFound,
    Unavailable,
    DataChanged
}