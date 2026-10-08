using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api")]
public class OptionValueController : ControllerBase
{
    private readonly IOptionValueService _OptionValueService;

    public OptionValueController(IOptionValueService service)
    {
        _OptionValueService = service;
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPost("product-options/{productOptionId}/values")]
    public async Task<IActionResult> Create(
        int productOptionId,
        CreateOptionValueDto dto)
    {
        var result = await _OptionValueService.CreateAsync(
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
        var result = await _OptionValueService
            .GetByProductOptionIdAsync(productOptionId);

        return Ok(result);
    }

    [HttpGet("option-values/{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var result = await _OptionValueService.GetByIdAsync(id);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpPut("option-values/{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateOptionValueDto dto)
    {
        var result = await _OptionValueService.UpdateAsync(id, dto);

        return Ok(result);
    }
    
    [Authorize(Roles = "Admin")]
    [HttpDelete("option-values/{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _OptionValueService.DeleteAsync(id);

        return NoContent();
    }
}