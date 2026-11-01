public static class ChatModule
{
    public static IServiceCollection AddChatModule(this IServiceCollection services, bool workersEnabled)
    {
        services.AddScoped<ChatAccess>();
        services.AddScoped<ChatService>();
        services.AddScoped<ChatReservations>();
        services.AddScoped<ChatAudience>();
        services.AddScoped<ChatPrivacy>();
        services.AddScoped<IAccountDataAnonymizer>(sp => sp.GetRequiredService<ChatPrivacy>());
        services.AddScoped<IChatContextResolver, ChatContextResolver>();
        services.AddScoped<IChatResponder, BusinessHoursChatResponder>();
        if (workersEnabled) services.AddHostedService<ChatRetentionWorker>();
        return services;
    }
}
