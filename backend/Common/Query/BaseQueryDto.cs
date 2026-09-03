public class BaseQueryDto
{
    public string? Search { get; set; }

    public string? SortBy { get; set; }

    public bool Descending { get; set; }

    public int CurrentPage { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}