using AutoMapper;
using es;

public class WarehouseService : IWarehouseService
{
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public WarehouseService(
        IWarehouseRepository warehouseRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _warehouseRepository = warehouseRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<List<WarehouseResponseDto>> GetAllAsync()
    {
        var warehouses =
            await _warehouseRepository.GetAllAsync();

        return _mapper.Map<List<WarehouseResponseDto>>(
            warehouses);
    }

    public async Task<WarehouseResponseDto> GetByIdAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetByIDAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

    public async Task<WarehouseResponseDto> CreateAsync(
        CreateWarehouseDto dto)
    {
        var warehouse =
            _mapper.Map<Warehouse>(dto);

        await _warehouseRepository.AddAsync(warehouse);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

    public async Task<WarehouseResponseDto> UpdateAsync(
        int id,
        UpdateWarehouseDto dto)
    {
        var warehouse =
            await _warehouseRepository.GetByIDAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        _mapper.Map(dto, warehouse);

        await _warehouseRepository.UpdateAsync(
            warehouse);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<WarehouseResponseDto>(
            warehouse);
    }

    public async Task DeleteAsync(int id)
    {
        var warehouse =
            await _warehouseRepository.GetByIDAsync(id);

        if (warehouse == null)
            throw new NotFoundException(
                "Không tìm thấy Warehouse.");

        await _warehouseRepository.DeleteByIdAsync(id);

        await _unitOfWork.SaveChangesAsync();
    }
}