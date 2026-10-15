// "Đã mua sản phẩm" dùng chung cho đánh giá và bình luận (policy 17 + user s13): có đơn Completed chứa sản phẩm,
// item không phải quà và chưa trả hết. Một chỗ duy nhất để đổi quy tắc cho cả hai.
public interface IPurchaseVerifier
{
    Task<bool> HasPurchasedAsync(int userId, int productId);
}

public sealed class PurchaseVerifier(IOrderRepository orders) : IPurchaseVerifier
{
    public Task<bool> HasPurchasedAsync(int userId, int productId) =>
        orders.HasUserHasPurchasedProduct(userId, productId);
}
