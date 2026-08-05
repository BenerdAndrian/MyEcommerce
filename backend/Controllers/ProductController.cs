using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/[controller]")]
public class ProductController : ControllerBase
{
    //get /api/product
    //get /api/product/id
    //post /api/product
    //put /api/product/id
    //delete /api/product/id

    private readonly IProductService _ProductService;
    public ProductController(IProductService productService)
    {
        _ProductService = productService;
    }


    [HttpGet]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _ProductService.GetAllProducts();
        return Ok(products);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetProductById(int id)
    {
        var product = await _ProductService.GetProductById(id);
        return Ok(product);
    }
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<IActionResult> CreateNewProduct(CreateProductDto createProductDto)
    {
        var newProduct = await _ProductService.CreateProduct(createProductDto);

        return CreatedAtAction(           
            nameof(GetProductById),
            new { id = newProduct.ProductID },
            newProduct);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateProduct(int id, UpdateProductDto updateProductDto)
    {
        var category = await _ProductService.UpdateProduct(id, updateProductDto);
        return Ok(category);
    }
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProductById(int id)
    {
        await _ProductService.DeleteProductById(id);
        return NoContent();
    }
}