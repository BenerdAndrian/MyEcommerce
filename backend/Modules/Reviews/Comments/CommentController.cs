using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace es.Controllers
{
    [ApiController]
    [Route("api/comments")]
    public class CommentController : ControllerBase
    {
        private readonly ICommentService _commentService;

        public CommentController(ICommentService commentService)
        {
            _commentService = commentService;
        }

        // GET /api/comments
        [Authorize(Roles = "Admin")]
        [HttpGet]
        [ProducesResponseType(typeof(List<CommentResponseDto>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAllComments()
        {
            var comments = await _commentService.GetAllComments();

            return Ok(comments);
        }

        // GET /api/comments/{id}
        [HttpGet("{id}")]
        [ProducesResponseType(typeof(CommentDetailsResponseDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCommentById(int id)
        {
            var comment = await _commentService.GetCommentById(id);

            return Ok(comment);
        }

        // GET /api/products/{productId}/comments
        [HttpGet("/api/products/{productId}/comments")]
        [ProducesResponseType<IEnumerable<CommentResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCommentsByProductId(int productId)
        {
            var comments =
                await _commentService.GetCommentsByProductId(productId);

            return Ok(comments);
        }

        // GET /api/users/{userId}/comments
        [HttpGet("/api/users/{userId}/comments")]
        [ProducesResponseType<IEnumerable<CommentResponseDto>>(StatusCodes.Status200OK)]
        public async Task<IActionResult> GetCommentsByUserId(int userId)
        {
            var comments =
                await _commentService.GetCommentsByUserId(userId);

            return Ok(comments);
        }

        // POST /api/products/{productId}/comments: khách đã mua (đơn Completed chứa sản phẩm) hoặc Admin (với tư cách shop),
        // kèm ảnh tuỳ chọn
        [Authorize(Roles = "Customer,Admin")]
        [HttpPost("/api/products/{productId}/comments")]
        [ProducesResponseType<UploadImagesResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> CreateComment(
            int productId,
            CreateCommentDto dto)
        {
            
            return Ok(await _commentService.CreateComment(productId, dto));
        }

        // POST /api/comments/{id}/replies (multipart Content + Images[] tùy chọn): trả lời 1 cấp bình luận gốc.
        // Khách đã mua sản phẩm hoặc Admin (shop); tác giả bình luận gốc nhận thông báo.
        [Authorize(Roles = "Customer,Admin")]
        [HttpPost("{id:int}/replies")]
        [ProducesResponseType<UploadImagesResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> ReplyToComment(int id, [FromForm] CreateCommentDto dto)
        {
            return Ok(await _commentService.ReplyToComment(id, dto));
        }

        // PATCH /api/comments/{id}: sửa nội dung comment
        // Tác giả (khách hoặc shop/Admin) — kiểm tra chủ sở hữu trong service
        [Authorize(Roles = "Customer,Admin")]
        [HttpPatch("{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> UpdateComment(
            int id,
            UpdateCommentDto dto)
        {
                await _commentService.UpdateComment(id, dto);

            return Ok();
        }

         // POST /api/comments/{id}: Thêm Ảnh vô comment có sẵn
        // Tác giả (khách hoặc shop/Admin) — kiểm tra chủ sở hữu trong service
        [Authorize(Roles = "Customer,Admin")]
        [HttpPost("Images/{id}")]
        [ProducesResponseType<UploadImagesResponseDto>(StatusCodes.Status200OK)]
        public async Task<IActionResult> addCommentImages(int id,
            AddCommentImagesDto dto)
        {
            return Ok(await _commentService.AddCommentImages(id,dto));
        }
        
          // POST /api/comments/{id}: Thêm Ảnh vô comment có sẵn
        // Tác giả (khách hoặc shop/Admin) — kiểm tra chủ sở hữu trong service
        [Authorize(Roles = "Customer,Admin")]
        [HttpDelete("Images/{CommentImageId}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> DeleteCommentImages(
            int CommentImageId)
        {
                await _commentService.DeleteCommentImages(CommentImageId);

            return Ok();
        }

        // DELETE /api/comments/{id}
        [Authorize]
        [HttpDelete("{id}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeleteComment(int id)
        {
            await _commentService.DeleteComment(id);

            return NoContent();
        }
        

        // PATCH /api/comments/{id}/activate
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/activate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> ActivateComment(int id)
        {
            await _commentService.ActivateComment(id);

            return NoContent();
        }

        // PATCH /api/comments/{id}/deactivate
        [Authorize(Roles = "Admin")]
        [HttpPatch("{id}/deactivate")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> DeactivateComment(int id)
        {
            await _commentService.DeactivateComment(id);

            return NoContent();
        }

        // POST /api/comments/{id}/like
        [Authorize]
        [HttpPost("{id}/like")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> LikeComment(int id)
        {
            await _commentService.LikeComment(id);

            return NoContent();
        }

        // DELETE /api/comments/{id}/like
        [Authorize]
        [HttpDelete("{id}/like")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> UnlikeComment(int id)
        {
            await _commentService.UnlikeComment(id);

            return NoContent();
        }
    }
}
