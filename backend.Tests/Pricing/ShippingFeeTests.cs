using backend.Tests.Fakes;
using es;
using Microsoft.Extensions.Logging.Abstractions;
using static backend.Tests.Pricing.ShipmentFeeAllocationTests;

namespace backend.Tests.Pricing;

public class ShippingFeeTests
{
    private static BestWarehouseAllocation Allocation(
        ShippingOptimizationType type,
        params FulfillmentParcel[] shipments)
    {
        return new BestWarehouseAllocation
        {
            OptimizeType = type,
            FulfillmentShipments =
                shipments
                    .GroupBy(x => x.Warehouse.WarehouseID)
                    .Select(x => new FulfillmentShipments { FulfillmentParcels = x.ToList() })
                    .ToList()
        };
    }

    [Fact]
    public async Task Items_sharing_a_shipment_are_not_each_charged_the_full_rate()
    {
        // Warehouse 1 ships variants 10 and 20 together (30 000), warehouse 2 ships the rest of 20 (20 000)
        var shipmentA = Shipment(1, 30_000m, "VND", (10, 1, 1000m), (20, 1, 1000m));
        var shipmentB = Shipment(2, 20_000m, "VND", (20, 1, 1000m));

        var service = new ShippingMethodAvailabilityService(new FakeShipmentMethodRepository());

        var options = await service.GetItemShippingOptionsAsync(
            [Allocation(ShippingOptimizationType.Economical, shipmentA, shipmentB)]);

        var fee10 = options.Single(x => x.ProductVariantId == 10).ShippingMethods.Single().TotalShippingFee;
        var fee20 = options.Single(x => x.ProductVariantId == 20).ShippingMethods.Single().TotalShippingFee;

        Assert.Equal(15_000m, fee10);
        Assert.Equal(35_000m, fee20);
        // The order pays each shipment exactly once
        Assert.Equal(50_000m, fee10 + fee20);
    }

    [Fact]
    public async Task Single_item_single_shipment_keeps_full_rate()
    {
        var shipment = Shipment(1, 25_000m, "VND", (10, 3, 200m));
        var service = new ShippingMethodAvailabilityService(new FakeShipmentMethodRepository());

        var options = await service.GetItemShippingOptionsAsync(
            [Allocation(ShippingOptimizationType.Economical, shipment)]);

        var method = options.Single().ShippingMethods.Single();
        Assert.Equal(25_000m, method.TotalShippingFee);
        Assert.Equal("VND", method.Currency);
        Assert.Equal(ShippingMethodType.Economy, method.Method);
    }

    [Fact]
    public async Task Each_method_is_allocated_from_its_own_allocation()
    {
        var economy = Shipment(1, 30_000m, "VND", (10, 1, 100m), (20, 1, 200m));
        var fastest = Shipment(
            1,
            [Rate(ShippingMethodType.Fastest, 61_000m, "VND", deliveryDays: 1)],
            (10, 1, 100m), (20, 1, 200m));

        var service = new ShippingMethodAvailabilityService(new FakeShipmentMethodRepository());

        var options = await service.GetItemShippingOptionsAsync(
        [
            Allocation(ShippingOptimizationType.Economical, economy),
            Allocation(ShippingOptimizationType.Fastest, fastest)
        ]);

        var item10 = options.Single(x => x.ProductVariantId == 10).ShippingMethods;
        var item20 = options.Single(x => x.ProductVariantId == 20).ShippingMethods;

        Assert.Equal(10_000m, item10.Single(x => x.Method == ShippingMethodType.Economy).TotalShippingFee);
        Assert.Equal(20_000m, item20.Single(x => x.Method == ShippingMethodType.Economy).TotalShippingFee);
        // 61 000 * 1/3 = 20 333.33 -> largest remainder keeps the sum exact
        var fastest10 = item10.Single(x => x.Method == ShippingMethodType.Fastest).TotalShippingFee;
        var fastest20 = item20.Single(x => x.Method == ShippingMethodType.Fastest).TotalShippingFee;
        Assert.Equal(61_000m, fastest10 + fastest20);
        Assert.Equal(20_333m, fastest10);
    }

