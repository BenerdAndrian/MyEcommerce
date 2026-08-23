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
    [HttpPost]
    public async Task<IActionResult> AddUserAddressAsync(CreateUserAddressDto dto)
    {
        System.Console.WriteLine("ohlafe");
        var userAddresses = await _userAddressService.AddUserAddressAsync(dto);
        System.Console.WriteLine("saoke");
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


   
}