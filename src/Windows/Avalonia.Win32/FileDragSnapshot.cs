using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Input;
using Avalonia.Platform.Storage.FileIO;
using static Avalonia.Win32.Interop.UnmanagedMethods;

namespace Avalonia.Win32;

// Native data may be read after DoDragDrop returns. Do not retain providers or app-owned values here.
internal sealed class FileDragSnapshot
{
    private readonly List<string> _paths;
    private readonly Dictionary<ushort, string> _strings;

    private FileDragSnapshot(List<(DataFormat Format, string? Text)> formats, List<string> paths)
    {
        _paths = paths;
        _strings = new();
        var ids = new List<ushort>(formats.Count);
        foreach (var (format, text) in formats)
        {
            var id = ClipboardFormatRegistry.GetOrAddFormat(format);
            // Windows can register differently cased names as the same native format.
            if (text is null || _strings.TryAdd(id, text))
                ids.Add(id);
        }

        FormatIds = ids.ToArray();
    }

    public ushort[] FormatIds { get; }

    public static FileDragSnapshot? TryCreate(IDataTransfer data)
    {
        if (data is not DataTransfer transfer || !transfer.Formats.Contains(DataFormat.File))
            return null;

        var formats = new List<(DataFormat Format, string? Text)>();
        var paths = new List<string>();
        foreach (var format in transfer.Formats)
        {
            if (format.Kind == DataFormatKind.InProcess)
                continue;

            if (format == DataFormat.File)
            {
                foreach (var item in transfer.Items)
                {
                    if (!item.Formats.Contains(format))
                        continue;

                    if (item.TryGetStoredValue(format) is not BclStorageItem file)
                        return null;

                    paths.Add(file.FileSystemInfo.FullName);
                }

                formats.Add((format, null));
            }
            else if ((format == DataFormat.Text || format is DataFormat<string> { Kind: DataFormatKind.Application }) &&
                     transfer.Items.FirstOrDefault(item => item.Formats.Contains(format))?.TryGetStoredValue(format) is string text)
            {
                formats.Add((format, text));
            }
            else
            {
                return null;
            }
        }

        return paths.Count == 0 ? null : new FileDragSnapshot(formats, paths);
    }

    public uint WriteToHGlobal(ushort id, ref IntPtr handle)
        => id == (ushort)ClipboardFormat.CF_HDROP
            ? OleDataObjectHelper.WriteFileNamesToHGlobal(ref handle, _paths)
            : _strings.TryGetValue(id, out var text)
                ? OleDataObjectHelper.WriteStringToHGlobal(ref handle, text)
                : DV_E_FORMATETC;
}
