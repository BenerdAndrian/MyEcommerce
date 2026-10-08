using System.Security.Claims;
using Application.Addresses.DTOs;
using es;
using Infrastructure.Geocoding.Preview;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
//Get api/userAddress
//Post api/userAddress
//patch api/userAddress/AddressId/default
//put api/userAddress/AddressId
//delete api/userAddress/AddressId
public class UserAddressController : ControllerBase
{
    private readonly IUserAddressService _userAddressService;
    private readonly IAddressGeoCodingService _addressGeoCodingService;
    public UserAddressController(IUserAddressService userAddressService)
    {
        _userAddressService = userAddressService;
    }

    [Authorize(Roles = "Customer")]
    [HttpGet]
    public async Task<IActionResult> GetMyAddressesAsync()
    {
        var userAddresses = await _userAddressService.GetMyAddresses();
        return Ok(userAddresses);
    }

    [Authorize(Roles = "Admin")]
    [HttpGet("{userId}")]
    public async Task<IActionResult> GetUserAddressesByUserIdAsync(int userId)
    {
        var userAddresses = await _userAddressService.GetUserAddressesByUserIdAsync(userId);
        return Ok(userAddresses);
    }

    [Authorize(Roles = "Customer")]
    [HttpPatch("addressId/default")]
    public async Task<IActionResult> ToggleUserAddressDefaultAsync(int addressId)
    {
        await _userAddressService.ToggleUserAddressDefaultAsync(addressId);
        return Ok("set default thành công.");
    }

    [Authorize(Roles = "Customer")]
    [HttpPut("addressId")]

    public async Task<IActionResult> UpdateUserAddressByIdAsync(int addressId,UpdateUserAddressDto dto)
    {
        await _userAddressService.UpdateUserAddressByIdAsync(addressId,dto);
        return Ok("Cập nhật user address thành công.");
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("addressId")]

    public async Task<IActionResult> UpdateUserById(int addressId)
    {
        await _userAddressService.DeleteUserAddressByIdAsync(addressId);
        return NoContent();
    }
    
     [HttpPost("preview")]
    public async Task<IActionResult> Preview(
        [FromBody] PreviewAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _addressGeoCodingService.PreviewAsync(
            dto,
            cancellationToken));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _userAddressService.CreateAsync(
            dto,
            cancellationToken));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateUserAddressDto dto,
        CancellationToken cancellationToken)
    {
        return Ok(await _userAddressService.UpdateAsync(
            id,
            dto,
            cancellationToken));
    }

   
}