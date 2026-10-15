using Microsoft.EntityFrameworkCore.ChangeTracking;

// Đọc thay đổi một cột của entity đang Modified (dùng trong IEntityChangeEventSource)
public static class EntityChanges
{
    public static bool Changed<T>(EntityEntry entry, string property, out T original)
    {
        var prop = entry.Property(property);
        original = (T)prop.OriginalValue!;
        return prop.IsModified && !Equals(prop.OriginalValue, prop.CurrentValue);
    }

    // Cột nullable từ null → có giá trị (vd. HandoverOverdueAt được đặt)
    public static bool BecameSet(EntityEntry entry, string property)
    {
        var prop = entry.Property(property);
        return prop.IsModified && prop.OriginalValue == null && prop.CurrentValue != null;
    }
}
