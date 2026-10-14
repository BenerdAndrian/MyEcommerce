using AutoMapper;

public class ParcelService : IParcelService
{
    private readonly IParcelRepository _parcelRepository;
    private readonly IOrderWarehouseShipmentRepository _shipmentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public ParcelService(
        IParcelRepository parcelRepository,
        IOrderWarehouseShipmentRepository shipmentRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _parcelRepository = parcelRepository;
        _shipmentRepository = shipmentRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    public async Task<ParcelResponseDto> CreateAsync(
        int shipmentId,
        CreateParcelDto dto)
    {
        var shipment =
            await _shipmentRepository
                .GetByIdAsync(shipmentId);

        if (shipment == null)
            throw new NotFoundException(
                "Không tìm thấy shipment.");

        var parcel =
            _mapper.Map<Parcel>(dto);

        parcel.OrderWarehouseShipmentId = shipmentId;

        await _parcelRepository.AddAsync(parcel);

        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<ParcelResponseDto>(
            parcel);
    }

    public async Task<List<ParcelResponseDto>>
        GetByShipmentIdAsync(int shipmentId)
    {
        var shipment =
            await _shipmentRepository
                .GetByIdAsync(shipmentId);

        if (shipment == null)
            throw new NotFoundException(
                "Không tìm thấy shipment.");

        var parcels =
            await _parcelRepository
                .GetByShipmentIdAsync(shipmentId);

        return _mapper.Map<List<ParcelResponseDto>>(
            parcels);
    }

    public async Task<ParcelResponseDto> GetByIdAsync(
        int shipmentId,
        int parcelId)
    {
        var parcel =
            await _parcelRepository
                .GetByIdWithShipmentAsync(
                    shipmentId,
                    parcelId);

        if (parcel == null)
            throw new NotFoundException(
                "Không tìm thấy parcel.");

        return _mapper.Map<ParcelResponseDto>(
            parcel);
    }
}