    [Fact]
    public async Task Provider_rates_are_converted_to_order_currency_and_unconvertible_rates_dropped()
    {
        var repository = new FakeExchangeRateRepository();
        repository.Items.Add(CurrencyConverterTests.UsdToVnd(25_000m, DateTime.UtcNow.AddHours(-1)));

        var calculation = new FakeShippingCalculationService(
        [
            Rate(ShippingMethodType.NotClassiFied, 7.25m, "USD"),
            Rate(ShippingMethodType.NotClassiFied, 6.10m, "EUR"),
            Rate(ShippingMethodType.NotClassiFied, 50_000m, "VND")
        ]);

        var converter = new CurrencyConverter(
            repository,
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new StoreCurrencyOptions { BaseCurrency = "VND" }),
            Microsoft.Extensions.Options.Options.Create(new ExchangeRateOptions()));

        var service = new ShippingRateService(
            calculation,
            converter,
            new SingleProviderAvailability(),
            null!,
            NullLogger<ShippingRateService>.Instance);

        var shipment = Shipment(1, 0m, "VND", (10, 1, 100m));
        var groups = new List<List<FulfillmentShipments>>
        {
            new() { new FulfillmentShipments { FulfillmentParcels = [shipment] } }
        };

        var address = new UserAddress
        {
            AddressDetail = "1 Street",
            Country = new Countries { CountryName = "Vietnam", CountryCode = "VN" }
        };

        await service.GetShippingRatesAsync(groups, address);

        var rates = shipment.ShippingReponse.Rates;
        Assert.Equal(2, rates.Count);
        Assert.All(rates, x => Assert.Equal("VND", x.Currency));

        var usd = rates.Single(x => x.OriginalCurrency == "USD");
        Assert.Equal(181_250m, usd.Rate);
        Assert.Equal(7.25m, usd.OriginalRate);
        Assert.Equal(25_000m, usd.ExchangeRate);
        Assert.Equal(1, usd.ExchangeRateId);

