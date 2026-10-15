using System.Reflection;
using System.Text.Json;

// Tên ↔ kiểu cho mọi DomainEvent trong assembly (tên ngắn ổn định, không phụ thuộc namespace)
public static class DomainEventTypeRegistry
{
    private static readonly Dictionary<string, Type> TypesByName =
        typeof(DomainEvent).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(DomainEvent)) && !t.IsAbstract)
            .ToDictionary(t => t.Name);

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string NameOf(DomainEvent domainEvent) => domainEvent.GetType().Name;

    public static string Serialize(DomainEvent domainEvent) =>
        JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), JsonOptions);

    public static DomainEvent Deserialize(string typeName, string payload)
    {
        if (!TypesByName.TryGetValue(typeName, out var type))
            throw new InvalidOperationException($"Unknown domain event type '{typeName}'.");

        return (DomainEvent)(JsonSerializer.Deserialize(payload, type, JsonOptions)
            ?? throw new InvalidOperationException($"Empty payload for '{typeName}'."));
    }

    public static IEnumerable<Type> HandlerImplementations(Assembly assembly) =>
        assembly.GetTypes().Where(t => !t.IsAbstract && !t.IsInterface && t.GetInterfaces().Any(IsHandlerInterface));

    public static bool IsHandlerInterface(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>);
}
