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
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public ProductVariantService(
        IInventoryService inventoryService,
        IProductRepository productRepository,
        IStockRepository stockRepository,
        IProductVariantRepository productVariantRepository,
        IOptionValueRepository optionValueRepository,
        IProductVariantValueRepository productVariantValueRepository,
        IProductOptionRepository ProductOptionRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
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
        System.Console.WriteLine("tạo variant");
        // 1. Check Product
        var product = await _productRepository
            .GetByIDAsync(id);
        System.Console.WriteLine($"product: {product.ProductName}");
        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        // 2. Check SKU
        var skuExists = await _productVariantRepository
            .ExistsSkuAsync(id, dto.SKU);
        System.Console.WriteLine("sku check");
        if (skuExists)
            throw new BadRequestException(
                "SKU đã tồn tại.");
        System.Console.WriteLine("sku chưa tồn tại");
        // 3. Check OptionValue
        var optionValues = await _optionValueRepository.GetByIdsAsync(dto.OptionValueIDs);
        System.Console.WriteLine($"check option value count {optionValues}");
        if (optionValues.Count != dto.OptionValueIDs.Count)
            throw new NotFoundException(
                "Một hoặc nhiều OptionValue không tồn tại.");
        System.Console.WriteLine("check xong gòi");
        // 4. Check OptionValue thuộc Product
        foreach (var optionValue in optionValues)
        {
            System.Console.WriteLine("optionValue: " + optionValue.OptionValueID + optionValue.ProductOptionID);
            System.Console.WriteLine($"thử: {optionValue.ProductOptions}");
            if (optionValue.ProductOptions.ProductID != id)
            {
                System.Console.WriteLine("hả");
                throw new BadRequestException(
                    "OptionValue không thuộc Product này.");
            }
            System.Console.WriteLine("xong cffe");
        }
        System.Console.WriteLine("kiểm tra duplicated");

        // 5. Một variant không được có
        //    nhiều value thuộc cùng một option
        var duplicatedOptions = optionValues
            .GroupBy(x => x.ProductOptionID)
            .Any(x => x.Count() > 1);

        if (duplicatedOptions)
        {
            throw new BadRequestException(
                "Một Variant không thể có nhiều Value của cùng một Option.");
        }

        // 6. Tạo ProductVariant
        // var variant = new ProductVariants
        // {
        //     ProductID = productId,
        //     SKU = dto.SKU,
        //     Price = dto.Price
        // };
        var productVariants = _mapper.Map<ProductVariants>(dto);
        productVariants.ProductID = id;

        // 7. Tạo ProductVariantValue
        foreach (var optionValue in optionValues)
        {
            productVariants.ProductVariantValues.Add(
                new ProductVariantValue
                {
                    OptionValueID = optionValue.OptionValueID,
                
                });
        }
         System.Console.WriteLine("góc tối");
        // 8. Add
        await _productVariantRepository.AddAsync(productVariants);
         System.Console.WriteLine("góc tối1");
        // 9. Save
        await _unitOfWork.SaveChangesAsync();
         System.Console.WriteLine("góc tối2");
        // 10. Response
        return _mapper.Map<GetProductVariantResponseDto>(productVariants);
        
    }

    public async Task<List<GetProductVariantResponseDto>>
    GetByProductIdAsync(int productId)
    {
        var product = await _productRepository
            .GetByIDAsync(productId);

        if (product == null)
            throw new NotFoundException(
                "Không tìm thấy Product.");

        var variants = await _productVariantRepository
            .GetByProductIdAsync(productId);
        
        return variants.Select(variant =>
            new GetProductVariantResponseDto
            {
                ProductVariantID = variant.ProductVariantID,
                ProductID = variant.ProductID,
                SKU = variant.SKU,
                Price = variant.Price,

                OptionValues = variant.ProductVariantValues
                    .Select(x => x.OptionValue.OptionValueID)
                    .ToList()
            })
            .ToList();
    }

    public async Task<GetProductVariantOptionValueResponseDto>
    GetProductVariantDetailByProductId(int ProductVariantId)
    {
        var variant = await _productVariantRepository
            .GetByIDAsync(ProductVariantId);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");
        //tính tổng available quantity của mọi warehouse(sau này phát triển thêm chỉ tính quantity tổng của các warehouse gần khách hàng user, tính tổng các kho này sẽ dùng cho thống kê dashboard)
       
        var totalAvailableQuantity = await _inventoryService.GetTotalAvailableQuantityFromAllWarehousesAsync(variant.ProductVariantID);
        var product = await _productRepository.GetByIDAsync(variant.ProductID);
        if (product == null) throw new NotFoundException("productVariant thuộc về một product không có thật.");
        var a = await _productVariantValueRepository.GetByProductVariantIdAsync(variant.ProductVariantID);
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
            OptionValues = OptionValues.Select(x => new OptionValueDto
            {
                OptionValueID = x.OptionValueID,
                OptionName = productOptions
            .FirstOrDefault(u => u.ProductOptionID == x.ProductOptionID)
            ?.OptionName,
                OptionValueName = x.Value,
            }).ToList()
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
        System.Console.WriteLine($"spotlineg {SkuExist}");
        // 3. Get OptionValue
        var optionValueIds = dto.OptionValueIDs.Distinct().ToList();
        var OptionValues = await _optionValueRepository.GetByIdWithProductOptionsAsync(optionValueIds);
        if(OptionValues.Count != dto.OptionValueIDs.Count) throw new BadRequestException("Một hoặc nhiều OptionValue đang không valid.");
        if(OptionValues.Any(x=>x.ProductOptions.ProductID != variant.ProductID)) throw new BadRequestException("Một hoặc một vài OptionValue không thuộc product.");

        // 5. Check duplicate Option
        var duplicatedOptions = OptionValues
            .GroupBy(x => x.ProductOptionID)
            .Any(x => x.Count() > 1);

        if (duplicatedOptions)
        {
            throw new BadRequestException(
                "Một Variant không thể có nhiều Value của cùng một Option.");
        }
        System.Console.WriteLine("hehe");
        // 6. Update thông tin
        variant.SKU = dto.SKU;
        variant.Price = dto.Price;
        variant.SoldQuantity = dto.SoldQuantity;

       
        // 8. Thêm ProductVariantValue mới
        variant.ProductVariantValues.Clear();
        variant.ProductVariantValues = OptionValues.Select(
            x=> new ProductVariantValue
            {
                OptionValueID = x.OptionValueID
            }
        ).ToList();

        // 9. Update
        await _productVariantRepository.UpdateAsync(variant);

        // 10. Save
        await _unitOfWork.SaveChangesAsync();
        return _mapper.Map<GetProductVariantResponseDto>(variant);
    }

    public async Task DeleteAsync(int id)
    {
        var variant = await _productVariantRepository
            .GetByIdAsync(id);

        if (variant == null)
            throw new NotFoundException(
                "Không tìm thấy ProductVariant.");

        // TODO:
        // Kiểm tra variant có đang được Order sử dụng không.
        // Nếu đã có order thì KHÔNG nên xóa cứng.

        await _productVariantRepository.DeleteByIdAsync(variant.ProductVariantID);

        await _unitOfWork.SaveChangesAsync();
    }

  public async Task<List<ProductVariantChange>>
        CheckoutReconcile(
            List<ProductReconcileInput> inputs)
    {
        if (inputs is null || inputs.Count == 0)
            return [];

        var productVariantIds =
            inputs
                .Select(x => x.ProductVariantId)
                .Distinct()
                .ToList();

        var currentVariants =
            await _productVariantRepository
                .GetCheckoutReconcileDataAsync(
                    productVariantIds);

        var variantDictionary =
            currentVariants.ToDictionary(
                x => x.Id);

        var changes =
            new List<ProductVariantChange>();

        foreach (var input in inputs)
        {
            // 1. NOT FOUND
            if (!variantDictionary.TryGetValue(
                    input.ProductVariantId,
                    out var currentVariant))
            {
                changes.Add(
                    BuildNotFoundChange(input));

                continue;
            }

            // 2. UNAVAILABLE
            ReconcileAvailability(
                input,
                currentVariant,
                changes);

            // 3. PRICE
            ReconcilePrice(
                input,
                currentVariant,
                changes);

            // 4. SKU
            ReconcileSKU(
                input,
                currentVariant,
                changes);

            // 5. OPTION VALUES
            ReconcileOptionValues(
                input,
                currentVariant,
                changes);

            // 6. REQUIRED SEPARATE PARCEL
            ReconcileRequiredSeparateParcel(
                input,
                currentVariant,
                changes);
        }

        return changes;
    }

