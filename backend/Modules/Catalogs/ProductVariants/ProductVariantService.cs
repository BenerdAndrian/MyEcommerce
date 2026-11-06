using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AutoMapper;
using es.Controllers;
using StackExchange.Redis;

public class ProductVariantService : IProductVariantService
{
    private readonly IProductRepository _productRepository;
    private readonly IProductVariantRepository _productVariantRepository;
    private readonly IOptionValueRepository _optionValueRepository;
    private readonly IProductOptionRepository _ProductOptionRepository;
    private readonly IInventoryService _inventoryService;
    private readonly IProductVariantValueRepository _productVariantValueRepository;
    private readonly IStockRepository _stockRepository;
    private readonly IProductVariantSpecificationService _specifications;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IVariantBarcodeService _barcodes;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOptionTemplateService _templates;
    private readonly IVariantPurchaseAvailability _purchaseAvailability;

    public ProductVariantService(
        IInventoryService inventoryService,
        IProductRepository productRepository,
        IStockRepository stockRepository,
        IProductVariantRepository productVariantRepository,
        IOptionValueRepository optionValueRepository,
        IProductVariantValueRepository productVariantValueRepository,
        IProductOptionRepository ProductOptionRepository,
        IProductVariantSpecificationService specifications,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IVariantBarcodeService barcodes,
        ICurrentUserService currentUserService,
        IOptionTemplateService templates,
        IVariantPurchaseAvailability purchaseAvailability)
    {
        _templates = templates;
        _purchaseAvailability = purchaseAvailability;
        _barcodes = barcodes;
        _currentUserService = currentUserService;
        _specifications = specifications;
        _productRepository = productRepository;
        _inventoryService = inventoryService;
        _stockRepository = stockRepository;
        _ProductOptionRepository = ProductOptionRepository;
        _productVariantValueRepository = productVariantValueRepository;
        _productVariantRepository = productVariantRepository;
        _optionValueRepository = optionValueRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<GetProductVariantResponseDto> CreateAsync(
        int id,
        CreateProductVariantDto dto)
    {
        // 1. Check Product
        var product = await _productRepository
            .GetByIdAsync(id);
        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        var initialStocks = ValidateInitialStocks(dto.InitialStocks);

        // 2. SKU: bỏ trống → tự sinh; có thì duy nhất toàn hệ thống (tham số đầu là variant được loại trừ — tạo mới
        //    thì không có. Trước đây truyền productId: variant có Id trùng productId bị bỏ qua → SKU trùng lọt qua)
        var sku = string.IsNullOrWhiteSpace(dto.SKU)
            ? await GenerateSkuAsync(id)
            : dto.SKU.Trim();
        if (await _productVariantRepository.ExistsSkuAsync(0, sku))
            throw new BadRequestException(
                "SKU đã tồn tại.");
        var barcode = BarcodeRules.NormalizeForStorage(dto.Barcode);
        await _barcodes.EnsureCodesFreeAsync(0, sku, barcode);

        // 3. OptionValue có thật, thuộc product, tổ hợp hợp lệ (VariantOptionRules)
        var optionValues = await LoadProductOptionValuesAsync(id, dto.OptionValueIDs);
        await EnsureValidCombinationAsync(id, null, optionValues);

        // 3b. Thông số cấp phiên bản (user 2026-11-05): mỗi thông số một lần, đủ thông số bắt buộc cấp phiên bản của danh mục.
        //     Mọi đường tạo phiên bản (lẻ, sinh tổ hợp, mặc định khi tạo sản phẩm) đi qua đây.
        var attributes = dto.Attributes ?? [];
        if (attributes.GroupBy(x => x.AttributeId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi thông số của phiên bản chỉ nhập một lần.");
        var missing = await _templates.MissingRequiredAttributesAsync(product.CategoryID, attributes.Select(x => x.AttributeId), AttributeLevel.Variant);
        if (missing.Count > 0)
            throw new BadRequestException($"Thiếu thông số bắt buộc của phiên bản: {string.Join(", ", missing)}.");

        // 4. Tạo ProductVariant + ProductVariantValue
        var productVariants = _mapper.Map<ProductVariants>(dto);
        productVariants.ProductID = id;
        productVariants.SKU = sku;
        productVariants.Barcode = barcode;

        foreach (var optionValue in optionValues)
        {
            productVariants.ProductVariantValues.Add(
                new ProductVariantValue
                {
                    OptionValueID = optionValue.Id
                });
        }

        // 5. Lưu variant + nhập tồn ban đầu trong 1 transaction (nhập kho cần Id của variant).
        //    Đã có transaction của caller (tạo sản phẩm + variant mặc định) thì chạy trong đó.
        var ownsTransaction = !_unitOfWork.HasActiveTransaction;
        if (ownsTransaction)
            await _unitOfWork.BeginTransactionAsync();

        try
        {
            await _productVariantRepository.AddAsync(productVariants);
            await _unitOfWork.SaveChangesAsync();

            // P4b: chưa có mã (hàng của shop / hàng không nhãn) → EAN-13 nội bộ dựng từ Id (cần Id → sau lần lưu đầu)
            if (productVariants.Barcode == null)
            {
                await _barcodes.AssignInternalIfMissingAsync(productVariants);
                await _unitOfWork.SaveChangesAsync();
            }

            foreach (var stock in initialStocks)
            {
                await _inventoryService.ReceiveStockAsync(new ReceiveInventoryDto
                {
                    ProductVariantID = productVariants.Id,
                    WarehouseID = stock.WarehouseId,
                    ReceivedProductQuantity = stock.Quantity,
                    SourceType = InventorySourceType.OpeningBalance,
                    UnitCost = stock.UnitCost,
                    ExpiresAt = stock.ExpiresAt
                });
            }

            // Thông số cấp phiên bản: cùng luật kiểu giá trị như sửa sau (ProductVariantSpecificationService); lỗi → rollback cả phiên bản
            foreach (var attribute in attributes)
            {
                await _specifications.CreateAsync(productVariants.Id, new CreateProductVariantSpecificationDto
                {
                    SpecificationId = attribute.AttributeId,
                    ValueString = attribute.ValueString,
                    ValueDecimal = attribute.ValueDecimal,
                    ValueBool = attribute.ValueBool,
                    ValueInt = attribute.ValueInt
                });
            }

            if (ownsTransaction)
                await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            if (ownsTransaction)
                await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return _mapper.Map<GetProductVariantResponseDto>(productVariants);
    }

    public async Task EnsureRequiredSpecsForCategoryAsync(int productId, int categoryId)
    {
        foreach (var variant in await _productVariantRepository.GetByProductIdAsync(productId))
        {
            var present = (await _specifications.GetByProductVariantIdAsync(variant.Id)).Select(x => x.AttributeId);
            var missing = await _templates.MissingRequiredAttributesAsync(categoryId, present, AttributeLevel.Variant);
            if (missing.Count > 0)
                throw new BadRequestException(
                    $"Phiên bản {variant.SKU} thiếu thông số bắt buộc của danh mục mới: {string.Join(", ", missing)}. Thêm thông số cho phiên bản trước khi đổi danh mục.");
        }
    }

    // Tồn ban đầu: số lượng không âm, mỗi kho 1 dòng; dòng 0 bỏ qua (kho chưa có hàng = 0)
    private static List<InitialStockDto> ValidateInitialStocks(List<InitialStockDto>? stocks)
    {
        stocks ??= [];

        if (stocks.Any(x => x.Quantity < 0))
            throw new BadRequestException("Số lượng tồn kho ban đầu không được âm.");
        if (stocks.Any(x => x.UnitCost < 0))
            throw new BadRequestException("Giá vốn tồn đầu không được âm.");

        if (stocks.GroupBy(x => x.WarehouseId).Any(g => g.Count() > 1))
            throw new BadRequestException("Mỗi kho chỉ nhập tồn ban đầu một lần.");

        return stocks.Where(x => x.Quantity > 0).ToList();
    }

    // SKU tự sinh: SP{productId} cho variant đầu tiên, SP{productId}-{n} cho các variant sau (bỏ qua mã đã có)
    private async Task<string> GenerateSkuAsync(int productId)
    {
        var count = (await _productVariantRepository.GetByProductIdAsync(productId)).Count;

        for (var n = count; ; n++)
        {
            var candidate = n == 0 ? $"SP{productId}" : $"SP{productId}-{n + 1}";
            if (!await _productVariantRepository.ExistsSkuAsync(0, candidate))
                return candidate;
        }
    }

    private async Task<List<OptionValue>> LoadProductOptionValuesAsync(int productId, List<int>? optionValueIds)
    {
        var ids = (optionValueIds ?? []).Distinct().ToList();
        var optionValues = await _optionValueRepository.GetByIdWithProductOptionsAsync(ids);

        if (optionValues.Count != ids.Count)
            throw new BadRequestException(
                "Một hoặc nhiều OptionValue không tồn tại.");

        if (optionValues.Any(x => x.ProductOptions.ProductID != productId))
            throw new BadRequestException(
                "OptionValue không thuộc Product này.");

        return optionValues;
    }

    private async Task EnsureValidCombinationAsync(int productId, int? variantId, List<OptionValue> optionValues)
    {
        var productOptions = (await _ProductOptionRepository.GetByProductIdAsync(productId))
            .ToDictionary(x => x.Id, x => x.OptionName);

        var others = (await _productVariantRepository.GetByProductIdWithValuesAsync(productId))
            .Where(x => x.Id != variantId)
            .Select(x => new VariantOptionRules.ExistingVariant(
                x.ProductVariantValues.Select(v => v.OptionValueID).ToList()));

        var violation = VariantOptionRules.Check(
            productOptions,
            optionValues.Select(x => (x.ProductOptionID, x.Id)).ToList(),
            others);

        if (violation == null)
            return;

        if (violation.IsConflict)
            throw new ConflictException(violation.Message);

        throw new BadRequestException(violation.Message);
    }

    public async Task<List<GetProductVariantResponseDto>>
    GetByProductIdAsync(int productId)
    {
        var product = await _productRepository
            .GetByIdAsync(productId);

        // Khách / ẩn danh: sản phẩm ngừng bán hoặc nguyên liệu = không tồn tại (như GET api/Product/{id}),
        // và chỉ thấy phiên bản đang bán. Trước đây khách nhận cả phiên bản đã ngừng bán (chọn được trên trang sản phẩm).
        var sellableOnly = !_currentUserService.IsInRole("Admin");
        if (product == null || (sellableOnly && (!product.IsActive || !ProductAvailability.IsSaleType(product.ProductType))))
            throw new NotFoundException(
                "Không tìm thấy Product.");

        var variants = (await _productVariantRepository
            .GetByProductIdAsync(productId))
            .Where(variant => !sellableOnly || variant.IsActive)
            .ToList();

        // Còn hàng theo từng phiên bản (giao tận nơi / nhận tại cửa hàng) — cùng luật tồn + kho với checkout
        var purchase = await _purchaseAvailability.ForVariantsAsync(variants.Select(x => x.Id).ToList());

        return variants.Select(variant =>
        {
            var options = purchase.GetValueOrDefault(variant.Id) ?? VariantPurchaseOptions.None;
            return new GetProductVariantResponseDto
            {
                ProductVariantID = variant.Id,
                ProductID = variant.ProductID,
                SKU = variant.SKU,
                Barcode = variant.Barcode,
                Price = variant.Price,
                SoldQuantity = variant.SoldQuantity,
                IsActive = variant.IsActive,

                OptionValues = variant.ProductVariantValues
                    .Select(x => x.OptionValue.Id)
                    .ToList(),

                OnStock = options.OnStock,
                DeliveryAvailable = options.Delivery,
                PickupAvailable = options.Pickup
            };
        })
            .ToList();
    }

    public async Task<GetProductVariantOptionValueResponseDto>
    GetProductVariantDetailByProductId(int ProductVariantId)
    {
        var variant = await _productVariantRepository
            .GetByIdAsync(ProductVariantId);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");
        //tính tổng available quantity của mọi warehouse(sau này phát triển thêm chỉ tính quantity tổng của các warehouse gần khách hàng user, tính tổng các kho này sẽ dùng cho thống kê dashboard)
       
        var totalAvailableQuantity = await _inventoryService.GetTotalAvailableQuantityFromAllWarehousesAsync(variant.Id);
        var product = await _productRepository.GetByIdAsync(variant.ProductID);
        if (product == null) throw new NotFoundException("productVariant thuộc về một product không có thật.");
        var a = await _productVariantValueRepository.GetByProductVariantIdAsync(variant.Id);
        var OptionValueIds = a.Select(x => x.OptionValueID).ToList();
        var OptionValues = await _optionValueRepository.GetByIdsAsync(OptionValueIds);
        var optionIds = OptionValues.Select(x => x.ProductOptionID).ToList();
        var productOptions = await _ProductOptionRepository.GetProductOptionByIdsAsync(optionIds);
        //trường hợp này nên viết thủ công vì có khá nhiều logic, tác hợp dữ liệu ko đơn thuần là entity->DTO 1-1
        return new GetProductVariantOptionValueResponseDto
        {
            ProductId = variant.ProductID,
            ProductName = product.ProductName,
            TotalAvailableQuantity = totalAvailableQuantity,
            // Theo thứ tự option rồi thứ tự value (s15e O1)
            OptionValues = OptionValues
                .OrderBy(x => productOptions.FirstOrDefault(o => o.Id == x.ProductOptionID)?.SortOrder ?? 0)
                .ThenBy(x => x.SortOrder)
                .Select(x => new OptionValueDto
            {
                OptionId = x.ProductOptionID,   // s15n: trước đây không gán → luôn 0
                OptionValueID = x.Id,
                OptionName = productOptions
            .FirstOrDefault(u => u.Id == x.ProductOptionID)
            ?.OptionName,
                OptionValueName = x.Value,
            }).ToList(),
            Specifications = await _specifications.GetByProductVariantIdAsync(variant.Id)
        };

    }

    public async Task<GetProductVariantResponseDto> UpdateAsync(
      int id,
      UpdateProductVariantDto dto)
    {
        // 1. Get variant
        var variant = await _productVariantRepository
            .GetByIdWithValuesAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        //ktra xem có sản phẩm nào khác đã dùng sku này ko
        var SkuExist = await _productVariantRepository.ExistsSkuAsync(id, dto.SKU);
        if (SkuExist) throw new BadRequestException("SKU đã được sản phẩm khác dùng.");
        // Barcode: null = giữ, "" = xóa, khác = đổi
        var barcode = dto.Barcode == null ? variant.Barcode : BarcodeRules.NormalizeForStorage(dto.Barcode);
        await _barcodes.EnsureCodesFreeAsync(id, dto.SKU, barcode);
        // 3. OptionValue có thật, thuộc product, tổ hợp hợp lệ (trừ chính variant này)
        var OptionValues = await LoadProductOptionValuesAsync(variant.ProductID, dto.OptionValueIDs);
        await EnsureValidCombinationAsync(variant.ProductID, variant.Id, OptionValues);
        // 6. Update thông tin
        variant.SKU = dto.SKU;
        variant.Barcode = barcode;
        variant.Price = dto.Price;
        // SoldQuantity không sửa tay: InventoryService đếm khi xuất kho bán / hàng trả nhập lại kho

       
        // 8. Thêm ProductVariantValue mới
        variant.ProductVariantValues.Clear();
        variant.ProductVariantValues = OptionValues.Select(
            x=> new ProductVariantValue
            {
                OptionValueID = x.Id
            }
        ).ToList();

        // 9. Save: variant đang được track → chỉ ghi cột đã đổi (Update() ghi mọi cột, kể cả SoldQuantity cũ
        //    đọc lúc đầu request → ghi đè lượt bán vừa cộng)
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<GetProductVariantResponseDto>(variant);
    }

    // Ngừng bán / mở bán lại 1 variant (s15; trước không có cách nào tắt variant ngoài xóa).
    // Ngừng bán: không thêm giỏ / checkout / đặt được (ProductAvailability); đơn đã đặt không bị ảnh hưởng.
    public async Task SetActiveAsync(int id, bool isActive)
    {
        var variant = await _productVariantRepository.GetByIdAsync(id)
            ?? throw new NotFoundException("Không tìm thấy ProductVariant.");

        variant.IsActive = isActive;
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        // Nạp kèm ProductVariantValue (ClientCascade: chỉ xóa kèm khi được track; trước s15d mọi variant đều 409)
        var variant = await _productVariantRepository
            .GetByIdWithValuesAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        // Đã có order/tồn/giỏ hàng/spec đóng gói (không nạp): khóa ngoại chặn xóa cứng → 409, admin ngừng bán thay vì xóa
        _productVariantRepository.Delete(variant);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Biến thể đã có đơn hàng, tồn kho, giỏ hàng hoặc dữ liệu liên quan, không thể xóa. Hãy ngừng bán biến thể (IsActive = false) thay vì xóa.");
    }
}
