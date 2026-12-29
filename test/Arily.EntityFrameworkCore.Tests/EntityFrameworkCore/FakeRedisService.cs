using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Arily.Redis;
using Volo.Abp.DependencyInjection;

namespace Arily.EntityFrameworkCore;

/// <summary>IRedisService in-memory cho test (thay RedisService thật). TTL bị bỏ qua.</summary>
[Dependency(ReplaceServices = true)]
[ExposeServices(typeof(IRedisService))]
public class FakeRedisService : IRedisService, ISingletonDependency
{
    private readonly ConcurrentDictionary<string, string> _strings = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, string>> _hashes = new();
    private readonly ConcurrentDictionary<string, List<string>> _lists = new();
    private readonly ConcurrentDictionary<string, HashSet<string>> _sets = new();
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, double>> _zsets = new();
    private readonly ConcurrentDictionary<string, List<RedisStreamMessage>> _streams = new();
    private readonly object _lock = new();

    private static string Ser<T>(T v) => JsonSerializer.Serialize(v);
    private static T? De<T>(string? s) where T : class => s == null ? null : JsonSerializer.Deserialize<T>(s);

    // Key
    public Task<bool> KeyExistsAsync(string key) => Task.FromResult(
        _strings.ContainsKey(key) || _hashes.ContainsKey(key) || _lists.ContainsKey(key) ||
        _sets.ContainsKey(key) || _zsets.ContainsKey(key) || _streams.ContainsKey(key));