public async Task<List<CheckoutProductUpdate>>
    GetCheckoutProductUpdatesAsync(
        List<int> productVariantIds)
{
    var productVariants =
        await _productVariantRepository
            .GetAllProductVariantByIdsAsync(productVariantIds);

    return productVariants
        .Select(x => new CheckoutProductUpdate
        {
            ProductId = x.ProductID,
            ProductVariantId = x.Id,
            ProductName = x.Product.ProductName,
            SKU = x.SKU,
            UnitPrice = x.Price,
            IsRequiredSeparateParcel =
                x.IsRequiredSeparateParcel,
            OptionValues = x.ProductVariantValues
                .Select(v => new OptionValueDto
                {
                    OptionId = v.OptionValue.ProductOptions.Id,
                    OptionValueID = v.OptionValueID,
                    OptionName = v.OptionValue.ProductOptions.OptionName,
                    OptionValueName = v.OptionValue.Value
                })
                .ToList()
        })
        .ToList();
}

private ProductVariantChange
    BuildNotFoundChange(
        ProductReconcileInput input)
{
    return new ProductVariantChange
    {
        Type =
            ProductVariantChangeType.NotFound,

        ProductVariantId =
            input.ProductVariantId,

        ProductId =
            input.ProductId,

        OldValue =
            true,

        NewValue =
            false,

        Message =
            $"Product variant " +
            $"{input.ProductVariantId} " +
            $"was not found."
    };
}