        var vnd = rates.Single(x => x.OriginalCurrency == "VND");
        Assert.Equal(50_000m, vnd.Rate);
        Assert.Equal(1m, vnd.ExchangeRate);
    }

    // s15: provider từ chối địa chỉ và không còn rate nào → khách thấy lỗi địa chỉ, không phải "không có phương thức vận chuyển";
    // lỗi carrier khác (mơ hồ) vẫn chỉ cho rate rỗng như trước (fail closed ở checkout)
    [Fact]
    public async Task Address_rejection_without_any_rate_tells_the_customer_to_fix_the_address()
    {
        var address = new UserAddress
        {
            AddressDetail = "8 Hàng Bài",
            Country = new Countries { CountryName = "Vietnam", CountryCode = "VN" }
        };

        var converter = new CurrencyConverter(
            new FakeExchangeRateRepository(),
            TimeProvider.System,
            Microsoft.Extensions.Options.Options.Create(new StoreCurrencyOptions { BaseCurrency = "VND" }),
            Microsoft.Extensions.Options.Options.Create(new ExchangeRateOptions()));

        ShippingRateService Service(Exception error) => new(
            new ThrowingShippingCalculationService(error),
            converter,
            new SingleProviderAvailability(),
            null!,
            NullLogger<ShippingRateService>.Instance);

        List<List<FulfillmentShipments>> Groups(out FulfillmentParcel parcel)
        {
            parcel = Shipment(1, 0m, "VND", (10, 1, 100m));
            return [[new FulfillmentShipments { FulfillmentParcels = [parcel] }]];
        }

        var rejected = await Assert.ThrowsAsync<BadRequestException>(() =>
            Service(new ShippingAddressRejectedException("GHN", "TO_ADDRESS_CONFLICT")).GetShippingRatesAsync(Groups(out _), address));
        Assert.Equal(ShippingAddressRejectedException.CustomerMessage, rejected.Message);

        await Service(new HttpRequestException("GHN lỗi (503).")).GetShippingRatesAsync(Groups(out var parcel), address);
        Assert.Empty(parcel.ShippingReponse.Rates);
        Assert.False(parcel.ShippingReponse.AddressRejected);
    }

    [Fact]
    public void Classified_copy_keeps_conversion_audit_fields()
    {
        var rate = Rate(ShippingMethodType.NotClassiFied, 100m, "VND");
        rate.OriginalRate = 4m;
        rate.OriginalCurrency = "USD";
        rate.ExchangeRate = 25m;
        rate.ExchangeRateId = 9;

        var calculation = new ShippingCalculationService(null!);
        var economy = calculation.OptimizeEconomicalShipping([rate])!;

        Assert.Equal(ShippingMethodType.Economy, economy.Method);
        Assert.Equal(4m, economy.OriginalRate);
        Assert.Equal("USD", economy.OriginalCurrency);
        Assert.Equal(9, economy.ExchangeRateId);
        // The original rate stays unclassified
        Assert.Equal(ShippingMethodType.NotClassiFied, rate.Method);
    }

    // Kho 1 bật đúng 1 provider giả (rate do FakeShippingCalculationService trả)
    private sealed class SingleProviderAvailability : IShippingProviderAvailability
    {
        public Task<List<RouteProvider>> GetProvidersForRouteAsync(int warehouseId, string? fromCountryCode, string? toCountryCode)
            => Task.FromResult(new List<RouteProvider> { new(new FakeShippingProvider(), null) });

        public Task<RouteProvider> GetProviderForWarehouseAsync(int warehouseId, string providerCode)
            => Task.FromResult(new RouteProvider(new FakeShippingProvider(), null));
    }

    private sealed class ThrowingShippingCalculationService(Exception error) : IShippingCalculationService
    {
        public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request, string shippingCode) => Task.FromException<ShippingRateResponse>(error);

        public ShippingRateResultClassified? FindSuperFastShipping(List<ShippingRateResultClassified> rates, UserAddress userAddress, double? warehouseLatitude, double? warehouseLongitude, ShippingMethod method) => throw new NotSupportedException();
        public List<BestWarehouseAllocation> GetBestAllocation(List<List<FulfillmentShipments>> allocations) => throw new NotSupportedException();
        public ShippingRateResultClassified? OptimizeEconomicalShipping(List<ShippingRateResultClassified> rates) => throw new NotSupportedException();
        public ShippingRateResultClassified? OptimizeSpeedShipping(List<ShippingRateResultClassified> rates) => throw new NotSupportedException();
        public decimal CalculateTotalWeight(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateTotalHeight(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateWidth(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateLength(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, string provider, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, string provider, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeShippingCalculationService : IShippingCalculationService
    {
        private readonly List<ShippingRateResultClassified> _rates;

        public FakeShippingCalculationService(List<ShippingRateResultClassified> rates)
        {
            _rates = rates;
        }

        public Task<ShippingRateResponse> GetShippingRatesAsync(CreateShippingRateDto request, string shippingCode)
            => Task.FromResult(new ShippingRateResponse { Rates = _rates.Select(x => x.CloneAs(x.Method)).ToList() });

        public ShippingRateResultClassified? FindSuperFastShipping(List<ShippingRateResultClassified> rates, UserAddress userAddress, double? warehouseLatitude, double? warehouseLongitude, ShippingMethod method) => throw new NotSupportedException();
        public List<BestWarehouseAllocation> GetBestAllocation(List<List<FulfillmentShipments>> allocations) => throw new NotSupportedException();
        public ShippingRateResultClassified? OptimizeEconomicalShipping(List<ShippingRateResultClassified> rates) => throw new NotSupportedException();
        public ShippingRateResultClassified? OptimizeSpeedShipping(List<ShippingRateResultClassified> rates) => throw new NotSupportedException();
        public decimal CalculateTotalWeight(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateTotalHeight(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateWidth(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public decimal CalculateLength(List<ParcelFullfillment> parcels) => throw new NotSupportedException();
        public Task<LabelBoughtResult> BuyLabelAsync(BuyLabelRequest request, string provider, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<LabelBoughtResult> LookupPurchasedLabelsAsync(BuyLabelRequest request, string provider, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
