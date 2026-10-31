public enum ReturnReason
{
    SpoiledProduct,
    ProductMisMatch,
    // 2026-11-01 (design/change-of-mind-returns.md): lý do phía khách → khách chịu phí ship trả, hạn riêng, đạt kiểm định nhập lại kho
    ChangeOfMind,
    // Hàng không giống hình ảnh / mô tả: user chốt xử lý như đổi ý
    NotAsPictured
}