using AutoMapper;

public class LocationService : ILocationService
{
    private readonly ICountriesRepository _countryRepository;
    private readonly IFirstLocationRepository _firstLocationUnitRepository;
    private readonly ISecondLocationRepository _secondLocationRepository;
    private readonly IMapper _mapper;
    public LocationService(ICountriesRepository countryRepository,
    IFirstLocationRepository firstLocationUnitRepository,
   ISecondLocationRepository secondLocationRepository,
   IMapper mapper)
    {
        _countryRepository = countryRepository;
        _firstLocationUnitRepository = firstLocationUnitRepository;
        _secondLocationRepository = secondLocationRepository;
        _mapper = mapper;
    }

    public async Task<List<CountryDto>> GetAllCountriesAsync()
    {
        var countries = await _countryRepository.GetAllAsync();
        return _mapper.Map<List<CountryDto>>(countries);
    }

    public async Task<List<FirstUnitLocationDto>> Get1stLocations(int countryId)
    {
        var firstUnitLocations = await _firstLocationUnitRepository.GetFirstLocationUnitByCountryId(countryId);
        return _mapper.Map<List<FirstUnitLocationDto>>(firstUnitLocations);
    }

    public async Task<List<SecondUnitLocationDto>> Get2ndLocations(int CountryId,int firstUnitId)
    {
        var secondUnitLocations = await _secondLocationRepository.GetSecondLocationUnitByProvinceId(CountryId,firstUnitId);
        return _mapper.Map<List<SecondUnitLocationDto>>(secondUnitLocations);
    }
}