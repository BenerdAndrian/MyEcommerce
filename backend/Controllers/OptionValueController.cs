using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class OptionValueController : ControllerBase
{
    private readonly IOptionValueService _service;

    public OptionValueController(IOptionValueService service)
    {
        _service = service;
    }

    [HttpPost("product-options/{productOptionId}/values")]
    public async Task<IActionResult> Create(
        int productOptionId,
        CreateOptionValueDto dto)
    {
        var result = await _service.CreateAsync(
            productOptionId,
            dto);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.OptionValueID },
            result);
    }

    [HttpGet("product-options/{productOptionId}/values")]
    public async Task<IActionResult> GetByProductOptionId(
        int productOptionId)
    {
        var result = await _service
            .GetByProductOptionIdAsync(productOptionId);

        return Ok(result);
    }

    [HttpGet("option-values/{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var result = await _service.GetByIdAsync(id);

        return Ok(result);
    }

    [HttpPut("option-values/{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateOptionValueDto dto)
    {
        var result = await _service.UpdateAsync(id, dto);

        return Ok(result);
    }

    [HttpDelete("option-values/{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id);

        return NoContent();
    }
}