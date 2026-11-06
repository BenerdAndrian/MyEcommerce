using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace backend.Tests.Security;

// VX8e (design/seller-verification.md §9, user duyệt 2026-10-31): chốt chặn — không có route xóa / sửa trực tiếp cho tiền và nhật ký.
// Sửa sai phải đi qua bút toán (hủy, hoàn tiền, hóa đơn điều chỉnh, đảo dòng két, sửa phương thức có nhật ký). Thêm route mới chạm vào các
// tài nguyên này → test đỏ, buộc người viết xem lại (hoặc thêm vào danh sách ngoại lệ có lý do).
public class MoneyRouteGuardTests
{
    // Tài nguyên tiền / sổ sách / nhật ký (khớp theo đoạn route)
    private static readonly string[] MoneyResources =
        ["payment", "refund", "sales-invoice", "invoice-adjust", "cash-movement", "shift", "audit", "correction", "stocktake", "write-off", "loyalty"];

    // Ngoại lệ đã rà (route → lý do): không phải sửa / xóa tiền đã ghi
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PUT api/Checkout/{checkoutSessionId:guid}/payment-method/{paymentMethodId:int}"] = "chọn phương thức trước khi đặt đơn (chưa có tiền)",
        ["PATCH api/Payment/{paymentMethodId}/active"] = "bật / tắt phương thức thanh toán (cấu hình)",
        ["PATCH api/Payment/{paymentMethodId}/deactive"] = "bật / tắt phương thức thanh toán (cấu hình)",
        ["PUT api/admin/sales-invoices/{id:int}/buyer"] = "chỉ khi hóa đơn chưa phát hành (đã phát hành → hóa đơn điều chỉnh)",
        // COD (2026-11-06): tài khoản nhận hoàn — chỉ khi lệnh chuyển chưa gửi (Pending / Approved / Failed), mỗi lần đổi ghi lịch sử khoản hoàn
        ["PUT api/Order/me/{orderId:int}/refunds/{refundId:int}/recipient"] = "tài khoản nhận hoàn trước khi gửi lệnh chuyển, có lịch sử",
        ["PUT api/admin/payment-refunds/{refundId:int}/recipient"] = "tài khoản nhận hoàn trước khi gửi lệnh chuyển, có lịch sử",
        ["PUT api/inventory/stocktakes/{id:int}/counts"] = "số đếm khi phiếu còn đang đếm (nộp rồi thì khóa)",
        ["PUT api/inventory/stocktakes/shift-products/{productId:int}"] = "cấu hình hàng đếm mỗi ca",
        ["PUT api/Checkout/{checkoutSessionId:guid}/loyalty-points"] = "chọn dùng điểm trong phiên checkout (chưa đặt đơn)",
        ["PUT api/pos/shifts/{shiftId:int}/delivery-orders/checkout/{sessionId:guid}/address/{addressId:int}"] = "phiên checkout đơn giao từ quầy (chưa đặt đơn)",
        ["PUT api/pos/shifts/{shiftId:int}/delivery-orders/checkout/{sessionId:guid}/shipping-method"] = "phiên checkout đơn giao từ quầy (chưa đặt đơn)",
    };

    private static IEnumerable<(string Verb, string Route)> Routes()
    {
        var controllers = typeof(StatisticsController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract);
        foreach (var controller in controllers)
        {
            var prefixes = controller.GetCustomAttributes<RouteAttribute>()
                .Select(x => x.Template.Replace("[controller]", controller.Name.Replace("Controller", ""))).DefaultIfEmpty("").ToList();
            foreach (var method in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                foreach (var http in method.GetCustomAttributes<HttpMethodAttribute>())
                    foreach (var prefix in prefixes)
                    {
                        var template = http.Template ?? "";
                        var route = template.StartsWith('/') || template.StartsWith("api/", StringComparison.OrdinalIgnoreCase)
                            ? template.TrimStart('/') : string.Join('/', new[] { prefix, template }.Where(x => x.Length > 0));
                        foreach (var verb in http.HttpMethods)
                            yield return (verb, route);
                    }
        }
    }

    [Fact]
    public void No_route_deletes_money_records_or_audit_entries()
    {
        var offending = Routes().Where(r => r.Verb == "DELETE" && MoneyResources.Any(m => r.Route.Contains(m, StringComparison.OrdinalIgnoreCase))
                                            && !Allowed.ContainsKey($"{r.Verb} {r.Route}"))
            .Select(r => $"{r.Verb} {r.Route}").ToList();
        Assert.True(offending.Count == 0, "Route xóa chạm tiền / nhật ký: " + string.Join("; ", offending));
    }

    [Fact]
    public void No_route_edits_money_records_in_place_except_reviewed_ones()
    {
        var offending = Routes().Where(r => r.Verb is "PUT" or "PATCH" && MoneyResources.Any(m => r.Route.Contains(m, StringComparison.OrdinalIgnoreCase))
                                            && !Allowed.ContainsKey($"{r.Verb} {r.Route}"))
            .Select(r => $"{r.Verb} {r.Route}").ToList();
        Assert.True(offending.Count == 0, "Route sửa trực tiếp chạm tiền / nhật ký (thêm vào danh sách ngoại lệ có lý do nếu hợp lệ): " + string.Join("; ", offending));
    }

    [Fact]
    public void Order_audit_and_payment_corrections_are_read_or_append_only()
    {
        var audit = Routes().Where(r => r.Route.Contains("audit", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(audit);
        Assert.All(audit, r => Assert.Equal("GET", r.Verb));
        var corrections = Routes().Where(r => r.Route.Contains("correct", StringComparison.OrdinalIgnoreCase) || r.Route.Contains("/reverse")).ToList();
        Assert.All(corrections, r => Assert.Contains(r.Verb, new[] { "GET", "POST" }));
    }
}
