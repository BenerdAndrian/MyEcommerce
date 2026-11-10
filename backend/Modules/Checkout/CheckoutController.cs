using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Customer")]
    public class CheckoutController : ControllerBase
    {
        private readonly ICheckoutService _CheckoutService;

        public CheckoutController(ICheckoutService CheckoutService)
        {
            _CheckoutService = CheckoutService;
        }


        // =========================================================
        // POST /api/checkout/{productVariantId}
        // Mua ngay 1 sản phẩm
        // =========================================================
        [HttpPost("{productVariantId:int}")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> CheckoutItemAsync(int productVariantId, CheckoutItemDto dto)
        {
            var Checkouts = await _CheckoutService.CheckoutItemAsync(productVariantId, dto);
            return Ok(Checkouts);
        }

        // =========================================================
        // POST /api/checkout/myCart
        // Checkout các CartItem đã chọn
        // =========================================================
        [HttpPost("myCart")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> CheckoutMyCartAsync()
        {
            var Checkouts = await _CheckoutService.CheckoutMyCartAsync();
            return Ok(Checkouts);
        }

        // =========================================================
        // Thao tác trên checkout session đã tạo
        // =========================================================

        [HttpGet("{checkoutSessionId:guid}")]
        [ProducesResponseType(typeof(CheckoutResultDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCheckoutAsync(Guid checkoutSessionId)
        {
            return Ok(await _CheckoutService.GetCheckoutAsync(checkoutSessionId));
        }

        [HttpPut("{checkoutSessionId:guid}/shipping-method")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeShippingMethodAsync(
            Guid checkoutSessionId,
            ChangeCheckoutShippingMethodRequest request)
        {
            return Ok(await _CheckoutService.ChangeShippingMethodAsync(checkoutSessionId, request));
        }

        // s15r: ghi chú của khách { "note": "..." } (null/rỗng = xóa); cả đơn tối đa 500, mỗi dòng tối đa 200
        [HttpPut("{checkoutSessionId:guid}/note")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> SetCustomerNoteAsync(Guid checkoutSessionId, CustomerNoteRequest request) =>
            Ok(await _CheckoutService.SetCustomerNoteAsync(checkoutSessionId, request.Note));

        [HttpPut("{checkoutSessionId:guid}/items/{productVariantId:int}/note")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> SetItemNoteAsync(Guid checkoutSessionId, int productVariantId, CustomerNoteRequest request) =>
            Ok(await _CheckoutService.SetItemNoteAsync(checkoutSessionId, productVariantId, request.Note));

        // s15r: add-on của 1 dòng, thay cả bộ: [{ addOnId, choiceId?, text? }] (rỗng = bỏ hết)
        [HttpPut("{checkoutSessionId:guid}/items/{productVariantId:int}/addons")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> SetItemAddOnsAsync(Guid checkoutSessionId, int productVariantId, [FromBody] List<AddOnSelectionInput> selections) =>
            Ok(await _CheckoutService.SetItemAddOnsAsync(checkoutSessionId, productVariantId, selections));

        // s15v 1d-online: ghi chú / add-on theo dòng phiên (route cũ theo variant chỉ dùng khi món có một dòng)
        [HttpPut("{checkoutSessionId:guid}/lines/{lineId:int}/note")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> SetLineNoteAsync(Guid checkoutSessionId, int lineId, CustomerNoteRequest request) =>
            Ok(await _CheckoutService.SetLineNoteAsync(checkoutSessionId, lineId, request.Note));

        [HttpPut("{checkoutSessionId:guid}/lines/{lineId:int}/addons")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> SetLineAddOnsAsync(Guid checkoutSessionId, int lineId, [FromBody] List<AddOnSelectionInput> selections) =>
            Ok(await _CheckoutService.SetLineAddOnsAsync(checkoutSessionId, lineId, selections));

        // s15q: điểm thưởng — xem lựa chọn / dùng N điểm (0 = bỏ dùng)
        // Voucher trong ví của khách cho phiên này (chọn từ ví, không gõ mã): áp được / tiết kiệm / lý do + gợi ý tốt nhất
        [HttpGet("{checkoutSessionId:guid}/voucher-options")]
        [ProducesResponseType<List<CheckoutVoucherOptionDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetVoucherOptionsAsync(Guid checkoutSessionId) =>
            Ok(await _CheckoutService.GetVoucherOptionsAsync(checkoutSessionId));

        [HttpGet("{checkoutSessionId:guid}/loyalty-points")]
        [ProducesResponseType<CheckoutLoyaltyOptionsDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetLoyaltyOptionsAsync(Guid checkoutSessionId) =>
            Ok(await _CheckoutService.GetLoyaltyOptionsAsync(checkoutSessionId));

        [HttpPut("{checkoutSessionId:guid}/loyalty-points")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ApplyLoyaltyPointsAsync(Guid checkoutSessionId, ApplyLoyaltyPointsRequest request) =>
            Ok(await _CheckoutService.ApplyLoyaltyPointsAsync(checkoutSessionId, request.Points));

        // Checkbox "mua bảo hiểm vận chuyển": { "enabled": true|false }; phí ship được báo giá lại
        [HttpPut("{checkoutSessionId:guid}/shipping-insurance")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeShippingInsuranceAsync(
            Guid checkoutSessionId,
            ChangeShippingInsuranceRequest request)
        {
            return Ok(await _CheckoutService.ChangeShippingInsuranceAsync(checkoutSessionId, request.Enabled));
        }

        [HttpPut("{checkoutSessionId:guid}/payment-method/{paymentMethodId:int}")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangePaymentMethodAsync(
            Guid checkoutSessionId,
            int paymentMethodId)
        {
            return Ok(await _CheckoutService.ChangePaymentMethodAsync(checkoutSessionId, paymentMethodId));
        }

        // s15v CC1a: cửa hàng nhận được cả đơn; chọn giao tận nơi / nhận tại cửa hàng
        [HttpGet("{checkoutSessionId:guid}/pickup-stores")]
        [ProducesResponseType<List<PickupStoreSnapshot>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetPickupStoresAsync(Guid checkoutSessionId) =>
            Ok(await _CheckoutService.GetPickupStoresAsync(checkoutSessionId));

        [HttpPut("{checkoutSessionId:guid}/fulfilment")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeFulfilmentAsync(Guid checkoutSessionId, ChangeCheckoutFulfilmentRequest request) =>
            Ok(await _CheckoutService.ChangeFulfilmentAsync(checkoutSessionId, request));

        [HttpPut("{checkoutSessionId:guid}/address/{userAddressId:int}")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ChangeAddressAsync(
            Guid checkoutSessionId,
            int userAddressId)
        {
            return Ok(await _CheckoutService.ChangeAddressAsync(checkoutSessionId, userAddressId));
        }

        // Body: { voucherId } hoặc { couponId }
        [HttpPost("{checkoutSessionId:guid}/promotions")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ApplyPromotionAsync(
            Guid checkoutSessionId,
            PromotionImplementation implementation)
        {
            return Ok(await _CheckoutService.ApplyPromotionAsync(checkoutSessionId, implementation));
        }

        [HttpDelete("{checkoutSessionId:guid}/promotions")]
        [ProducesResponseType<CheckoutResultDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> RemovePromotionAsync(
            Guid checkoutSessionId,
            [FromBody] PromotionImplementation implementation)
        {
            return Ok(await _CheckoutService.RemovePromotionAsync(checkoutSessionId, implementation));
        }

    }
}
