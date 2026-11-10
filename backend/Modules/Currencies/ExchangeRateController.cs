using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/admin/exchange-rates")]
[Authorize(Roles = "Admin")]
public class ExchangeRateController : ControllerBase
{
    private readonly IExchangeRateService _exchangeRateService;

    public ExchangeRateController(IExchangeRateService exchangeRateService)
    {
        _exchangeRateService = exchangeRateService;
    }

    [HttpGet]
    [ProducesResponseType<List<ExchangeRateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        [FromQuery] string? fromCurrency,
        [FromQuery] string? toCurrency,
        [FromQuery] int take = 50,
        CancellationToken cancellationToken = default)
    {
        return Ok(await _exchangeRateService.GetHistoryAsync(
            fromCurrency,
            toCurrency,
            take,
            cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType<ExchangeRateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        [FromBody] CreateExchangeRateDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _exchangeRateService.CreateAsync(dto, cancellationToken));
    }
}
