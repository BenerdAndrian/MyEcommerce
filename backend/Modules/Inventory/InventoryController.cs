using Microsoft.AspNetCore.Authorization;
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

    // Xem tồn kho: Admin mọi kho, Warehouse chỉ kho được phân công (kho khác → 403; danh sách tự lọc)
    // Lấy tất cả Stock / Inventory

    [Authorize(Roles = "Admin,Warehouse")]
    [HttpGet]
    [ProducesResponseType<List<StockResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll()
    {
        var inventory = await _inventoryService.GetAllAsync();

        return Ok(inventory);
    }

    // Lấy Stock theo StockID
    [Authorize(Roles = "Admin,Warehouse")]
    [HttpGet("{id:int}")]
    [ProducesResponseType<StockResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(int id)
    {
        var inventory = await _inventoryService.GetByIdAsync(id);

        return Ok(inventory);
    }

    // Lịch sử nhập / xuất / giữ / trả của một dòng tồn (trang chi tiết tồn kho)
    // GET /api/inventory/12/movements?take=50
    [Authorize(Roles = "Admin,Warehouse")]
    [HttpGet("{id:int}/movements")]
    [ProducesResponseType<List<StockMovementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMovements(int id, [FromQuery] int take = 50)
    {
        return Ok(await _inventoryService.GetMovementsAsync(id, take));
    }

    // Lấy tất cả Stock của một ProductVariant
    // GET /api/inventory/variants/5
    [Authorize(Roles = "Admin,Warehouse")]
    [HttpGet("variants/{variantId:int}")]
    [ProducesResponseType<List<StockResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByProductVariantId(int variantId)
    {
        var inventory =
            await _inventoryService.GetByProductVariantIdAsync(
                variantId);

        return Ok(inventory);
    }

    // Lấy tất cả Stock trong một Warehouse
    // GET /api/inventory/warehouses/2
    [Authorize(Roles = "Admin,Warehouse")]
    [HttpGet("warehouses/{warehouseId:int}")]
    [ProducesResponseType<List<StockResponseDto>>(StatusCodes.Status200OK)]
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
    [Authorize(Roles = "Admin")]
    [HttpPost("receive")]
    [ProducesResponseType<StockResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Receive(
        ReceiveInventoryDto dto)
    {
        // Nhập tay (s15e P1): client không được tự gắn phiếu nhập PO; hàng theo PO đi qua api/warehouse/purchase-orders
        dto.GoodsReceiptLineId = null;
        dto.QuickPurchaseLineId = null;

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
    [Authorize(Roles = "Admin")]
    [HttpPost("adjust")]
    [ProducesResponseType<StockResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Adjust(
        AdjustInventoryDto dto)
    {
        var inventory =
            await _inventoryService.AdjustStockAsync(dto);

        return Ok(inventory);
    }


 


   
}
