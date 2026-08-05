//HTTP 403: đã đăng nhập rồi nhưng ko có quyền

public class ForbiddenException : Exception
{
    public ForbiddenException(string message) : base(message)
    {
        
    }
}