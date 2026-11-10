using Application.Addresses.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
//Get    api/userAddress
//Get    api/userAddress/{userId}                 (admin)
//Post   api/userAddress
//Post   api/userAddress/preview
//Put    api/userAddress/{addressId}
//Patch  api/userAddress/{addressId}/default
//Delete api/userAddress/{addressId}
public class UserAddressController : ControllerBase
{
    private readonly IUserAddressService _userAddressService;
    private readonly IAddressGeoCodingService _addressGeoCodingService;

    public UserAddressController(
        IUserAddressService userAddressService,
        IAddressGeoCodingService addressGeoCodingService)
    {
        _userAddressService = userAddressService;
        _addressGeoCodingService = addressGeoCodingService;
    }

    [Authorize(Roles = "Customer")]
    [HttpGet]
    [ProducesResponseType<List<UserAddressResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyAddressesAsync()
    {
        var userAddresses = await _userAddressService.GetMyAddresses();
        return Ok(userAddresses);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{userId:int}")]
    [ProducesResponseType<List<UserAddressResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserAddressesByUserIdAsync(int userId)
    {
        var userAddresses = await _userAddressService.GetUserAddressesByUserIdAsync(userId);
        return Ok(userAddresses);
    }

    [Authorize(Roles = "Customer")]
    [HttpPatch("{addressId:int}/default")]
    [ProducesResponseType<string>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ToggleUserAddressDefaultAsync(int addressId)
    {
        await _userAddressService.ToggleUserAddressDefaultAsync(addressId);
        return Ok("set default thành công.");
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("{addressId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteUserAddressAsync(int addressId)
    {
        await _userAddressService.DeleteUserAddressByIdAsync(addressId);
        return NoContent();
    }

    [Authorize(Roles = "Customer")]
    [HttpPost("preview")]
    [ProducesResponseType<AddressGeocodingPreviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(
        [FromBody] PreviewAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _addressGeoCodingService.PreviewAsync(
            dto,
            cancellationToken));
    }

    [Authorize(Roles = "Customer")]
    [HttpPost]
    [ProducesResponseType<UserAddressResponseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _userAddressService.CreateAsync(
            dto,
            cancellationToken));
    }

    [Authorize(Roles = "Customer")]
    [HttpPut("{addressId:int}")]
    [ProducesResponseType<bool>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        int addressId,
        [FromBody] UpdateUserAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _userAddressService.UpdateAsync(
            addressId,
            dto,
            cancellationToken));
    }
}
