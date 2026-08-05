//HTTP 404: không tìm thấy dữ liệu
public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message)
    {
        
    }
}