private void ReconcileAvailability(
    ProductReconcileInput input,
    ProductVariant currentVariant,
    List<ProductVariantChange> changes)
{
    var isAvailable =
        currentVariant.IsActive &&
        currentVariant.Product.IsActive;

    if (isAvailable)
        return;

    changes.Add(
        new ProductVariantChange
        {
            Type =
                ProductVariantChangeType.Unavailable,

            ProductVariantId =
                input.ProductVariantId,

            ProductId =
                currentVariant.ProductId,

            OldValue = true,

            NewValue = false,

            Message =
                $"Product variant " +
                $"{input.ProductVariantId} " +
                $"is unavailable."
        });
}

private void ReconcilePrice(
    ProductReconcileInput input,
    ProductVariant currentVariant,
    List<ProductVariantChange> changes)
{
    if (input.UnitPrice ==
        currentVariant.Price)
    {
        return;
    }

    changes.Add(
        new ProductVariantChange
        {
            Type =
                ProductVariantChangeType.PriceChanged,

            ProductVariantId =
                input.ProductVariantId,

            ProductId =
                currentVariant.ProductId,

            OldValue =
                input.UnitPrice,

            NewValue =
                currentVariant.Price,

            Message =
                $"Product variant price " +
                $"changed from " +
                $"{input.UnitPrice} to " +
                $"{currentVariant.Price}."
        });
}
private void ReconcileSKU(
    ProductReconcileInput input,
    ProductVariant currentVariant,
    List<ProductVariantChange> changes)
{
    if (string.Equals(
            input.SKU,
            currentVariant.SKU,
            StringComparison.Ordinal))
    {
        return;
    }

    changes.Add(
        new ProductVariantChange
        {
            Type =
                ProductVariantChangeType.SKUChanged,

            ProductVariantId =
                input.ProductVariantId,

            ProductId =
                currentVariant.ProductId,

            OldValue =
                input.SKU,

            NewValue =
                currentVariant.SKU,

            Message =
                $"Product variant SKU " +
                $"changed from " +
                $"{input.SKU} to " +
                $"{currentVariant.SKU}."
        });
}
private void ReconcileOptionValues(
    ProductReconcileInput input,
    ProductVariant currentVariant,
    List<ProductVariantChange> changes)
{
    var oldOptionValueIds =
        input.OptionValues
            .Select(x => x.OptionValueId)
            .OrderBy(x => x)
            .ToList();

    var newOptionValueIds =
        currentVariant.OptionValues
            .Select(x => x.Id)
            .OrderBy(x => x)
            .ToList();

    if (oldOptionValueIds.SequenceEqual(
            newOptionValueIds))
    {
        return;
    }

    changes.Add(
        new ProductVariantChange
        {
            Type =
                ProductVariantChangeType
                    .OptionValuesChanged,

            ProductVariantId =
                input.ProductVariantId,

            ProductId =
                currentVariant.ProductId,

            OldValue =
                input.OptionValues,

            NewValue =
                currentVariant.OptionValues
                    .Select(x => new OptionValueSnapshot
                    {
                        OptionId =
                            x.OptionId,

                        OptionValueId =
                            x.Id,

                        OptionName =
                            x.Option.OptionName,

                        OptionValueName =
                            x.Value
                    })
                    .ToList(),

            Message =
                $"Option values of product " +
                $"variant " +
                $"{input.ProductVariantId} " +
                $"have changed."
        });
}

private void ReconcileRequiredSeparateParcel(
    ProductReconcileInput input,
    ProductVariant currentVariant,
    List<ProductVariantChange> changes)
{
    if (input.IsRequiredSeparateParcel ==
        currentVariant.IsRequiredSeparateParcel)
    {
        return;
    }

    changes.Add(
        new ProductVariantChange
        {
            Type =
                ProductVariantChangeType
                    .RequiredSeparateParcelChanged,

            ProductVariantId =
                input.ProductVariantId,

            ProductId =
                currentVariant.ProductId,

            OldValue =
                input.IsRequiredSeparateParcel,

            NewValue =
                currentVariant.IsRequiredSeparateParcel,

            Message =
                $"Required separate parcel " +
                $"setting changed from " +
                $"{input.IsRequiredSeparateParcel} " +
                $"to " +
                $"{currentVariant.IsRequiredSeparateParcel}."
        });
}
private static bool AreOptionValuesEqual(
    List<OptionValueDto> left,
    List<OptionValueDto> right)
{
    if (left.Count != right.Count)
        return false;

    for (var i = 0; i < left.Count; i++)
    {
        if (left[i].OptionId != right[i].OptionId)
            return false;

        if (left[i].OptionValueID != right[i].OptionValueID)
            return false;
    }

    return true;
}
}