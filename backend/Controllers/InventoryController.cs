using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class InventoryController : ControllerBase
{
    private readonly IInventoryService _inventoryService;

    public InventoryController(
        IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    // =========================
    // GET
    // =========================

    // Lấy tất cả Stock / Inventory
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var inventory = await _inventoryService.GetAllAsync();

        return Ok(inventory);
    }

    // Lấy Stock theo StockID
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var inventory = await _inventoryService.GetByIdAsync(id);

        return Ok(inventory);
    }

    // Lấy tất cả Stock của một ProductVariant
    // GET /api/inventory/variants/5
    [HttpGet("variants/{variantId:int}")]
    public async Task<IActionResult> GetByProductVariantId(int variantId)
    {
        var inventory =
            await _inventoryService.GetByProductVariantIdAsync(
                variantId);

        return Ok(inventory);
    }

    // Lấy tất cả Stock trong một Warehouse
    // GET /api/inventory/warehouses/2
    [HttpGet("warehouses/{warehouseId:int}")]
    public async Task<IActionResult> GetByWarehouseId(int warehouseId)
    {
        var inventory =
            await _inventoryService.GetByWarehouseIdAsync(
                warehouseId);

        return Ok(inventory);
    }


    // =========================
    // INVENTORY OPERATIONS
    // =========================

    // Nhập thêm hàng vào kho
    //
    // POST /api/inventory/receive
    //
    // Ví dụ:
    // {
    //     "productVariantID": 5,
    //     "warehouseID": 2,
    //     "quantity": 100
    // }
    [HttpPost("receive")]
    public async Task<IActionResult> Receive(
        ReceiveInventoryDto dto)
    {
        var inventory =
            await _inventoryService.ReceiveStockAsync(dto);

        return Ok(inventory);
    }


    // Điều chỉnh tồn kho
    //
    // POST /api/inventory/adjust
    //
    // quantity có thể âm hoặc dương
    //
    // Ví dụ:
    // {
    //     "productVariantID": 5,
    //     "warehouseID": 2,
    //     "quantity": -5,
    //     "reason": "Hàng bị hỏng"
    // }
    [HttpPost("adjust")]
    public async Task<IActionResult> Adjust(
        AdjustInventoryDto dto)
    {
        var inventory =
            await _inventoryService.AdjustStockAsync(dto);

        return Ok(inventory);
    }


    // Giữ hàng cho Order
    //
    // POST /api/inventory/reserve
    [HttpPost("reserve")]
    public async Task<IActionResult> Reserve(
        ReserveInventoryDto dto)
    {
        var inventory =
            await _inventoryService.ReserveStockAsync(dto);

        return Ok(inventory);
    }


    // Hủy giữ hàng
    //
    // POST /api/inventory/release
    [HttpPost("release")]
    public async Task<IActionResult> Release(
        ReleaseInventoryDto dto)
    {
        var inventory =
            await _inventoryService.ReleaseStockAsync(dto);

        return Ok(inventory);
    }
}