    public Task KeyDeleteAsync(string key)
    {
        _strings.TryRemove(key, out _);
        _hashes.TryRemove(key, out _);
        _lists.TryRemove(key, out _);
        _sets.TryRemove(key, out _);
        _zsets.TryRemove(key, out _);
        _streams.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task KeyExpireAsync(string key, TimeSpan ttl) => Task.CompletedTask;

    // String
    public Task<T?> StringGetAsync<T>(string key) where T : class =>
        Task.FromResult(De<T>(_strings.TryGetValue(key, out var s) ? s : null));

    public Task StringSetAsync<T>(string key, T value, TimeSpan ttl) where T : class
    {
        _strings[key] = Ser(value);
        return Task.CompletedTask;
    }

    public Task<long> StringIncrementAsync(string key, long value = 1)
    {
        lock (_lock)
        {
            var cur = _strings.TryGetValue(key, out var s) ? long.Parse(s) : 0;
            cur += value;
            _strings[key] = cur.ToString();
            return Task.FromResult(cur);
        }
    }

    public Task<double> StringIncrementFloatAsync(string key, double value)
    {
        lock (_lock)
        {
            var cur = _strings.TryGetValue(key, out var s)
                ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : 0;
            cur += value;
            _strings[key] = cur.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Task.FromResult(cur);
        }
    }

    // Hash
    public Task<T?> HashGetAsync<T>(string hashKey, string field) where T : class =>
        Task.FromResult(De<T>(_hashes.TryGetValue(hashKey, out var h) && h.TryGetValue(field, out var s) ? s : null));

    public Task<List<T>?> HashGetAllAsync<T>(string hashKey) where T : class =>
        Task.FromResult(_hashes.TryGetValue(hashKey, out var h)
            ? h.Values.Select(v => De<T>(v)!).ToList()
            : null);

    public Task HashSetAsync<T>(string hashKey, string field, T value, TimeSpan ttl) where T : class
    {
        _hashes.GetOrAdd(hashKey, _ => new())[field] = Ser(value);
        return Task.CompletedTask;
    }

    public Task HashDeleteAsync(string hashKey, string field)
    {
        if (_hashes.TryGetValue(hashKey, out var h)) h.TryRemove(field, out _);
        return Task.CompletedTask;
    }

    public Task<bool> HashExistsAsync(string hashKey, string field) =>
        Task.FromResult(_hashes.TryGetValue(hashKey, out var h) && h.ContainsKey(field));

    public Task HashLoadAsync<T>(string hashKey, IReadOnlyList<(string Field, T Value)> items, TimeSpan ttl) where T : class
    {
        var h = new ConcurrentDictionary<string, string>();
        foreach (var (field, value) in items) h[field] = Ser(value);
        _hashes[hashKey] = h;
        return Task.CompletedTask;
    }

    // List (push đầu, pop cuối)
    public Task ListPushAsync<T>(string key, T value) where T : class
    {
        lock (_lock) _lists.GetOrAdd(key, _ => new()).Insert(0, Ser(value));
        return Task.CompletedTask;
    }

    public Task<T?> ListPopAsync<T>(string key) where T : class
    {
        lock (_lock)
        {
            if (!_lists.TryGetValue(key, out var l) || l.Count == 0) return Task.FromResult<T?>(null);
            var s = l[^1];
            l.RemoveAt(l.Count - 1);
            return Task.FromResult(De<T>(s));
        }
    }

    public Task<List<T>> ListRangeAsync<T>(string key, long start = 0, long stop = -1) where T : class
    {
        lock (_lock)
        {
            if (!_lists.TryGetValue(key, out var l)) return Task.FromResult(new List<T>());
            var from = (int)(start < 0 ? Math.Max(l.Count + start, 0) : start);
            var to = (int)(stop < 0 ? l.Count + stop : Math.Min(stop, l.Count - 1));
            var result = new List<T>();
            for (var i = from; i <= to && i < l.Count; i++) result.Add(De<T>(l[i])!);
            return Task.FromResult(result);
        }
    }

    public Task<long> ListLengthAsync(string key)
    {
        lock (_lock) return Task.FromResult(_lists.TryGetValue(key, out var l) ? (long)l.Count : 0L);
    }

    // Set
    public Task SetAddAsync(string key, string value)
    {
        lock (_lock) _sets.GetOrAdd(key, _ => new()).Add(value);
        return Task.CompletedTask;
    }

    public Task SetRemoveAsync(string key, string value)
    {
        lock (_lock) { if (_sets.TryGetValue(key, out var s)) s.Remove(value); }
        return Task.CompletedTask;
    }

    public Task<bool> SetContainsAsync(string key, string value)
    {
        lock (_lock) return Task.FromResult(_sets.TryGetValue(key, out var s) && s.Contains(value));
    }

    public Task<List<string>> SetMembersAsync(string key)
    {
        lock (_lock) return Task.FromResult(_sets.TryGetValue(key, out var s) ? s.ToList() : new List<string>());
    }

    // Sorted set
    public Task SortedSetAddAsync(string key, string member, double score)
    {
        _zsets.GetOrAdd(key, _ => new())[member] = score;
        return Task.CompletedTask;
    }

    public Task<double> SortedSetIncrementAsync(string key, string member, double value)
    {
        lock (_lock)
        {
            var z = _zsets.GetOrAdd(key, _ => new());
            var score = (z.TryGetValue(member, out var cur) ? cur : 0) + value;
            z[member] = score;
            return Task.FromResult(score);
        }
    }

    public Task SortedSetRemoveAsync(string key, string member)
    {
        if (_zsets.TryGetValue(key, out var z)) z.TryRemove(member, out _);
        return Task.CompletedTask;
    }

    public Task<List<(string Member, double Score)>> SortedSetRangeByScoreAsync(
        string key, double min = double.NegativeInfinity, double max = double.PositiveInfinity) =>
        Task.FromResult(_zsets.TryGetValue(key, out var z)
            ? z.Where(kv => kv.Value >= min && kv.Value <= max).OrderBy(kv => kv.Value)
                .Select(kv => (kv.Key, kv.Value)).ToList()
            : new List<(string, double)>());

    public Task<double?> SortedSetScoreAsync(string key, string member) =>
        Task.FromResult<double?>(_zsets.TryGetValue(key, out var z) && z.TryGetValue(member, out var s) ? s : null);

    // Stream (đơn giản: mỗi group đọc tiếp từ vị trí đã đọc)
    private readonly ConcurrentDictionary<string, int> _streamOffsets = new();

    public Task StreamCreateGroupAsync(string key, string groupName, bool mkStream = true)
    {
        if (mkStream) _streams.GetOrAdd(key, _ => new());
        _streamOffsets.TryAdd($"{key}|{groupName}", 0);
        return Task.CompletedTask;
    }

    public Task<string> StreamAddAsync(string key, Dictionary<string, string> fields)
    {
        lock (_lock)
        {
            var list = _streams.GetOrAdd(key, _ => new());
            var id = $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{list.Count}";
            list.Add(new RedisStreamMessage { Id = id, Fields = new Dictionary<string, string>(fields) });
            return Task.FromResult(id);
        }
    }

    public Task<List<RedisStreamMessage>> StreamReadGroupAsync(
        string key, string groupName, string consumerName, int count = 10)
    {
        lock (_lock)
        {
            if (!_streams.TryGetValue(key, out var list)) return Task.FromResult(new List<RedisStreamMessage>());
            var offsetKey = $"{key}|{groupName}";
            var offset = _streamOffsets.GetOrAdd(offsetKey, 0);
            var batch = list.Skip(offset).Take(count).ToList();
            _streamOffsets[offsetKey] = offset + batch.Count;
            return Task.FromResult(batch);
        }
    }

    public Task StreamAckAsync(string key, string groupName, string messageId) => Task.CompletedTask;
}
