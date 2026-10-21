using Microsoft.EntityFrameworkCore;

// Nhận diện lỗi ràng buộc DB khi SaveChanges: SQL Server (số lỗi) và SQLite (harness test, theo thông báo).
public static class DbConstraintErrors
{
    // 547: xóa/ghi vi phạm khóa ngoại (bản ghi đang được tham chiếu, hoặc tham chiếu không tồn tại)
    public static bool IsReferenceViolation(DbUpdateException ex) => ex.InnerException switch
    {
        Microsoft.Data.SqlClient.SqlException sql => sql.Number == 547,
        { } inner => inner.Message.Contains("FOREIGN KEY constraint failed", StringComparison.Ordinal),
        _ => false
    };

    // 2601/2627: trùng unique index / unique constraint
    public static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException switch
    {
        Microsoft.Data.SqlClient.SqlException sql => sql.Number is 2601 or 2627,
        { } inner => inner.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal),
        _ => false
    };

    // 515: ghi NULL vào cột NOT NULL — trường API cho phép bỏ trống nhưng DB bắt buộc (lưới an toàn s15c: 400 thay vì 500;
    // vẫn là lỗi code cần sửa ở service, middleware log Warning để tìm ra)
    public static bool IsNotNullViolation(DbUpdateException ex) => ex.InnerException switch
    {
        Microsoft.Data.SqlClient.SqlException sql => sql.Number == 515,
        { } inner => inner.Message.Contains("NOT NULL constraint failed", StringComparison.Ordinal),
        _ => false
    };

    // Xóa bản ghi đã có lịch sử (đơn hàng, tồn kho...): 409 kèm hướng dẫn thay vì 500
    public static async Task SaveDeletionAsync(IUnitOfWork unitOfWork, string inUseMessage)
    {
        try
        {
            await unitOfWork.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsReferenceViolation(ex))
        {
            throw new ConflictException(inUseMessage);
        }
    }
}
