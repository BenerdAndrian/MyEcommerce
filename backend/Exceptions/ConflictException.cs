//HTTP 409 : dữ liệu bị trùng

public class ConflictException : Exception
{
    public ConflictException(string message) : base(message)
    {
        
    }
}