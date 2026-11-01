// Shared HTTP boundary for service-level limits (including calls outside controllers).
public class RateLimitExceededException(string message) : Exception(message) { }
