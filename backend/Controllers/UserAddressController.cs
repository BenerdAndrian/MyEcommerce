using System.Security.Claims;
using es;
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

    public UserAddressController(IUserAddressService userAddressService)
    {
        _userAddressService = userAddressService;
    }

    [HttpGet]
    public async Task<IActionResult> GetUserAddressesAsync()
    {
        var userAddresses = await _userAddressService.GetUserAddresses();
        return Ok(userAddresses);
    }

    [HttpPost]
    public async Task<IActionResult> AddUserAddressAsync(CreateUserAddressDto dto)
    {
        var userAddresses = await _userAddressService.AddUserAddressAsync(dto);
        return Ok(userAddresses);
    }

    [HttpPatch("addressId/default")]
    public async Task<IActionResult> ToggleUserAddressDefaultAsync(int addressId)
    {
        await _userAddressService.ToggleUserAddressDefaultAsync(addressId);
        return Ok("set default thành công.");
    }

    
    [HttpPut("addressId")]

    public async Task<IActionResult> UpdateUserAddressByIdAsync(int addressId,UpdateUserAddressDto dto)
    {
        await _userAddressService.UpdateUserAddressByIdAsync(addressId,dto);
        return Ok("Cập nhật user address thành công.");
    }

    
    [HttpDelete("addressId")]

    public async Task<IActionResult> UpdateUserById(int addressId)
    {
        await _userAddressService.DeleteUserAddressByIdAsync(addressId);
        return NoContent();
    }


   
}