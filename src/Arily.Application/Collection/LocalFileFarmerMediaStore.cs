using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Volo.Abp.DependencyInjection;

namespace Arily.Collection;

/// <summary>
/// Lưu tệp nông dân trên đĩa local. Thư mục gốc: cấu hình <c>App:MediaStorage:RootPath</c>,
/// mặc định <c>{ContentRoot}/farmer-media</c>. Khoá là Guid dạng N do server sinh; khoá lạ bị từ chối nên không thoát được thư mục gốc.
/// </summary>
public class LocalFileFarmerMediaStore : IFarmerMediaStore, ISingletonDependency
{
    public const string RootPathConfigKey = "App:MediaStorage:RootPath";
    private const string DefaultFolderName = "farmer-media";

    private readonly string _root;

    public LocalFileFarmerMediaStore(IConfiguration configuration, IHostEnvironment? environment = null)
    {
        var configured = configuration[RootPathConfigKey];
        var basePath = environment?.ContentRootPath ?? AppContext.BaseDirectory;
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(basePath, DefaultFolderName)
            : configured);
    }

    public async Task<string> SaveAsync(Stream content, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_root);
        var key = Guid.NewGuid().ToString("N");
        var path = PathFor(key)!;
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
        return key;
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);
        if (path == null || !File.Exists(path))
            return Task.FromResult<Stream?>(null);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult<Stream?>(stream);
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);
        if (path != null && File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FarmerMediaFileInfo>> ListAsync(CancellationToken cancellationToken = default)
    {
        var result = new List<FarmerMediaFileInfo>();
        if (Directory.Exists(_root))
        {
            // Chỉ tệp nằm trực tiếp trong thư mục gốc, tên đúng định dạng khoá; không đi vào thư mục con.
            foreach (var path in Directory.EnumerateFiles(_root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (PathFor(name) == null)
                    continue;
                result.Add(new FarmerMediaFileInfo(name.ToLowerInvariant(), File.GetLastWriteTimeUtc(path)));
            }
        }
        return Task.FromResult<IReadOnlyList<FarmerMediaFileInfo>>(result);
    }

    /// <summary>Chỉ nhận đúng 32 ký tự hex (Guid "N"); còn lại trả null.</summary>
    private string? PathFor(string key)
    {
        if (key is not { Length: 32 } || !Guid.TryParseExact(key, "N", out _))
            return null;
        return Path.Combine(_root, key.ToLowerInvariant());
    }
}
