//HTTP 400: dùng khi người dùng gửi dữ liệu ko hợp lệ

public class BadRequestException : Exception
{
    public BadRequestException(string message) : base(message)
    {
     
    }
}