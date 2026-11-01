// Optional modules erase their personal data inside the account-closure transaction.
// Implementations only change the local DB / enqueue durable cleanup, never call external services here.
public interface IAccountDataAnonymizer
{
    Task AnonymizeAsync(int userId, CancellationToken cancellationToken);
}
