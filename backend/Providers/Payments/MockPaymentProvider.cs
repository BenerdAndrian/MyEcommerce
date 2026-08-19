// //giả lập đơn vị thanh toán : Visa/momo/zalopay
// using es;

// public class MockPaymentProvider : IPaymentProvider
// {
//     public string PaymentCode => "Mock";

//     private readonly HttpContextAccessor _httpContextAccessor;
//     //trả về url payment,url này gửi lên frontend để direct ng dùng tới trang của đơn vị thanh toán tương ứng với thông tin order tương ứng
//     public async Task<PaymentCreationResult> CreatePaymentAsync(
//         Payment payment)
//     {
//         //trong provider thực tế thì nó thường sử dụng amount và orderId của payment để gán cùng vô paymentUrl để hiển thị trang thanh toán với đúng số tiền đó và đúng đơn hàng đó nhưng là trang của đơn vị thanh toán ví dụ(momo,...). Với mỗi provider khác nhau thì quy ước và cách mapping tên thuộc tính qua lại sẽ khác nhau.
//         //mã định danh của một giao dịch thanh toán do hệ thống thanh toán/provider tạo ra
//         var transactionId = $"MOCK - {Guid.NewGuid()}";
//         //ở đây ta truy cập vào request url hiện tại của httpcontext
//         var request = _httpContextAccessor.HttpContext!.Request;
//         //scheme: https hoặc http
//         var scheme = request.Scheme;
//         //host: localhost5001,..
//         var host = request.Host;
//         var baseUrl = $"{scheme}://{host}";
        
//         //
//         var paymentUrl = $"{baseUrl}/api/mock-payment/{transactionId}";
//         //url này khi user thanh toán xong thì provider sẽ gửi post data fail/success qua url callback này
//         //backend nghe url callback này api post callbackurl ở controler
//         var callbackUrl = $"{baseUrl}/api/payment/mock/callback";
//         return new PaymentCreationResult
//         {
//             Success = true,
//             PaymentUrl = paymentUrl,
//             CallbackUrl = callbackUrl,
//             transactionId = transactionId
//         };
//     }
// }