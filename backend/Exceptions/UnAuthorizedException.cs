//HTTP 401: dùng khi xác thực thất bại

public class UnauthorizedException : Exception
{
    public UnauthorizedException(string message) : base(message)
    {
        
    }
}