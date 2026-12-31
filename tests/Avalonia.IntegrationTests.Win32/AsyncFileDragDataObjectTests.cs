using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Win32;
using Avalonia.Win32.Win32Com;
using MicroCom.Runtime;
using Xunit;
using Native = Avalonia.Win32.Interop.UnmanagedMethods;
using OleDataObject = Avalonia.Win32.Win32Com.IDataObject;

namespace Avalonia.IntegrationTests.Win32;

public class AsyncFileDragDataObjectTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcceptedOperationKeepsOnlyTheSnapshotUntilCompletionOrFinalRelease(bool callEndOperation)
    {
        using var file = new DragFile();
        var source = new TrackingDataTransfer();
        using var wrapper = new AsyncFileDragDataObject(source, Assert.IsType<FileDragSnapshot>(FileDragSnapshot.TryCreate(file.Data)));
        Task<bool> completion;
        unsafe
        {
            var pointer = MicroComRuntime.GetNativeIntPtr<OleDataObject>(wrapper, owned: true);
            using var native = MicroComRuntime.CreateProxyFor<OleDataObject>(pointer, ownsHandle: true);
            using var capability = MicroComRuntime.QueryInterface<IDataObjectAsyncCapability>(native);
            Assert.Equal(1, capability.AsyncMode);
            capability.StartOperation(null);

            completion = Assert.IsAssignableFrom<Task<bool>>(wrapper.FinishDrag(accepted: true));
            Assert.Same(completion, wrapper.FinishDrag(accepted: true));
            wrapper.Dispose();
            Assert.Equal(1, capability.InOperation());
            Assert.False(completion.IsCompleted);
            Assert.Null(wrapper.DataTransfer);
            Assert.Equal(1, source.DisposeCount);

            Assert.Equal(file.Path, Read(native, (ushort)Native.ClipboardFormat.CF_HDROP, fileDrop: true));
            Assert.Equal("original text", Read(native, (ushort)Native.ClipboardFormat.CF_UNICODETEXT));
            if (callEndOperation)
            {
                capability.EndOperation(unchecked((int)0x80004004), null, 0);
                capability.EndOperation(0, null, 0);
                Assert.Equal(0, capability.InOperation());
                AssertUnavailable(native);
            }
        }

        AssertUnavailable((OleDataObject)wrapper);
        Assert.Equal(1, source.DisposeCount);
        Assert.True(completion.IsCompletedSuccessfully);
        Assert.Equal(!callEndOperation, await completion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EarlyCompletionOrCancellationReleasesTheSnapshotAtDragLoopExit(bool completed)
    {
        using var file = new DragFile();
        using var wrapper = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        var capability = Assert.IsAssignableFrom<IDataObjectAsyncCapability>(wrapper);
        unsafe
        {
            capability.StartOperation(null);
            if (completed)
            {
                capability.EndOperation(0, null, 1);
                Assert.Equal(file.Path, Read(wrapper, (ushort)Native.ClipboardFormat.CF_HDROP, fileDrop: true));
            }
        }

        var completion = wrapper.FinishDrag(accepted: completed);
        if (completed)
        {
            Assert.NotNull(completion);
            Assert.True(completion.IsCompletedSuccessfully);
            Assert.True(await completion);
        }
        else
            Assert.Null(completion);
        Assert.Equal(0, capability.InOperation());
        AssertUnavailable(wrapper);
    }

    [Fact]
    public unsafe void DisabledAsyncModeCannotStartTheOperation()
    {
        using var file = new DragFile();
        using var wrapper = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        var capability = Assert.IsAssignableFrom<IDataObjectAsyncCapability>(wrapper);
        capability.SetAsyncMode(0);
        Assert.Equal(0, capability.AsyncMode);
        Assert.Throws<COMException>(() => capability.StartOperation(null));

        wrapper.FinishDrag(accepted: true);
        AssertUnavailable(wrapper);
    }

    [Fact]
    public unsafe void SnapshotKeepsTheOriginalPathsAndCompanionStrings()
    {
        using var file = new DragFile();
        using var replacement = new DragFile();
        var metadata = DataFormat.CreateStringApplicationFormat("Avalonia.DragTest");
        file.Item.Set(metadata, "original metadata");
        using var wrapper = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        var capability = Assert.IsAssignableFrom<IDataObjectAsyncCapability>(wrapper);
        Assert.Same(file.Data, wrapper.DataTransfer);

        file.Item.SetFile(replacement.Item.TryGetFile());
        file.Item.SetText("replacement text");
        file.Item.Set(metadata, "replacement metadata");
        capability.StartOperation(null);
        wrapper.FinishDrag(accepted: true);

        Assert.Equal(file.Path, Read(wrapper, (ushort)Native.ClipboardFormat.CF_HDROP, fileDrop: true));
        Assert.Equal("original text", Read(wrapper, (ushort)Native.ClipboardFormat.CF_UNICODETEXT));
        Assert.Equal("original metadata", Read(wrapper, ClipboardFormatRegistry.GetOrAddFormat(metadata)));
    }

    [Fact]
    public void SnapshotRendersAnApplicationStringByItsNativeFormatId()
    {
        using var file = new DragFile();
        var known = DataFormat.CreateStringApplicationFormat("Avalonia.DragCase");
        var offered = DataFormat.CreateStringApplicationFormat("avalonia.dragcase");
        var id = ClipboardFormatRegistry.GetOrAddFormat(known);
        Assert.Equal(id, ClipboardFormatRegistry.GetOrAddFormat(offered));
        file.Item.Set(offered, "advertised text");

        using var wrapper = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        Assert.IsAssignableFrom<IDataObjectAsyncCapability>(wrapper);
        Assert.Equal("advertised text", Read(wrapper, id));
    }

    [Fact]
    public void DelayedFileAndCompanionProvidersAreNotEvaluatedDuringNegotiation()
    {
        using var file = new DragFile();
        file.Item.Set(DataFormat.File, () => throw new InvalidOperationException("File was read before it was requested."));
        using var deferredFile = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        Assert.False(deferredFile is IDataObjectAsyncCapability);
        Assert.Equal("original text", Read(deferredFile, (ushort)Native.ClipboardFormat.CF_UNICODETEXT));

        using var another = new DragFile();
        another.Item.Set(DataFormat.Text, () => throw new InvalidOperationException("Text was read before it was requested."));
        using var deferredText = AsyncFileDragDataObject.Create(another.Data, DragDropEffects.Copy);
        Assert.False(deferredText is IDataObjectAsyncCapability);
        Assert.Equal(another.Path, Read(deferredText, (ushort)Native.ClipboardFormat.CF_HDROP, fileDrop: true));
    }

    [Fact]
    public void DragsThatAllowMoveOrExposeABitmapAreSynchronous()
    {
        using var file = new DragFile();
        using var move = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy | DragDropEffects.Move);
        Assert.False(move is IDataObjectAsyncCapability);
        using var proxy = MicroComRuntime.CreateProxyFor<OleDataObject>(move.GetNativeIntPtr<OleDataObject>(), false);
        var ex = Assert.Throws<COMException>(() => MicroComRuntime.QueryInterface<IDataObjectAsyncCapability>(proxy));
        Assert.Equal(unchecked((int)0x80004002), ex.HResult); // E_NOINTERFACE
        using var bitmap = new WriteableBitmap(new PixelSize(1, 1), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        file.Item.SetBitmap(bitmap);
        using var mixed = AsyncFileDragDataObject.Create(file.Data, DragDropEffects.Copy);
        Assert.False(mixed is IDataObjectAsyncCapability);
    }

    internal static unsafe string? Read(OleDataObject source, ushort id, bool fileDrop = false)
    {
        var format = Format(id);
        Native.STGMEDIUM medium = default;
        Assert.Equal(0u, source.GetData(&format, &medium));
        try
        {
            var pointer = Native.GlobalLock(medium.unionmember);
            Assert.NotEqual(IntPtr.Zero, pointer);
            try { return Marshal.PtrToStringUni(fileDrop ? pointer + Marshal.ReadInt32(pointer) : pointer); }
            finally { Native.GlobalUnlock(medium.unionmember); }
        }
        finally { Native.ReleaseStgMedium(ref medium); }
    }

    private static unsafe void AssertUnavailable(OleDataObject source)
    {
        var format = Format((ushort)Native.ClipboardFormat.CF_HDROP);
        Assert.Equal(Native.COR_E_OBJECTDISPOSED, source.QueryGetData(&format));
    }

    private static Native.FORMATETC Format(ushort id) => new()
    {
        cfFormat = id, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL
    };

    internal sealed class DragFile : IDisposable
    {
        private readonly IStorageFile _file;

        public DragFile()
        {
            Path = System.IO.Path.GetTempFileName();
            _file = new Win32StorageProvider(null!).TryGetFileFromPathAsync(Path).GetAwaiter().GetResult()!;
            Item = DataTransferItem.CreateFile(_file);
            Item.SetText("original text");
            Data.Add(Item);
        }

        public string Path { get; }
        public DataTransfer Data { get; } = new();
        public DataTransferItem Item { get; }

        public void Dispose()
        {
            _file.Dispose();
            File.Delete(Path);
        }
    }

    private sealed class TrackingDataTransfer : IDataTransfer
    {
        public IReadOnlyList<DataFormat> Formats => [];
        public IReadOnlyList<IDataTransferItem> Items => [];
        public int DisposeCount { get; private set; }
        public void Dispose() => DisposeCount++;
    }
}
