using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Logging;
using Avalonia.Metadata;
using Avalonia.Platform.Storage.FileIO;

namespace Avalonia.Platform.Storage;

/// <summary>
/// A base implementation of <see cref="ILauncher"/> for platforms.
/// </summary>
[PrivateApi]
public abstract class DefaultLauncher : ILauncher
{
    private static readonly string[] s_blockedSchemes =
    [
        "javascript",
        "vbscript",
        "data"
    ];

    /// <inheritdoc />
    public Task<bool> LaunchUriAsync(Uri uri)
    {
        _ = uri ?? throw new ArgumentNullException(nameof(uri));

        if (!uri.IsAbsoluteUri)
        {
            return Task.FromResult(false);
        }

        if (IsBlockedScheme(uri.Scheme))
        {
            Logger.TryGet(LogEventLevel.Warning, LogArea.Platform)?.Log(this,
                "ILauncher.LaunchUriAsync refused a \"{Scheme}\" URI.",
                uri.Scheme);
            return Task.FromResult(false);
        }

        if (TryGetStorageItem(uri) is { } storageItem)
        {
            return LaunchFileCoreAsync(storageItem);
        }

        return LaunchUriCoreAsync(uri);
    }

    /// <inheritdoc />
    public Task<bool> LaunchFileAsync(IStorageItem storageItem)
    {
        _ = storageItem ?? throw new ArgumentNullException(nameof(storageItem));

        return LaunchFileCoreAsync(storageItem);
    }

    /// <summary>
    /// Starts the default app associated with the URI scheme name for the specified URI.
    /// </summary>
    protected abstract Task<bool> LaunchUriCoreAsync(Uri uri);

    /// <summary>
    /// Starts the default app associated with the specified storage file or folder.
    /// </summary>
    protected abstract Task<bool> LaunchFileCoreAsync(IStorageItem storageItem);

    private static IStorageItem? TryGetStorageItem(Uri uri)
    {
        if (StorageProviderHelpers.TryGetPathFromFileUri(uri) is not { } path)
        {
            return null;
        }

        // A path that doesn't exist, or that the app can't see, keeps going down the URI path, as before.
        if (File.Exists(path))
        {
            return new BclStorageFile(new FileInfo(path));
        }

        if (Directory.Exists(path))
        {
            return new BclStorageFolder(new DirectoryInfo(path));
        }

        return null;
    }

    private static bool IsBlockedScheme(string scheme)
    {
        foreach (var blocked in s_blockedSchemes)
        {
            if (string.Equals(scheme, blocked, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
