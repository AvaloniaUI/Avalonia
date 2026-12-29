using System;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Foundation;
using UIKit;

namespace Avalonia.iOS;

internal class IOSLauncher : DefaultLauncher
{
    protected override Task<bool> LaunchUriCoreAsync(Uri uri)
    {
        var nsUrl = new NSUrl(uri.AbsoluteUri);
        if (UIApplication.SharedApplication.CanOpenUrl(nsUrl))
        {
            return UIApplication.SharedApplication.OpenUrlAsync(nsUrl, new UIApplicationOpenUrlOptions());
        }

        return Task.FromResult(false);
    }

    protected override Task<bool> LaunchFileCoreAsync(IStorageItem storageItem)
    {
#if !TVOS
        var uri = (storageItem as Storage.IOSStorageItem)?.Url
                  ?? (storageItem.TryGetLocalPath() is { } localPath ? NSUrl.FromFilename(localPath) : null);
        if (uri is not null)
        {
            var documentController = new UIDocumentInteractionController()
            {
                Name = storageItem.Name,
                Url = uri
            };

            var result = documentController.PresentPreview(true);
            return Task.FromResult(result);
        }
#endif

        return Task.FromResult(false);
    }
}
