using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Platform.Storage.FileIO;
using Xunit;

namespace Avalonia.Base.UnitTests;

public class DefaultLauncherTests
{
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData(" JaVaScRiPt:alert(1)")]
    [InlineData("vbscript:msgbox(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    public async Task LaunchUriAsync_Refuses_Script_Schemes(string uri)
    {
        var target = new RecordingLauncher();

        var result = await target.LaunchUriAsync(new Uri(uri, UriKind.RelativeOrAbsolute));

        Assert.False(result);
        Assert.Empty(target.LaunchedUris);
    }

    [Theory]
    [InlineData("https://avaloniaui.net/")]
    [InlineData("http://localhost:8000/path?query=1#fragment")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("tel:+123456789")]
    [InlineData("myapp://deep/link")]
    [InlineData("blob:https://app.example/6f1f9e1c")]
    public async Task LaunchUriAsync_Passes_Other_Absolute_Uris_To_Platform(string uri)
    {
        var target = new RecordingLauncher();

        var result = await target.LaunchUriAsync(new Uri(uri));

        Assert.True(result);
        Assert.Equal(new Uri(uri), Assert.Single(target.LaunchedUris));
    }

    [Fact]
    public async Task LaunchUriAsync_Launches_Existing_File_Uri_As_Storage_File()
    {
        var target = new RecordingLauncher();
        var path = Path.GetTempFileName();

        try
        {
            var result = await target.LaunchUriAsync(new Uri(path));

            Assert.True(result);
            Assert.Empty(target.LaunchedUris);
            var file = Assert.IsAssignableFrom<IStorageFile>(Assert.Single(target.LaunchedFiles));
            Assert.Equal(Path.GetFullPath(path), file.TryGetLocalPath());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LaunchUriAsync_Launches_Existing_Folder_Uri_As_Storage_Folder()
    {
        var target = new RecordingLauncher();
        var path = Directory.CreateTempSubdirectory().FullName;

        try
        {
            var result = await target.LaunchUriAsync(new Uri(path));

            Assert.True(result);
            Assert.Empty(target.LaunchedUris);
            var folder = Assert.IsAssignableFrom<IStorageFolder>(Assert.Single(target.LaunchedFiles));
            Assert.Equal(Path.TrimEndingDirectorySeparator(path),
                Path.TrimEndingDirectorySeparator(folder.TryGetLocalPath()!));
        }
        finally
        {
            Directory.Delete(path);
        }
    }

    [Fact]
    public async Task LaunchUriAsync_Passes_Missing_File_Uri_To_Platform_As_Uri()
    {
        var target = new RecordingLauncher();
        var uri = new Uri(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.pdf"));

        var result = await target.LaunchUriAsync(uri);

        Assert.True(result);
        Assert.Empty(target.LaunchedFiles);
        Assert.Equal(uri, Assert.Single(target.LaunchedUris));
    }

    [Fact]
    public async Task LaunchUriAsync_Refuses_Relative_Uri()
    {
        var target = new RecordingLauncher();

        var result = await target.LaunchUriAsync(new Uri("relative/path", UriKind.Relative));

        Assert.False(result);
        Assert.Empty(target.LaunchedUris);
    }

    [Fact]
    public async Task LaunchUriAsync_Throws_On_Null()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => new RecordingLauncher().LaunchUriAsync(null!));
    }

    [Fact]
    public async Task LaunchFileAsync_Passes_Storage_Item_To_Platform()
    {
        var target = new RecordingLauncher();
        var file = new BclStorageFile(new FileInfo(Path.Combine(Path.GetTempPath(), "not-created.txt")));

        var result = await target.LaunchFileAsync(file);

        Assert.True(result);
        Assert.Same(file, Assert.Single(target.LaunchedFiles));
    }

    [Fact]
    public async Task LaunchFileAsync_Throws_On_Null()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => new RecordingLauncher().LaunchFileAsync(null!));
    }

    private class RecordingLauncher : DefaultLauncher
    {
        public List<Uri> LaunchedUris { get; } = new();
        public List<IStorageItem> LaunchedFiles { get; } = new();

        protected override Task<bool> LaunchUriCoreAsync(Uri uri)
        {
            LaunchedUris.Add(uri);
            return Task.FromResult(true);
        }

        protected override Task<bool> LaunchFileCoreAsync(IStorageItem storageItem)
        {
            LaunchedFiles.Add(storageItem);
            return Task.FromResult(true);
        }
    }
}
