using System.Text.Json;
using EduHub.Api.Dtos;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;

namespace EduHub.Api.Services;

public sealed class CourseCache : ICourseCache
{
    private static readonly MemoryCacheEntryOptions DetailOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),   // upper bound of staleness if an invalidation is missed
        SlidingExpiration = TimeSpan.FromMinutes(1),                 // rarely read entries leave early
    };

    private static readonly DistributedCacheEntryOptions ListOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2),
    };

    // Lists are cached under "courses:list:v<version>:..."; changing the version abandons all old lists at once
    // (they simply expire), which is how we invalidate many keys in Redis without scanning for them.
    private const string VersionKey = "courses:list:version";
    private const int MaxSearchKeyLength = 100;

    private readonly IMemoryCache _memory;
    private readonly IDistributedCache _distributed;
    private readonly ILogger<CourseCache> _logger;

    public CourseCache(IMemoryCache memory, IDistributedCache distributed, ILogger<CourseCache> logger)
    {
        _memory = memory;
        _distributed = distributed;
        _logger = logger;
    }

    private static string DetailKey(int id) => $"course:{id}";

    // ---- ch3b-T1: IMemoryCache, cache-aside ----

    public async Task<CourseDetailDto?> GetOrLoadDetailAsync(int id, Func<Task<CourseDetailDto?>> load)
    {
        var key = DetailKey(id);
        if (_memory.TryGetValue(key, out CourseDetailDto? cached))
            return cached;                                   // hit: no SQL

        var dto = await load();                              // miss: ask the database
        if (dto is not null)                                 // never cache "not found": the course may be created a second later
            _memory.Set(key, dto, DetailOptions);
        return dto;
    }

    public void RemoveDetail(int id) => _memory.Remove(DetailKey(id));

    // ---- ch3b-T2: IDistributedCache (Redis), cache-aside with a version key ----

    public async Task<IReadOnlyList<CourseDetailDto>> GetOrLoadListAsync(
        string? search, int page, int size, Func<Task<IReadOnlyList<CourseDetailDto>>> load)
    {
        var term = Uri.EscapeDataString((search ?? "").Trim().ToLowerInvariant());
        if (term.Length > MaxSearchKeyLength)
            return await load();                             // do not build giant keys from user input

        string? key = null;
        try
        {
            var version = await _distributed.GetStringAsync(VersionKey) ?? "0";
            key = $"courses:list:v{version}:{term}:{page}:{size}";
            var json = await _distributed.GetStringAsync(key);
            if (json is not null)
            {
                var hit = JsonSerializer.Deserialize<List<CourseDetailDto>>(json);
                if (hit is not null) return hit;             // hit: no SQL
            }
        }
        catch (Exception ex)                                 // a cache outage must not take the API down
        {
            _logger.LogWarning(ex, "Distributed cache unavailable, reading from the database instead.");
            return await load();
        }

        var list = await load();
        try
        {
            await _distributed.SetStringAsync(key!, JsonSerializer.Serialize(list), ListOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not store the course list in the distributed cache.");
        }
        return list;
    }

    public async Task InvalidateListsAsync()
    {
        try
        {
            await _distributed.SetStringAsync(VersionKey, Guid.NewGuid().ToString("N"),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1) });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not invalidate the cached course lists; they expire by TTL.");
        }
    }
}
