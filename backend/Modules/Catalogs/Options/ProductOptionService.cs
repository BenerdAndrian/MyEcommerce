public class ProductOptionService : IProductOptionService
{
    private readonly IProductOptionRepository _productOptionRepository;
    private readonly IProductRepository _productRepository;

    private readonly IUnitOfWork _unitOfWork;


    public ProductOptionService(IProductOptionRepository productOptionRepository, IProductRepository productRepository,IUnitOfWork unitOfWork)
    {
        _productOptionRepository = productOptionRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<List<ProductOptionResponseDto>> GetProductOptions(int productID)
    {
        // check if productID is real
        System.Console.WriteLine("take");
        var product = await _productRepository.GetByIdAsync(productID);
        System.Console.WriteLine("hand");
        if (product == null) throw new NotFoundException("Không tìm thấy product.");
        //take product options
        System.Console.WriteLine($"hào: " + product.ProductName);
        var productOptions = await _productOptionRepository.GetByProductIdAsync(productID);
        //trả kq
        return productOptions.Select(opt => new ProductOptionResponseDto
        {
            ProductOptionID = opt.ProductOptionID,
            ProductID = opt.ProductID,
            Name = opt.OptionName
        }).ToList();
    }
    public async Task<ProductOptionResponseDto> CreateProductOption(int productID,CreateProductOptionDto dto)
    {
        // check if productID is real
        var product = await _productRepository.GetByIDAsync(productID);
        if (product == null) throw new NotFoundException("Không tìm thấy product.");
        //check if the option is existed
        var isOptionExisted = await _productOptionRepository.ExistsAsync(product.ProductID,dto.Name);
        if(isOptionExisted) throw new BadRequestException("Option này đã có rồi.");
        //mapping
        var newOpt = new ProductOptions
        {
            ProductID = productID,
            OptionName = dto.Name
        };
        //Tạo productOption
        await _productOptionRepository.AddAsync(newOpt);
        //savechange
        await _unitOfWork.SaveChangesAsync();
        //trả kq
        return new ProductOptionResponseDto
        {
            ProductOptionID = newOpt.ProductOptionID,
            ProductID = productID,
            Name = dto.Name
        };
    }
    
    public async Task DeleteProductOption(int productOptionID)
    {
         var product = await _productOptionRepository.GetByIdAsync(productOptionID);
        if (product == null) throw new NotFoundException("Không tìm thấy productOption nay.");
        await _productOptionRepository.DeleteByIdAsync(productOptionID);
        await _unitOfWork.SaveChangesAsync();
    }

    public async Task<ProductOptionResponseDto> UpdateProductOption(int productOptionID, UpdateProductOptionDto dto)
    {
       var productOpt = await _productOptionRepository.GetByIdAsync(productOptionID);
       if(productOpt == null) throw new NotFoundException("Không tìm thấy productOption này.");
        var isOptionExisted = await _productOptionRepository.ExistsAsync(productOpt.ProductID,dto.Name);
        if(isOptionExisted) throw new BadRequestException($"sản phẩm đã có option với tên {dto.Name} rồi.");
        productOpt.OptionName = dto.Name;
        System.Console.WriteLine("trước update");
        System.Console.WriteLine("Sau update");
        await _unitOfWork.SaveChangesAsync();
        return new ProductOptionResponseDto
        {
            ProductOptionID = productOptionID,
            ProductID = productOpt.ProductID,
            Name = dto.Name
        };
    }
}