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

    public InventoryService(
        IStockRepository StockRepository,
        IWarehouseRepository warehouseRepository,
        IProductVariantRepository productVariantRepository,
        IInventoryTransactionRepository inventoryTransactionRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        ILogger<InventoryService> logger,
        IWarehouseScope warehouseScope)
    {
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
        var stocks = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if (!stocks.Any()) throw new NotFoundException("không tìm thấy dữ liệu hàng của sản phẩm này trong kho.");
        var TotalavailableQuantity = stocks.Sum(x => x.Available);
        return TotalavailableQuantity;
    }
    public async Task<List<StockResponseDto>> GetAllAsync()
    {
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync();
        var stocks = await _StockRepository.GetAllAsync();
        if (viewable != null)
            stocks = stocks.Where(x => viewable.Contains(x.WarehouseID)).ToList();
        return _mapper.Map<List<StockResponseDto>>(stocks);
    }

    public async Task<StockResponseDto> GetByIdAsync(int stockId)
    {
        var stock = await _StockRepository.GetByIdAsync(stockId);
        if (stock == null) throw new NotFoundException("không tìm thấy stock.");
        await _warehouseScope.EnsureAsync(stock.WarehouseID, WarehouseAccess.View);
        return _mapper.Map<StockResponseDto>(stock);
    }

    public async Task<List<StockResponseDto>> GetByProductVariantIdAsync(
        int productVariantId)
    {
        var stock = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if (stock == null) throw new NotFoundException("product này ko tồn tại");
        var viewable = await _warehouseScope.ViewableWarehouseIdsAsync();
        if (viewable != null)
            stock = stock.Where(x => viewable.Contains(x.WarehouseID)).ToList();
        return _mapper.Map<List<StockResponseDto>>(stock);
    }

    public async Task<List<StockResponseDto>> GetByWarehouseIdAsync(int warehouseId)
    {
        var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        await _warehouseScope.EnsureAsync(warehouseId, WarehouseAccess.View);
        var productVariants = await _StockRepository.GetProductVariantsByWarehouseAsync(warehouseId);
        return _mapper.Map<List<StockResponseDto>>(productVariants);
    }

    public async Task<StockResponseDto> ReceiveStockAsync(
     ReceiveInventoryDto dto)
    {
        var productVariant =
            await _productVariantRepository
                .GetByIdAsync(dto.ProductVariantID);

        if (productVariant == null)
            throw new NotFoundException(
                "Không tìm thấy sản phẩm.");

        var warehouse =
            await _warehouseRepository
                .GetByIdAsync(dto.WarehouseID);

        if (warehouse == null)
            throw new NotFoundException(
                "Kho này không tồn tại.");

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
            Reason = "Hàng được nhập về",
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<StockResponseDto>(stock);
    }

    public async Task<StockResponseDto> AdjustStockAsync(
        AdjustInventoryDto dto)
    {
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
            Reason = dto.Reason,
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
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

    public async Task RestockReturnedAsync(int productVariantId, int warehouseId, int quantity, string reason)
    {
        if (quantity <= 0)
            throw new BadRequestException("Số lượng nhập lại không hợp lệ.");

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

        await _inventoryTransactionRepository.AddAsync(new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Return,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand },
            Quantity = quantity,
            Reason = reason,
            CreatedAt = DateTime.UtcNow
        });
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

    public async Task<StockResponseDto> SaleStockAsync(SaleInventoryDto dto)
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
        var inventoryTransaction = new InventoryTransaction
        {
            Stock = stock,
            Type = InventoryTransactionType.Sale,
            QuantityType = new List<InventoryQuantityType>() { InventoryQuantityType.OnHand, InventoryQuantityType.Reserved },
            Quantity = dto.SaleProductQuantity,
            Reason = "Xuất sản phẩm khỏi kho và vận chuyển",
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        return _mapper.Map<StockResponseDto>(stock);
    }

}