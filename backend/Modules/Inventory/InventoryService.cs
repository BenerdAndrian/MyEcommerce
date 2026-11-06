using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using AutoMapper;
using es;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;

public class InventoryService : IInventoryService
{
    private readonly IStockRepository _StockRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IProductVariantRepository _productVariantRepository;

    private readonly IInventoryTransactionRepository _inventoryTransactionRepository;

    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly ILogger<InventoryService> _logger;

    // Xem tồn kho (s15): Admin mọi kho, Warehouse chỉ kho được phân công. Nhập/điều chỉnh vẫn chỉ Admin (controller).
    private readonly IWarehouseScope _warehouseScope;

    // Giá vốn bình quân (P2): chỉ InventoryService đổi
    private readonly IVariantCostRepository _variantCosts;

    private readonly IReasonTemplateService _reasons;
    private readonly ef.StoreDbContext _db;
    private readonly ISellableStock _sellableStock;
    // F&B 3a: lô + hạn sử dụng (module tùy chọn; mặc định không có lô)
    private readonly IStockLotLedger _lots;

    public InventoryService(
        IStockRepository StockRepository,
        IWarehouseRepository warehouseRepository,
        IProductVariantRepository productVariantRepository,
        IInventoryTransactionRepository inventoryTransactionRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        ILogger<InventoryService> logger,
        IWarehouseScope warehouseScope,
        IVariantCostRepository variantCosts,
        IReasonTemplateService reasons,
        ef.StoreDbContext db,
        ISellableStock sellableStock,
        IStockLotLedger lots)
    {
        _lots = lots;
        _db = db;
        _sellableStock = sellableStock;
        _reasons = reasons;
        _variantCosts = variantCosts;
        _warehouseScope = warehouseScope;
        _logger = logger;
        _StockRepository = StockRepository;
        _warehouseRepository = warehouseRepository;
        _productVariantRepository = productVariantRepository;
        _inventoryTransactionRepository = inventoryTransactionRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<int> GetTotalAvailableQuantityFromAllWarehousesAsync(int productVariantId)
    {
        var productVariant = await _productVariantRepository.GetByIdAsync(productVariantId);
        if (productVariant == null) throw new NotFoundException("Không tìm thấy sản phẩm này.");
        // Chưa nhập kho ở đâu = còn 0 (trước s15d: 404 → chi tiết variant mới lỗi, thêm giỏ báo "không tìm thấy" thay vì hết hàng)
        // F&B 1b: món làm khi gọi = tổng số phần còn làm được ở các kho (ISellableStock)
        var stocks = await _sellableStock.ForVariantsAsync([productVariantId]);
        var TotalavailableQuantity = stocks.Sum(x => x.Available);
        return TotalavailableQuantity;
    }
    public async Task<List<StockResponseDto>> GetAllAsync()
    {
        // Nhân viên kho chỉ thấy kho được phân công; lọc trong truy vấn + nạp tên hàng / tên kho (trước đây đọc cả bảng
        // rồi lọc trong bộ nhớ, tên kho / tên hàng trống)
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync();
        var stocks = await _StockRepository.GetForViewAsync(viewable?.ToList());
        return await WithExpiryAsync(_mapper.Map<List<StockResponseDto>>(stocks));
    }

    // Màn hình tồn: thêm phần hết hạn + phần dùng được (luật IngredientStock.UsableFree; không theo lô → hết hạn 0)
    private async Task<List<StockResponseDto>> WithExpiryAsync(List<StockResponseDto> rows)
    {
        foreach (var warehouse in rows.GroupBy(x => x.WarehouseID))
        {
            var expired = await _lots.ExpiredQuantitiesAsync(warehouse.Key, warehouse.Select(x => x.ProductVariantID).ToList());
            foreach (var row in warehouse)
            {
                row.Expired = expired.GetValueOrDefault(row.ProductVariantID);
                row.UsableAvailable = new IngredientStock(row.OnHand, row.ReservedQuantity, row.Expired).UsableFree;
            }
        }
        return rows;
    }

    public async Task<StockResponseDto> GetByIdAsync(int stockId)
    {
        var stock = await _StockRepository.GetForViewByIdAsync(stockId);
        if (stock == null) throw new NotFoundException("không tìm thấy stock.");
        await _warehouseScope.EnsureAsync(stock.WarehouseID, WarehouseAccess.View);
        return (await WithExpiryAsync([_mapper.Map<StockResponseDto>(stock)])).Single();
    }

    public async Task<List<StockResponseDto>> GetByProductVariantIdAsync(
        int productVariantId)
    {
        var stock = await _StockRepository.GetForViewByVariantAsync(productVariantId);
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync();
        if (viewable != null)
            stock = stock.Where(x => viewable.Contains(x.WarehouseID)).ToList();
        return await WithExpiryAsync(_mapper.Map<List<StockResponseDto>>(stock));
    }

    // Lịch sử nhập / xuất / giữ / trả của một dòng tồn, mới nhất trước (trang chi tiết tồn kho); cùng quyền xem với dòng tồn
    public async Task<List<StockMovementDto>> GetMovementsAsync(int stockId, int take)
    {
        var stock = await _StockRepository.GetByIdAsync(stockId) ?? throw new NotFoundException("không tìm thấy stock.");
        await _warehouseScope.EnsureAsync(stock.WarehouseID, WarehouseAccess.View);
        take = Math.Clamp(take, 1, StockMovementDto.MaxTake);
        return await _db.Set<InventoryTransaction>().AsNoTracking()
            .Where(x => x.StockID == stockId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(take)
            .Select(x => new StockMovementDto
            {
                Id = x.Id, Type = x.Type, Quantity = x.Quantity, Reason = x.Reason, OrderId = x.OrderID,
                SourceType = x.SourceType, UnitCost = x.UnitCost, StockTransferId = x.StockTransferId,
                StocktakeId = x.StocktakeId, StockWriteOffId = x.StockWriteOffId, CreatedAt = x.CreatedAt
            })
            .ToListAsync();
    }

    public async Task<List<StockResponseDto>> GetByWarehouseIdAsync(int warehouseId)
    {
        var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        await _warehouseScope.EnsureAsync(warehouseId, WarehouseAccess.View);
        var productVariants = await _StockRepository.GetProductVariantsByWarehouseAsync(warehouseId);
        return await WithExpiryAsync(_mapper.Map<List<StockResponseDto>>(productVariants));
    }

    public async Task<StockResponseDto> ReceiveStockAsync(
     ReceiveInventoryDto dto)
    {
        if (dto.SourceType == InventorySourceType.Other && string.IsNullOrWhiteSpace(dto.Note))
            throw new BadRequestException("Nguồn hàng \"Khác\" cần ghi chú.");
        // Nguồn PurchaseOrder chỉ đi qua phiếu nhập của PO (không nhập tay lách số đặt / phần vượt cần duyệt)
        if (dto.SourceType == InventorySourceType.PurchaseOrder && dto.GoodsReceiptLineId == null)
            throw new BadRequestException("Hàng theo PO phải nhập qua phiếu nhập của PO.");
        if (dto.SourceType == InventorySourceType.QuickPurchase && dto.QuickPurchaseLineId == null)
            throw new BadRequestException("Hàng mua nhanh phải nhập qua phiếu mua nhanh.");

        var productVariant =
            await _productVariantRepository
                .GetByIdAsync(dto.ProductVariantID);

        if (productVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");
        // s15v F&B: món làm khi gọi / không theo dõi không có tồn riêng (mọi đường nhập: tồn đầu, nhập tay, PO)
        if (!await TracksOwnStockAsync(dto.ProductVariantID))
            throw new BadRequestException(ProductStockTrackingRules.NoOwnStockMessage);

        var warehouse =
            await _warehouseRepository
                .GetByIdAsync(dto.WarehouseID);

        if (warehouse == null)
            throw new NotFoundException(
                "Kho này không tồn tại.");

        // Tồn toàn shop trước lần nhập này → bình quân liên hoàn
        var existingQty = await OnHandAllWarehousesAsync(dto.ProductVariantID);
        var unitCost = await ApplyReceiptCostAsync(dto.ProductVariantID, existingQty, dto.ReceivedProductQuantity, dto.UnitCost);

        var stock =
            await _StockRepository.GetStockAsync(
                dto.ProductVariantID,
                dto.WarehouseID);

        if (stock == null)
        {
            stock = _mapper.Map<Stock>(dto);

            await _StockRepository.AddAsync(stock);
        }
        else
        {
            stock.OnHand += dto.ReceivedProductQuantity;
        }
        // Ghi InventoryTransaction
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Received,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = dto.ReceivedProductQuantity,
            Reason = string.IsNullOrWhiteSpace(dto.Note) ? "Hàng được nhập về" : dto.Note.Trim(),
            SourceType = dto.SourceType,
            GoodsReceiptLineId = dto.GoodsReceiptLineId,
            QuickPurchaseLineId = dto.QuickPurchaseLineId,
            UnitCost = unitCost,
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        await _lots.ApplyAsync(stock, inventoryTransaction, dto.ReceivedProductQuantity, new StockLotHint(dto.ExpiresAt));
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<StockResponseDto>(stock);
    }

    public async Task<StockResponseDto> AdjustStockAsync(
        AdjustInventoryDto dto)
    {
        var reason = await _reasons.ResolveAsync(ReasonPurpose.InventoryAdjust, new ReasonInput(dto.ReasonTemplateId, dto.Reason));
        var productVariant = await _productVariantRepository.GetByIdAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIdAsync(dto.WarehouseID);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var stock = await _StockRepository.GetStockAsync(dto.ProductVariantID, dto.WarehouseID);
        if (stock == null)
        {
            throw new NotFoundException("Không tìm thấy tồn kho sản phẩm tại kho này.");
        }
        ;

        var newOnHand = stock.OnHand + dto.AdjustProductQuantity;
        //không nên để số lượng còn thấp hơn số lượng được giữ chỗ, nếu cho phép thì phải cần thêm một quy trình backOrder phía sau như chuyển warehouse khác, refulfil order 
        if (newOnHand < stock.ReservedQuantity) throw new BadRequestException("Không thể điều chỉnh OnHand thấp hơn số lượng đang Reserved.");
        stock.OnHand = newOnHand;

        var adjustedQuantity = dto.AdjustProductQuantity;

        //ghi reason và type vô InventoryTransaction
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Adjust,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = adjustedQuantity,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        // Điều chỉnh giảm = hao hụt → lô hết hạn trước; tăng = lô chưa rõ hạn
        await _lots.ApplyAsync(stock, inventoryTransaction, adjustedQuantity, new StockLotHint(ExpiredFirst: true));
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<StockResponseDto>(stock);
    }
    public async Task<bool> isAvailableQuantityFullfill(int productVariantId, int quantity)
    {
        var stocks = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if (stocks == null) throw new NotFoundException("không tìm thấy kho hàng của sản phẩm này, vui lòng bỏ đơn và đăt lại.");
        var availableQuantity = stocks.Sum(x => x.Available);
        return quantity <= availableQuantity;
    }

    public async Task<List<OrderItemCommand>> isAvailableQuantityFullfillForEachOrderItem(List<OrderItemCommand> items)
    {
        var unFullfilledItems = new List<OrderItemCommand>();
        foreach (var item in items)
        {
            System.Console.WriteLine($"item: {item.ProductVariantId} - {item.Quantity}");
            var isAvalable = await isAvailableQuantityFullfill(item.ProductVariantId, item.Quantity);
            if (!isAvalable) unFullfilledItems.Add(item);
        }
        ;
        return unFullfilledItems;

    }

    public Task RestockReturnedAsync(int productVariantId, int warehouseId, int quantity, string reason, int? orderId = null) =>
        RestockAsync(productVariantId, warehouseId, quantity, reason, orderId, countSold: true);

    private async Task RestockAsync(int productVariantId, int warehouseId, int quantity, string reason, int? orderId, bool countSold)
    {
        if (quantity <= 0)
            throw new BadRequestException("Số lượng nhập lại không hợp lệ.");

        // P2: hàng trả nhập lại đúng giá vốn đã xuất cho đơn đó (giảm giá vốn hàng bán đúng số đã ghi), tính lại bình quân
        var soldCost = orderId is { } id
            ? InventoryCostRules.AverageOf((await _inventoryTransactionRepository.GetAllAsync(q => q.Where(x =>
                    x.OrderID == id && x.Type == InventoryTransactionType.Sale && x.Stock.ProductVariantID == productVariantId)))
                .Select(x => (x.Quantity, x.UnitCost)))
            : null;
        var unitCost = await ApplyReceiptCostAsync(productVariantId, await OnHandAllWarehousesAsync(productVariantId), quantity, soldCost);

        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId);

        if (stock == null)
        {
            stock = new Stock
            {
                ProductVariantID = productVariantId,
                WarehouseID = warehouseId,
                OnHand = 0,
                ReservedQuantity = 0
            };
            await _StockRepository.AddAsync(stock);
        }

        stock.OnHand += quantity;

        // Hàng trả về bán lại được → không còn tính là đã bán
        if (countSold)
            await ChangeSoldQuantityAsync(productVariantId, -quantity);

        var entry = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Return,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason,
            SourceType = InventorySourceType.Return,
            OrderID = orderId,
            UnitCost = unitCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(entry);
        // LT8: về đúng lô đã xuất cho đơn
        await _lots.ApplyAsync(stock, entry, quantity, StockLotHint.None);
    }

    public async Task<StockResponseDto> ReserveStockAsync(ReserveInventoryDto dto)
    {
        var productVariant = await _productVariantRepository.GetByIdAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIdAsync(dto.WarehouseID);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var stock = await _StockRepository.GetStockAsync(dto.ProductVariantID, dto.WarehouseID);
        if (stock == null) throw new NotFoundException("Không tìm thấy kho hàng của sản phẩm này.");
        if (dto.ReservedProductQuantity > stock.Available) throw new BadRequestException("Không thể giữ trước số lượng hàng lớn hơn lượng hàng hiện có.");
        await _lots.EnsureReservableAsync(stock, dto.ReservedProductQuantity);
        stock.ReservedQuantity += dto.ReservedProductQuantity;
        //ghi reason và type vô InventoryTransaction
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Reserved,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.Reserved },
            Quantity = dto.ReservedProductQuantity,
            Reason = "Khách hàng đặt",
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        return _mapper.Map<StockResponseDto>(stock);
    }

    public async Task<StockResponseDto> ReleaseStockAsync(ReleaseInventoryDto dto)
    {
        var productVariant = await _productVariantRepository.GetByIdAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIdAsync(dto.WarehouseID);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var stock = await _StockRepository.GetStockAsync(dto.ProductVariantID, dto.WarehouseID);
        if (stock == null) throw new NotFoundException("Không tìm thấy kho hàng của sản phẩm này.");
        if (dto.ReleasedProductQuantity > stock.ReservedQuantity) throw new BadRequestException("Số lượng release vượt quá số lượng đang reserved.");
        stock.ReservedQuantity -= dto.ReleasedProductQuantity;

        //ghi reason và type vô InventoryTransaction
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Released,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.Reserved },
            Quantity = dto.ReleasedProductQuantity,
            Reason = "Khách hàng hủy đơn hoặc hoàn trả sản phẩm.",
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        return _mapper.Map<StockResponseDto>(stock);
    }

