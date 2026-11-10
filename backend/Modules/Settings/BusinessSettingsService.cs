using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ef;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public sealed class BusinessSettingDto
{
    public string Key { get; set; } = null!;
    public int Value { get; set; }
    public int DefaultValue { get; set; }
    public int MinValue { get; set; }
    public int MaxValue { get; set; }
    public string Unit { get; set; } = null!;
    public string Description { get; set; } = null!;
    // false = chưa từng đổi, đang dùng mặc định
    public bool IsOverridden { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public int? UpdatedByUserId { get; set; }
}

// Một dòng lịch sử thay đổi cho màn hình admin: dữ liệu BusinessSettingChange + tên người đổi
public sealed class BusinessSettingChangeDto
{
    public int Id { get; set; }
    public string Key { get; set; } = null!;
    public string? OldValue { get; set; }
    public string NewValue { get; set; } = null!;
    public DateTime ChangedAt { get; set; }
    public int? ChangedByUserId { get; set; }
    // null = không có / người dùng không còn → màn hình hiện #id
    public string? ChangedByUserName { get; set; }
    public string? Reason { get; set; }
}

public sealed class UpdateBusinessSettingDto
{
    [Required]
    public int? Value { get; set; }

    [Required]
    [StringLength(500, MinimumLength = 3)]
    public string Reason { get; set; } = null!;
}

public interface IBusinessSettingsService
{
    // Giá trị hiện hành (mặc định nếu chưa có dòng). Đọc DB mỗi lần: nhiều instance không bị lệch cache.
    Task<int> GetIntAsync(string key, CancellationToken cancellationToken = default);
    Task<List<BusinessSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<List<BusinessSettingChangeDto>> GetHistoryAsync(string key, CancellationToken cancellationToken = default);
    Task<BusinessSettingDto> UpdateAsync(string key, int value, string reason, CancellationToken cancellationToken = default);
}

public class BusinessSettingsService : IBusinessSettingsService
{
    private readonly StoreDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly TimeProvider _timeProvider;
    private readonly IUserNameLookup _userNames;
    private readonly HashSet<string> _enabledOptionalGroups;

    public BusinessSettingsService(StoreDbContext db, ICurrentUserService currentUser, TimeProvider timeProvider, IUserNameLookup userNames,
        IEnumerable<OptionalSettingGroup> optionalGroups)
    {
        _userNames = userNames;
        _enabledOptionalGroups = optionalGroups.Select(x => x.Prefix).ToHashSet(StringComparer.Ordinal);
        _db = db;
        _currentUser = currentUser;
        _timeProvider = timeProvider;
    }

    public async Task<int> GetIntAsync(string key, CancellationToken cancellationToken = default)
    {
        var definition = GetDefinition(key);

        var stored = await _db.Set<BusinessSetting>()
            .AsNoTracking()
            .Where(x => x.Key == key)
            .Select(x => x.Value)
            .FirstOrDefaultAsync(cancellationToken);

        // Dòng hỏng (sửa tay ngoài API) không được làm hệ thống chạy với giá trị ngoài khoảng
        return stored != null &&
            int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) &&
            value >= definition.MinValue && value <= definition.MaxValue
                ? value
                : definition.DefaultValue;
    }

    public async Task<List<BusinessSettingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _db.Set<BusinessSetting>().AsNoTracking().ToListAsync(cancellationToken);

        var result = new List<BusinessSettingDto>();

        foreach (var definition in BusinessSettingKeys.All.Values.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            // Cài đặt của module cửa hàng không hiện khi gói không có module đó (giá trị mặc định vẫn đọc được)
            var prefix = OptionalSettingGroup.PrefixOf(definition.Key);
            if (OptionalSettingGroup.InStore.Contains(prefix) && !_enabledOptionalGroups.Contains(prefix))
                continue;
            var row = rows.FirstOrDefault(x => x.Key == definition.Key);
            result.Add(ToDto(definition, row, await GetIntAsync(definition.Key, cancellationToken)));
        }

        return result;
    }

    public async Task<List<BusinessSettingChangeDto>> GetHistoryAsync(string key, CancellationToken cancellationToken = default)
    {
        GetDefinition(key);

        var changes = await _db.Set<BusinessSettingChange>()
            .AsNoTracking()
            .Where(x => x.Key == key)
            .OrderByDescending(x => x.ChangedAt)
            .ThenByDescending(x => x.Id)
            .Take(100)
            .ToListAsync(cancellationToken);
        var names = await _userNames.GetNamesAsync(changes.Select(x => x.ChangedByUserId), cancellationToken);
        return changes.Select(x => new BusinessSettingChangeDto
        {
            Id = x.Id, Key = x.Key, OldValue = x.OldValue, NewValue = x.NewValue, ChangedAt = x.ChangedAt,
            ChangedByUserId = x.ChangedByUserId, ChangedByUserName = names.NameOf(x.ChangedByUserId), Reason = x.Reason
        }).ToList();
    }

    public async Task<BusinessSettingDto> UpdateAsync(string key, int value, string reason, CancellationToken cancellationToken = default)
    {
        var definition = GetDefinition(key);

        if (value < definition.MinValue || value > definition.MaxValue)
        {
            throw new BadRequestException(
                $"Giá trị của {key} phải nằm trong khoảng {definition.MinValue}..{definition.MaxValue} {definition.Unit}.");
        }

        if (string.IsNullOrWhiteSpace(reason))
            throw new BadRequestException("Cần nhập lý do thay đổi cấu hình.");

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var newValue = value.ToString(CultureInfo.InvariantCulture);

        var row = await _db.Set<BusinessSetting>().FirstOrDefaultAsync(x => x.Key == key, cancellationToken);
        var oldValue = row?.Value;

        if (oldValue == newValue)
            return ToDto(definition, row, value);

        if (row == null)
        {
            row = new BusinessSetting { Key = key };
            _db.Add(row);
        }

        row.Value = newValue;
        row.UpdatedAt = now;
        row.UpdatedByUserId = _currentUser.UserId;

        _db.Add(new BusinessSettingChange
        {
            Key = key,
            OldValue = oldValue,
            NewValue = newValue,
            ChangedAt = now,
            ChangedByUserId = _currentUser.UserId,
            Reason = reason.Trim()
        });

        try
        {
            // Setting + audit trong cùng 1 SaveChanges (1 transaction)
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // 2 admin cùng tạo dòng mới cho 1 key (unique index)
            throw new ConflictException("Cấu hình vừa được người khác thay đổi, vui lòng tải lại.");
        }

        return ToDto(definition, row, value);
    }

    private static BusinessSettingDefinition GetDefinition(string key) =>
        BusinessSettingKeys.All.TryGetValue(key, out var definition)
            ? definition
            : throw new NotFoundException($"Không có cấu hình '{key}'.");

    private static BusinessSettingDto ToDto(BusinessSettingDefinition definition, BusinessSetting? row, int value) =>
        new()
        {
            Key = definition.Key,
            Value = value,
            DefaultValue = definition.DefaultValue,
            MinValue = definition.MinValue,
            MaxValue = definition.MaxValue,
            Unit = definition.Unit,
            Description = definition.Description,
            IsOverridden = row != null,
            UpdatedAt = row?.UpdatedAt,
            UpdatedByUserId = row?.UpdatedByUserId
        };
}

[ApiController]
[Route("api/admin/business-settings")]
[Authorize(Roles = "Admin")]
public class BusinessSettingsController : ControllerBase
{
    private readonly IBusinessSettingsService _service;

    public BusinessSettingsController(IBusinessSettingsService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType<List<BusinessSettingDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) =>
        Ok(await _service.GetAllAsync(cancellationToken));

    [HttpGet("{key}/history")]
    [ProducesResponseType<List<BusinessSettingChangeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(string key, CancellationToken cancellationToken) =>
        Ok(await _service.GetHistoryAsync(key, cancellationToken));

    [HttpPut("{key}")]
    [ProducesResponseType<BusinessSettingDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(string key, [FromBody] UpdateBusinessSettingDto dto, CancellationToken cancellationToken) =>
        Ok(await _service.UpdateAsync(key, dto.Value!.Value, dto.Reason, cancellationToken));
}
