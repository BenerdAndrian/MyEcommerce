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
}