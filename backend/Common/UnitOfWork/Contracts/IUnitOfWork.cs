public interface IUnitOfWork
{
   Task RollbackTransactionAsync();
   Task CommitTransactionAsync();
   Task BeginTransactionAsync();
   // Các thao tác cập nhật thẳng DB (ExecuteUpdate) phải chạy trong transaction của nghiệp vụ
   bool HasActiveTransaction { get; }
   Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}