    public Task<StockResponseDto> SaleStockAsync(SaleInventoryDto dto) => SellAsync(dto, countSold: true);

    // s15v F&B: món làm khi gọi — xuất từng nguyên liệu ĐANG GIỮ theo snapshot của dòng đơn (sổ kho theo đơn → giá vốn đơn / lãi gộp đúng).
    // Số đã bán tính cho MÓN (không cho nguyên liệu). Không SaveChanges (transaction của caller). Giữ / nhả: ReserveStockAsync / ReleaseStockAsync.
    public async Task SellIngredientsAsync(int dishVariantId, int dishQuantity, int warehouseId, IReadOnlyCollection<(int IngredientVariantId, int Quantity)> ingredients,
        int orderId)
    {
        foreach (var (ingredientId, quantity) in ingredients.OrderBy(x => x.IngredientVariantId))
            await SellAsync(new SaleInventoryDto { ProductVariantID = ingredientId, WarehouseID = warehouseId, SaleProductQuantity = quantity, OrderId = orderId }, countSold: false);
        await ChangeSoldQuantityAsync(dishVariantId, dishQuantity);
    }

    // s15v F&B: hủy món chưa làm — nguyên liệu về lại kho đúng giá vốn đã xuất cho đơn; món bớt số đã bán
    public async Task RestockIngredientsAsync(int dishVariantId, int dishQuantity, int warehouseId, IReadOnlyCollection<(int IngredientVariantId, int Quantity)> ingredients,
        string reason, int orderId)
    {
        foreach (var (ingredientId, quantity) in ingredients.OrderBy(x => x.IngredientVariantId))
            await RestockAsync(ingredientId, warehouseId, quantity, reason, orderId, countSold: false);
        await ChangeSoldQuantityAsync(dishVariantId, -dishQuantity);
    }

