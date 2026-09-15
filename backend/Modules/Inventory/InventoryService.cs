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

    public InventoryService(
        IStockRepository StockRepository,
        IWarehouseRepository warehouseRepository,
        IProductVariantRepository productVariantRepository,
        IInventoryTransactionRepository inventoryTransactionRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _StockRepository = StockRepository;
        _warehouseRepository = warehouseRepository;
        _productVariantRepository = productVariantRepository;
        _inventoryTransactionRepository = inventoryTransactionRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }
   
    public async Task<int> GetTotalAvailableQuantityFromAllWarehousesAsync(int productVariantId)
    {
        var productVariant = await _productVariantRepository.GetByIDAsync(productVariantId);
        if(productVariant == null) throw new NotFoundException("Không tìm thấy sản phẩm này.");
        var stocks = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if(!stocks.Any()) throw new NotFoundException("không tìm thấy dữ liệu hàng của sản phẩm này trong kho.");
        var TotalavailableQuantity = stocks.Sum(x=>x.Available);
        return TotalavailableQuantity;
    }
    public async Task<List<StockResponseDto>> GetAllAsync()
    {
        var stocks = await _StockRepository.GetAllAsync();
        return _mapper.Map<List<StockResponseDto>>(stocks);
    }

    public async Task<StockResponseDto> GetByIdAsync(int stockId)
    {
        var stock = await _StockRepository.GetByIDAsync(stockId);
        if (stock == null) throw new NotFoundException("không tìm thấy stock.");
        return _mapper.Map<StockResponseDto>(stock);
    }

    public async Task<List<StockResponseDto>> GetByProductVariantIdAsync(
        int productVariantId)
    {
        var stock = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if (stock == null) throw new NotFoundException("product này ko tồn tại");
        return _mapper.Map<List<StockResponseDto>>(stock);
    }

    public async Task<List<StockResponseDto>> GetByWarehouseIdAsync(int warehouseId)
    {
        var warehouse = await _warehouseRepository.GetByIDAsync(warehouseId);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var productVariants = await _StockRepository.GetProductVariantsByWarehouseAsync(warehouseId);
        return _mapper.Map<List<StockResponseDto>>(productVariants);
    }

    public async Task<StockResponseDto> ReceiveStockAsync(
     ReceiveInventoryDto dto)
    {
        var productVariant =
            await _productVariantRepository
                .GetByIDAsync(dto.ProductVariantID);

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
            System.Console.WriteLine("bàbabfbabafff");

            await _StockRepository.AddAsync(stock);
            System.Console.WriteLine("add stock ròi đó");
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
            QuantityType = new List<InventoryQuantityType>(){InventoryQuantityType.OnHand},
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
        var productVariant = await _productVariantRepository.GetByIDAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIDAsync(dto.WarehouseID);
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
            QuantityType = new List<InventoryQuantityType>(){InventoryQuantityType.OnHand},
            Quantity = adjustedQuantity,
            Reason = dto.Reason,
            CreatedAt = DateTime.UtcNow
        };

        await _inventoryTransactionRepository
            .AddAsync(inventoryTransaction);
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<StockResponseDto>(stock);
    }
    public async Task<bool> isAvailableQuantityFullfill(int productVariantId,int quantity)
    {
        var stocks = await _StockRepository.GetStockByProductVariantIdAsync(productVariantId);
        if(stocks == null) throw new NotFoundException("không tìm thấy kho hàng của sản phẩm này, vui lòng bỏ đơn và đăt lại.");
        var availableQuantity = stocks.Sum(x=>x.Available);
        return quantity <= availableQuantity;
    }

    public async Task<List<OrderItemCommand>> isAvailableQuantityFullfillForEachOrderItem(List<OrderItemCommand> items)
    {
        var unFullfilledItems = new List<OrderItemCommand>();
        foreach(var item in items)
        {
            System.Console.WriteLine($"item: {item.productVariantId} - {item.Quantity}");
           var isAvalable =await isAvailableQuantityFullfill(item.productVariantId,item.Quantity);
           if(!isAvalable) unFullfilledItems.Add(item);
        };
        return unFullfilledItems;
        
    }
    
    public async Task<StockResponseDto> ReserveStockAsync(ReserveInventoryDto dto)
    {
        var productVariant = await _productVariantRepository.GetByIDAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIDAsync(dto.WarehouseID);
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
            QuantityType = new List<InventoryQuantityType>(){InventoryQuantityType.Reserved},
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
        var productVariant = await _productVariantRepository.GetByIDAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIDAsync(dto.WarehouseID);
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
            QuantityType = new List<InventoryQuantityType>(){InventoryQuantityType.Reserved},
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
        var productVariant = await _productVariantRepository.GetByIDAsync(dto.ProductVariantID);
        if (productVariant == null) throw new NotFoundException("không tìm thấy sản phẩm.");
        var warehouse = await _warehouseRepository.GetByIDAsync(dto.WarehouseID);
        if (warehouse == null) throw new NotFoundException("Kho này không tồn tại.");
        var stock = await _StockRepository.GetStockAsync(dto.ProductVariantID, dto.WarehouseID);
        if (stock == null) throw new NotFoundException("Không tìm thấy kho hàng của sản phẩm này.");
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

public async Task<List<InventoryChange>> CheckoutReconcile(
    List<InventoryReconcileInput> inputs)
{
    var changes = new List<InventoryChange>();

    if (inputs.Count == 0)
        return changes;

    var variantIds = inputs
        .Select(x => x.ProductVariantId)
        .Distinct()
        .ToList();

    var warehouseIds = inputs
        .Select(x => x.WarehouseId)
        .Distinct()
        .ToList();

    var inventories =
        await _inventoryRepository
            .GetByVariantAndWarehouseAsync(
                variantIds,
                warehouseIds);

    foreach (var input in inputs)
    {
        var inventory = inventories.FirstOrDefault(x =>
            x.ProductVariantId == input.ProductVariantId &&
            x.WarehouseId == input.WarehouseId);

        if (inventory is null)
        {
            changes.Add(new InventoryChange
            {
                Type = InventoryChangeType.NotFound,
                ProductVariantId = input.ProductVariantId,
                WarehouseId = input.WarehouseId,
                Message = "Inventory record no longer exists."
            });

            continue;
        }

        if (inventory.Available < input.Quantity)
        {
            changes.Add(new InventoryChange
            {
                Type = InventoryChangeType.InsufficientStock,
                ProductVariantId = input.ProductVariantId,
                WarehouseId = input.WarehouseId,
                OldAvailable = input.Quantity,
                NewAvailable = inventory.Available
            });
        }
    }

    return changes;
}

    //---------

}