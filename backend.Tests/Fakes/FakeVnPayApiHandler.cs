using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace backend.Tests.Fakes;

// API merchant VNPay giả (QueryDR) ở mức HttpMessageHandler: ghi lại request, trả response do test đặt.
// Chưa đặt Responder → 503 (test không bao giờ ra mạng thật).
public sealed class FakeVnPayApiHandler : HttpMessageHandler
{
    public List<(Uri? Uri, Dictionary<string, string> Body)> Requests { get; } = [];

    public Func<Dictionary<string, string>, CancellationToken, Task<HttpResponseMessage>>? Responder { get; set; }

    // Trả cùng 1 response cho mọi request
    public void Reply(Func<Dictionary<string, string>, HttpResponseMessage> responder) =>
        Responder = (request, _) => Task.FromResult(responder(request));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Deserialize<Dictionary<string, string>>(
            await request.Content!.ReadAsStringAsync(cancellationToken))!;

        lock (Requests)
            Requests.Add((request.RequestUri, body));

        // Như WAF của VNPay (sandbox, 2026-10-14): không có User-Agent → 403
        if (request.Headers.UserAgent.Count == 0)
            return new HttpResponseMessage(HttpStatusCode.Forbidden);

        return Responder == null
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : await Responder(body, cancellationToken);
    }

    public static HttpResponseMessage Json(object fields) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(fields) };

    // Response QueryDR đã ký như VNPay (checksum theo thứ tự đặc tả). amount = vnp_Amount (x100)
    public static Dictionary<string, string> QueryDrResult(
        Dictionary<string, string> request,
        string secret,
        string responseCode,
        string transactionStatus = "",
        string amount = "",
        string transactionNo = "14123456",
        string transactionType = "01")
    {
        var fields = new Dictionary<string, string>
        {
            ["vnp_ResponseId"] = "resp" + request["vnp_RequestId"][..8],
            ["vnp_Command"] = "querydr",
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_Message"] = "QueryDR test",
            ["vnp_TmnCode"] = request["vnp_TmnCode"],
            ["vnp_TxnRef"] = request["vnp_TxnRef"],
            ["vnp_Amount"] = amount,
            ["vnp_BankCode"] = "NCB",
            ["vnp_PayDate"] = responseCode == "00" ? "20261014120500" : "",
            ["vnp_TransactionNo"] = responseCode == "00" ? transactionNo : "",
            ["vnp_TransactionType"] = responseCode == "00" ? transactionType : "",
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_OrderInfo"] = request["vnp_OrderInfo"]
        };

        return Sign(fields, secret);
    }

    // Response refund đã ký như VNPay (checksum refund: không có PromotionCode/PromotionAmount)
    public static Dictionary<string, string> RefundResult(
        Dictionary<string, string> request,
        string secret,
        string responseCode,
        string transactionStatus = "",
        string? amount = null,
        string transactionNo = "77001",
        bool sign = true)
    {
        var fields = new Dictionary<string, string>
        {
            ["vnp_ResponseId"] = "rf" + request["vnp_RequestId"][..8],
            ["vnp_Command"] = "refund",
            ["vnp_ResponseCode"] = responseCode,
            ["vnp_Message"] = "Refund test",
            ["vnp_TmnCode"] = request["vnp_TmnCode"],
            ["vnp_TxnRef"] = request["vnp_TxnRef"],
            ["vnp_Amount"] = amount ?? request["vnp_Amount"],
            ["vnp_BankCode"] = "NCB",
            ["vnp_PayDate"] = responseCode == "00" ? "20261014153000" : "",
            ["vnp_TransactionNo"] = responseCode == "00" ? transactionNo : "",
            ["vnp_TransactionType"] = request["vnp_TransactionType"],
            ["vnp_TransactionStatus"] = transactionStatus,
            ["vnp_OrderInfo"] = request["vnp_OrderInfo"]
        };

        if (!sign)
            return fields;

        fields[VnPaySignature.SecureHashKey] = VnPaySignature.Sign(VnPayQueryClient.RefundResponseHashData(fields), secret);
        return fields;
    }

    public static Dictionary<string, string> Sign(Dictionary<string, string> fields, string secret)
    {
        var signed = new Dictionary<string, string>(fields);
        signed.Remove(VnPaySignature.SecureHashKey);
        signed[VnPaySignature.SecureHashKey] = VnPaySignature.Sign(VnPayQueryClient.ResponseHashData(signed), secret);
        return signed;
    }
}
