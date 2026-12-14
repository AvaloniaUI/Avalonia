using System;
using System.Threading.Tasks;
using Avalonia.Browser.Interop;
using Avalonia.Platform.Storage;

namespace Avalonia.Browser.Storage;

internal class BrowserLauncher : DefaultLauncher
{
    protected override Task<bool> LaunchUriCoreAsync(Uri uri)
    {
        return Task.FromResult(NavigationHelper.WindowOpen(uri.AbsoluteUri, "_blank"));
    }

    protected override Task<bool> LaunchFileCoreAsync(IStorageItem storageItem)
    {
        return Task.FromResult(false);
    }
}