    public Task<decimal?> WriteOffAsync(int productVariantId, int warehouseId, int quantity, int writeOffId, string reason) =>
        IssueFreeStockAsync(productVariantId, warehouseId, quantity, reason, "hủy", x => (x.Type, x.StockWriteOffId) = (InventoryTransactionType.WriteOff, writeOffId),
            expiredFirst: true);

    public Task<decimal?> ProductionConsumeAsync(int productVariantId, int warehouseId, int quantity, int productionId, string reason) =>
        IssueFreeStockAsync(productVariantId, warehouseId, quantity, reason, "dùng nấu mẻ",
            x => (x.Type, x.SourceType, x.StockProductionId) = (InventoryTransactionType.ProductionOut, InventorySourceType.Production, productionId),
            expiredFirst: false);

    public async Task<decimal?> ProductionOutputAsync(int productVariantId, int warehouseId, int quantity, decimal? unitCost, int productionId, string reason)
    {
        if (quantity <= 0)
            throw new BadRequestException("Sản lượng phải lớn hơn 0.");
        if (!await TracksOwnStockAsync(productVariantId))
            throw new BadRequestException(ProductStockTrackingRules.NoOwnStockMessage);
        var existing = await OnHandAllWarehousesAsync(productVariantId);
        var cost = await ApplyReceiptCostAsync(productVariantId, existing, quantity, unitCost);
        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId);
        if (stock == null)
        {
            stock = new Stock { ProductVariantID = productVariantId, WarehouseID = warehouseId, OnHand = 0, ReservedQuantity = 0 };
            await _StockRepository.AddAsync(stock);
        }
        stock.OnHand += quantity;
        var entry = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.ProductionIn,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason.Length <= 255 ? reason : reason[..255],
            SourceType = InventorySourceType.Production,
            StockProductionId = productionId,
            UnitCost = cost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(entry);
        // LT2: hạn = giờ nấu + thời gian dùng của bán thành phẩm (module lô)
        await _lots.ApplyAsync(stock, entry, quantity, StockLotHint.None);
        return cost;
    }

    public async Task<decimal?> StocktakeAdjustAsync(int productVariantId, int warehouseId, int delta, int stocktakeId, string reason, DateTime? expiresAt,
        IReadOnlyList<StockLotTarget>? lotTargets = null)
    {
        if (delta == 0 && lotTargets is not { Count: > 0 })
            throw new BadRequestException("Chênh lệch kiểm kê phải khác 0.");
        if (!await TracksOwnStockAsync(productVariantId))
            throw new BadRequestException(ProductStockTrackingRules.NoOwnStockMessage);
        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId);
        if (stock == null)
        {
            if (delta < 0)
                throw new BadRequestException("Kho chưa có tồn của sản phẩm này để ghi hao hụt.");
            stock = new Stock { ProductVariantID = productVariantId, WarehouseID = warehouseId, OnHand = 0, ReservedQuantity = 0 };
            await _StockRepository.AddAsync(stock);
        }
        if (stock.OnHand + delta < stock.ReservedQuantity)
        {
            var sku = await _db.Set<ProductVariants>().Where(x => x.Id == productVariantId).Select(x => x.SKU).SingleAsync();
            throw new ConflictException($"{sku}: tồn sau kiểm kê ({stock.OnHand + delta}) thấp hơn phần đang giữ cho đơn ({stock.ReservedQuantity}) — xử lý đơn đang giữ trước.");
        }
        stock.OnHand += delta;
        // Thừa / thiếu không có giá nhập → bình quân giữ nguyên, sổ ghi bình quân hiện tại (KK6)
        var unitCost = (await _variantCosts.GetTrackedAsync(productVariantId))?.AverageCost;
        var entry = new InventoryTransaction
        {
            Stock = stock,
            Type = delta < 0 ? InventoryTransactionType.StocktakeOut : InventoryTransactionType.StocktakeIn,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = Math.Abs(delta),
            Reason = reason.Length <= 255 ? reason : reason[..255],
            StocktakeId = stocktakeId,
            UnitCost = unitCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(entry);
        await _lots.ApplyAsync(stock, entry, delta, new StockLotHint(expiresAt, ExpiredFirst: true, lotTargets));
        return unitCost;
    }

    // Một chỗ cho mọi lần xuất khỏi phần CÒN TRỐNG (OnHand − Reserved) theo giá vốn bình quân: hủy hàng, nấu mẻ.
    // ⚙️ Stock có concurrency token → quầy / đơn tranh cùng lúc: bên sau 409 ở SaveChanges của caller.
    private async Task<decimal?> IssueFreeStockAsync(int productVariantId, int warehouseId, int quantity, string reason, string action, Action<InventoryTransaction> link,
        bool expiredFirst)
    {
        if (quantity <= 0)
            throw new BadRequestException($"Số lượng {action} phải lớn hơn 0.");
        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId);
        var sku = await _db.Set<ProductVariants>().Where(x => x.Id == productVariantId).Select(x => x.SKU).SingleOrDefaultAsync()
                  ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (stock == null || stock.Available < quantity)
            throw new BadRequestException($"{sku}: chỉ {action} được phần còn trống ({Math.Max(0, stock?.Available ?? 0)}), không lấy hàng đang giữ cho đơn.");
        stock.OnHand -= quantity;
        var unitCost = (await _variantCosts.GetTrackedAsync(productVariantId))?.AverageCost;
        var entry = new InventoryTransaction
        {
            Stock = stock,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason.Length <= 255 ? reason : reason[..255],
            UnitCost = unitCost,
            CreatedAt = DateTime.UtcNow
        };
        link(entry);
        await _inventoryTransactionRepository.AddAsync(entry);
        await _lots.ApplyAsync(stock, entry, -quantity, new StockLotHint(ExpiredFirst: expiredFirst));
        return unitCost;
    }

    private Task<bool> TracksOwnStockAsync(int productVariantId) =>
        _db.Set<ProductVariants>().Where(x => x.Id == productVariantId)
            .Select(x => x.Product.StockTracking == ProductStockTracking.Stocked).SingleAsync();

    private async Task<StockResponseDto> SellAsync(SaleInventoryDto dto, bool countSold)
    {
        var productVariant = await _productVariantRepository.GetByIdAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIdAsync(dto.WarehouseID);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var stock = await _StockRepository.GetStockAsync(dto.ProductVariantID, dto.WarehouseID);
        if (stock == null) throw new NotFoundException("Không tìm thấy kho hàng của sản phẩm này.");

        // Hàng xuất bán phải đang được giữ chỗ: thiếu Reserved/OnHand = dữ liệu tồn đã lệch (giữ/trả 2 lần...).
        // Không ghi số âm (bán vượt tồn); dừng lại để đối soát thay vì che lỗi.
        if (dto.SaleProductQuantity <= 0 ||
            dto.SaleProductQuantity > stock.ReservedQuantity ||
            dto.SaleProductQuantity > stock.OnHand)
        {
            _logger.LogCritical(
                "Xuất bán {Quantity} variant {VariantId} tại kho {WarehouseId} vượt tồn (OnHand {OnHand}, Reserved {Reserved}): cần đối soát tồn kho.",
                dto.SaleProductQuantity,
                dto.ProductVariantID,
                dto.WarehouseID,
                stock.OnHand,
                stock.ReservedQuantity);

            throw new ConflictException("Tồn kho giữ chỗ không đủ để xuất bán, cần đối soát tồn kho.");
        }

        stock.ReservedQuantity -= dto.SaleProductQuantity;
        stock.OnHand -= dto.SaleProductQuantity;

        if (countSold)
            await ChangeSoldQuantityAsync(dto.ProductVariantID, dto.SaleProductQuantity);
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Sale,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand, InventoryQuantityType.Reserved },
            Quantity = dto.SaleProductQuantity,
            // P2: xuất theo giá vốn bình quân tại thời điểm xuất (null = variant chưa có giá vốn)
            UnitCost = (await _variantCosts.GetTrackedAsync(dto.ProductVariantID))?.AverageCost,
            OrderID = dto.OrderId,
            Reason = "Xuất sản phẩm khỏi kho và vận chuyển",
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        await _lots.ApplyAsync(stock, inventoryTransaction, -dto.SaleProductQuantity, StockLotHint.None);
        return _mapper.Map<StockResponseDto>(stock);
    }

    // Tồn toàn hệ thống cho giá vốn bình quân = tồn các kho + hàng đang điều chuyển (đã rời kho đi, chưa tới kho đến)
    private async Task<int> OnHandAllWarehousesAsync(int productVariantId) =>
        (await _StockRepository.GetStockByProductVariantIdAsync(productVariantId)).Sum(x => x?.OnHand ?? 0)
        + await _db.Set<StockTransferLine>().Where(x => x.ProductVariantId == productVariantId)
            .SumAsync(x => x.ShippedQuantity - x.ReceivedQuantity - x.LostQuantity);

    public async Task TransferOutAsync(int productVariantId, int warehouseId, int quantity, int transferId, string reason)
    {
        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId)
            ?? throw new NotFoundException("Không tìm thấy tồn kho sản phẩm tại kho đi.");
        // Hàng xuất điều chuyển đã được giữ khi duyệt (T3); thiếu = tồn đã lệch → dừng để đối soát
        if (quantity <= 0 || quantity > stock.ReservedQuantity || quantity > stock.OnHand)
            throw new ConflictException("Tồn kho giữ chỗ không đủ để xuất điều chuyển, cần đối soát tồn kho.");
        stock.ReservedQuantity -= quantity;
        stock.OnHand -= quantity;
        var entry = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.TransferOut,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand, InventoryQuantityType.Reserved },
            Quantity = quantity,
            Reason = reason,
            SourceType = InventorySourceType.Transfer,
            StockTransferId = transferId,
            UnitCost = (await _variantCosts.GetTrackedAsync(productVariantId))?.AverageCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(entry);
        await _lots.ApplyAsync(stock, entry, -quantity, StockLotHint.None);
    }

    public async Task TransferInAsync(int productVariantId, int warehouseId, int quantity, int transferId, string reason)
    {
        if (quantity <= 0)
            throw new BadRequestException("Số lượng nhận điều chuyển không hợp lệ.");
        var stock = await _StockRepository.GetStockAsync(productVariantId, warehouseId);
        if (stock == null)
        {
            stock = new Stock { ProductVariantID = productVariantId, WarehouseID = warehouseId, OnHand = 0, ReservedQuantity = 0 };
            await _StockRepository.AddAsync(stock);
        }
        stock.OnHand += quantity;
        var entry = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.TransferIn,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason,
            SourceType = InventorySourceType.Transfer,
            StockTransferId = transferId,
            UnitCost = (await _variantCosts.GetTrackedAsync(productVariantId))?.AverageCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(entry);
        // Lô ở kho đến mang hạn của lô đã xuất ở kho đi (module lô)
        await _lots.ApplyAsync(stock, entry, quantity, StockLotHint.None);
    }

    public async Task<decimal?> ConvertStockAsync(int fromVariantId, int toVariantId, int warehouseId, int quantity, decimal? extraUnitCost, int conversionId, string reason)
    {
        var source = await _StockRepository.GetStockAsync(fromVariantId, warehouseId)
            ?? throw new NotFoundException("Kho này chưa có hàng nguồn.");
        // ⚙️ Chỉ phần còn trống (OnHand − Reserved); Stock có concurrency token → quầy / đơn tranh cùng lúc: bên sau 409
        if (quantity > source.Available)
            throw new BadRequestException($"Hàng nguồn không đủ: còn trống {Math.Max(0, source.Available)}.");
        var sourceCost = (await _variantCosts.GetTrackedAsync(fromVariantId))?.AverageCost;
        source.OnHand -= quantity;
        var outEntry = new InventoryTransaction
        {
            Stock = source,
            Type = InventoryTransactionType.ConvertOut,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason,
            SourceType = InventorySourceType.Conversion,
            StockConversionId = conversionId,
            UnitCost = sourceCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(outEntry);
        await _lots.ApplyAsync(source, outEntry, -quantity, StockLotHint.None);

        // Đích nhận như một lần nhập có giá (giá vốn bình quân đích tính lại); giá nguồn giữ nguyên (xuất theo bình quân)
        var existing = await OnHandAllWarehousesAsync(toVariantId);
        var targetCost = await ApplyReceiptCostAsync(toVariantId, existing, quantity, StockConversionRules.TargetUnitCost(sourceCost, extraUnitCost));
        var target = await _StockRepository.GetStockAsync(toVariantId, warehouseId);
        if (target == null)
        {
            target = new Stock { ProductVariantID = toVariantId, WarehouseID = warehouseId, OnHand = 0, ReservedQuantity = 0 };
            await _StockRepository.AddAsync(target);
        }
        target.OnHand += quantity;
        var inEntry = new InventoryTransaction
        {
            Stock = target,
            Type = InventoryTransactionType.ConvertIn,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason,
            SourceType = InventorySourceType.Conversion,
            StockConversionId = conversionId,
            UnitCost = targetCost,
            CreatedAt = DateTime.UtcNow
        };
        await _inventoryTransactionRepository.AddAsync(inEntry);
        // Hàng đích mang hạn sớm nhất của lô nguồn đã xuất (module lô)
        await _lots.ApplyAsync(target, inEntry, quantity, StockLotHint.None);
        return sourceCost;
    }

    // Giá vốn bình quân liên hoàn chỉ đổi ở đây (P2): lần nhập có giá → (tồn × bình quân + nhập × giá) / (tồn + nhập).
    // Không có giá → giữ bình quân, sổ ghi giá bình quân hiện tại (null nếu chưa có). Trả về giá ghi vào sổ cho lần nhập.
    private async Task<decimal?> ApplyReceiptCostAsync(int productVariantId, int existingQty, int quantity, decimal? unitCost)
    {
        var cost = await _variantCosts.GetTrackedAsync(productVariantId);
        if (unitCost is not { } price)
            return cost?.AverageCost;
        if (price < 0)
            throw new BadRequestException("Giá nhập không được âm.");

        var isNew = cost == null;
        if (cost == null)
        {
            cost = new VariantCost { ProductVariantId = productVariantId };
            _variantCosts.Add(cost);
        }

        cost.AverageCost = InventoryCostRules.NewAverage(existingQty, isNew ? null : cost.AverageCost, quantity, price);
        cost.UpdatedAt = DateTime.UtcNow;
        cost.Version++;
        return Math.Round(price, InventoryCostRules.CostDecimals, MidpointRounding.AwayFromZero);
    }

    // Số đã bán (ProductVariants.SoldQuantity) chỉ đổi ở đây: + khi xuất kho bán, − khi hàng trả nhập lại kho.
    // Cập nhật thẳng DB nên phải nằm trong transaction của nghiệp vụ: lỗi sau đó thì rollback cùng tồn kho.
    private async Task ChangeSoldQuantityAsync(int productVariantId, int delta)
    {
        if (!_unitOfWork.HasActiveTransaction)
        {
            throw new InvalidOperationException(
                "Cập nhật số đã bán phải chạy trong transaction của nghiệp vụ (cùng thay đổi tồn kho).");
        }

        await _productVariantRepository.ChangeSoldQuantityAsync(productVariantId, delta);
    }
}