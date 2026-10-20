using es;

public interface IUserVoucherRepository
    : IBaseRepository<UserVoucher>
{
    Task<UserVoucher?>
        GetByUserIdAndVoucherIdAsync(
            int userId,
            int voucherId);

    Task<IEnumerable<UserVoucher>>
        GetByVoucherIdAsync(
            int voucherId);

    // Voucher của 1 user kèm voucher + promotion (chỉ đọc), mới phát trước
    Task<List<UserVoucher>> GetByUserIdWithVoucherAsync(int userId);
}
