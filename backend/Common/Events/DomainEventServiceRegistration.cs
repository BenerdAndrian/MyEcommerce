using System.Reflection;

public static class DomainEventServiceRegistration
{
    // Đăng ký outbox, interceptor, dispatcher và TỰ ĐỘNG mọi IDomainEventHandler<T> / IEntityChangeEventSource
    // trong assembly: thêm handler mới không cần sửa DI.
    public static IServiceCollection AddDomainEvents(this IServiceCollection services, bool workersEnabled)
    {
        var assembly = typeof(DomainEvent).Assembly;

        services.AddScoped<IDomainEventOutbox, DomainEventOutbox>();
        services.AddSingleton<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddSingleton<DomainEventOutboxInterceptor>();

        foreach (var source in assembly.GetTypes().Where(t => !t.IsAbstract && typeof(IEntityChangeEventSource).IsAssignableFrom(t)))
            services.AddSingleton(typeof(IEntityChangeEventSource), source);

        foreach (var handler in DomainEventTypeRegistry.HandlerImplementations(assembly))
        {
            foreach (var contract in handler.GetInterfaces().Where(DomainEventTypeRegistry.IsHandlerInterface))
                services.AddScoped(contract, handler);
        }

        if (workersEnabled)
            services.AddHostedService<DomainEventDispatcherWorker>();

        return services;
    }
}
