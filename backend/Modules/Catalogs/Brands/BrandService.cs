using AutoMapper;
using Microsoft.EntityFrameworkCore;

public class BrandService : IBrandService
{
    private readonly IBrandRepository _brandRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public BrandService(
        IBrandRepository brandRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _brandRepository = brandRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<PagedResult<BrandResponseDto>>
        GetAllBrands(QueryBrandDto dto)
    {
        var brands = await _brandRepository.GetAllBrands(dto);
        return _mapper.Map<PagedResult<BrandResponseDto>>(brands);
    }

    public async Task<BrandResponseDto>
        GetBrandByIdAsync(int id)
    {
        var brand =
            await _brandRepository.GetByIdAsync(id, x=>x.Include(x=>x.Products));

        if (brand == null)
            throw new NotFoundException("Không tìm thấy thương hiệu.");

        var brandResponse= _mapper.Map<BrandResponseDto>(brand);
        brandResponse.ProductCount = brand.Products.Count();
        return brandResponse;
    }

    public async Task<BrandResponseDto>
        CreateBrandAsync(CreateBrandDto dto)
    {
        var exists =
            await _brandRepository.BrandNameExistsAsync(
                dto.Name);

        if (exists)
            throw new ConflictException(
                "Tên thương hiệu đã tồn tại.");

        var brand = _mapper.Map<Brand>(dto);
        brand.CreatedAt = DateTime.UtcNow;

        await _brandRepository.AddAsync(brand);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<BrandResponseDto>(brand);
    }

    public async Task<BrandResponseDto>
        UpdateBrandAsync(
            int id,
            UpdateBrandDto dto)
    {
        var brand =
            await _brandRepository.GetByIdAsync(id);

        if (brand == null)
            throw new NotFoundException("Không tìm thấy thương hiệu.");

        var exists =
            await _brandRepository.BrandNameExistsAsync(
                dto.Name,
                id);

        if (exists)
            throw new ConflictException(
                "Tên thương hiệu đã tồn tại.");

        _mapper.Map(dto, brand);

        brand.UpdatedAt = DateTime.UtcNow;

        await _brandRepository.UpdateAsync(brand);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<BrandResponseDto>(brand);
    }

    public async Task DeleteBrandAsync(int id)
    {
        var brand =
            await _brandRepository.GetByIdAsync(id);

        if (brand == null)
            throw new NotFoundException("Không tìm thấy thương hiệu.");

        _brandRepository.Delete(brand);

        await DbConstraintErrors.SaveDeletionAsync(_unitOfWork, "Thương hiệu đang có sản phẩm, không thể xóa.");
    }
}