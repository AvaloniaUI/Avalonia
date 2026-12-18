using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.MicroCom;
using static Avalonia.Win32.Interop.UnmanagedMethods;
using FORMATETC = Avalonia.Win32.Interop.UnmanagedMethods.FORMATETC;
using STGMEDIUM = Avalonia.Win32.Interop.UnmanagedMethods.STGMEDIUM;

namespace Avalonia.Win32;

/// <summary>
/// Wraps an Avalonia <see cref="IDataTransfer"/> into a Win32 <see cref="Win32Com.IDataObject"/>.
/// </summary>
/// <param name="dataTransfer">The wrapped data transfer instance.</param>
internal class DataTransferToOleDataObjectWrapper(IDataTransfer dataTransfer)
    : CallbackBase, Win32Com.IDataObject
{
    private IDataTransfer? _dataTransfer = dataTransfer;
    private ushort[]? _formatIds;

    private class FormatEnumerator : CallbackBase, Win32Com.IEnumFORMATETC
    {
        private readonly FORMATETC[] _formats;
        private uint _current;

        private FormatEnumerator(FORMATETC[] formats, uint current)
        {
            _formats = formats;
            _current = current;
        }

        public FormatEnumerator(ushort[] formatIds)
        {
            _formats = formatIds.Select(OleDataObjectHelper.ToFormatEtc).ToArray();
            _current = 0;
        }

        public unsafe uint Next(uint celt, FORMATETC* rgelt, uint* results)
        {
            if (rgelt == null || (celt != 1 && results == null))
                return (uint)HRESULT.E_INVALIDARG;

            uint i = 0;
            while (i < celt && _current < _formats.Length)
            {
                rgelt[i] = _formats[_current];
                _current++;
                i++;
            }

            if (results != null)
                *results = i;
            return (uint)(i == celt ? HRESULT.S_OK : HRESULT.S_FALSE);
        }

        public uint Skip(uint celt)
        {
            _current += Math.Min(celt, int.MaxValue - _current);
            if (_current >= _formats.Length)
                return (uint)HRESULT.S_FALSE;
            return (uint)HRESULT.S_OK;
        }

        public void Reset()
        {
            _current = 0;
        }

        public Win32Com.IEnumFORMATETC Clone()
        {
            return new FormatEnumerator(_formats, _current);
        }
    }

    public IDataTransfer? DataTransfer => Volatile.Read(ref _dataTransfer);

    public bool IsDisposed
        => DataTransfer is null;

    public event Action? OnDestroyed;

    unsafe int Win32Com.IDataObject.DAdvise(FORMATETC* pFormatetc, int advf, void* adviseSink)
        => (int)HRESULT.S_OK;

    void Win32Com.IDataObject.DUnadvise(int connection)
        => throw new COMException(nameof(OLE_E_ADVISENOTSUPPORTED), unchecked((int)OLE_E_ADVISENOTSUPPORTED));

    unsafe void* Win32Com.IDataObject.EnumDAdvise()
        => null;

    Win32Com.IEnumFORMATETC Win32Com.IDataObject.EnumFormatEtc(int direction)
    {
        var payload = GetNativePayload();
        if ((DATADIR)direction == DATADIR.DATADIR_GET && payload.HasData)
            return new FormatEnumerator(GetFormatIds(payload));

        throw new COMException(nameof(HRESULT.E_NOTIMPL), unchecked((int)HRESULT.E_NOTIMPL));
    }

    unsafe FORMATETC Win32Com.IDataObject.GetCanonicalFormatEtc(FORMATETC* formatIn)
        => throw new COMException(nameof(HRESULT.E_NOTIMPL), unchecked((int)HRESULT.E_NOTIMPL));

    unsafe uint Win32Com.IDataObject.GetData(FORMATETC* format, STGMEDIUM* medium)
    {
        var payload = GetNativePayload();
        if (!ValidateFormat(format, payload, out var result, out var tymed))
            return result;

        if (tymed == TYMED.TYMED_GDI)
        {
            *medium = default;
            medium->tymed = TYMED.TYMED_GDI;
            return payload.WriteToGdi(format->cfFormat, ref medium->unionmember);
        }
        else
        {
            *medium = default;
            medium->tymed = TYMED.TYMED_HGLOBAL;
            return payload.WriteToHGlobal(format->cfFormat, ref medium->unionmember);
        }
    }

    unsafe uint Win32Com.IDataObject.GetDataHere(FORMATETC* format, STGMEDIUM* medium)
    {
        // Unlike GetData, only one medium can be specified here, and we only support HGLOBAL.
        if (format->tymed != TYMED.TYMED_HGLOBAL)
            return DV_E_TYMED;

        var payload = GetNativePayload();
        if (!ValidateFormat(format, payload, out var result, out _))
            return result;

        if (medium->unionmember == IntPtr.Zero)
            return STG_E_MEDIUMFULL;

        return payload.WriteToHGlobal(format->cfFormat, ref medium->unionmember);
    }

    unsafe uint Win32Com.IDataObject.QueryGetData(FORMATETC* format)
    {
        if (!ValidateFormat(format, GetNativePayload(), out var result, out _))
            return result;

        return (uint)HRESULT.S_OK;
    }

    private unsafe bool ValidateFormat(FORMATETC* format, NativePayload payload, out uint result, out TYMED tymed)
    {
        // The requested tymed is a combination of the media accepted by the caller
        // (e.g. WPF and WinForms ask for HGLOBAL | ISTREAM | GDI), pick the one we can provide.
        tymed = format->cfFormat == (ushort)ClipboardFormat.CF_BITMAP && (format->tymed & TYMED.TYMED_GDI) != 0 ?
            TYMED.TYMED_GDI :
            TYMED.TYMED_HGLOBAL;

        if ((format->tymed & tymed) == 0)
        {
            result = DV_E_TYMED;
            return false;
        }

        if (format->dwAspect != DVASPECT.DVASPECT_CONTENT)
        {
            result = DV_E_DVASPECT;
            return false;
        }

        if (!payload.HasData)
        {
            result = COR_E_OBJECTDISPOSED;
            return false;
        }

        if (!GetFormatIds(payload).Contains(format->cfFormat))
        {
            result = DV_E_FORMATETC;
            return false;
        }

        result = (uint)HRESULT.S_OK;
        return true;
    }

    private ushort[] GetFormatIds(NativePayload payload) => _formatIds ??= payload.GetFormatIds();

    private static ushort[] CalcFormatIds(IReadOnlyList<DataFormat> formats)
    {
        var formatIds = new List<ushort>(formats.Count);

        foreach (var dataFormat in formats)
        {
            if (dataFormat.Kind == DataFormatKind.InProcess)
                continue;

            if (DataFormat.Bitmap.Equals(dataFormat))
            {
                // We add extra formats for bitmaps
                formatIds.AddRange(ClipboardFormatRegistry.ImageFormats.Select(ClipboardFormatRegistry.GetOrAddFormat));
            }
            else
                formatIds.Add(ClipboardFormatRegistry.GetOrAddFormat(dataFormat));
        }

        return formatIds.ToArray();
    }

    unsafe uint Win32Com.IDataObject.SetData(FORMATETC* pformatetc, STGMEDIUM* pmedium, int fRelease)
        => (uint)HRESULT.E_NOTIMPL;

    protected override void Destroyed()
    {
        try
        {
            OnDestroyed?.Invoke();
        }
        finally
        {
            ReleaseDataTransfer();
        }
    }

    public virtual Task<bool>? FinishDrag(bool accepted)
    {
        ReleaseDataTransfer();
        return null;
    }

    private void ReleaseDataTransfer() => Interlocked.Exchange(ref _dataTransfer, null)?.Dispose();

    protected virtual NativePayload GetNativePayload() => new(DataTransfer, null);

    protected readonly struct NativePayload(IDataTransfer? transfer, FileDragSnapshot? snapshot)
    {
        public bool HasData => snapshot is not null || transfer is not null;
        public ushort[] GetFormatIds() => snapshot?.FormatIds ?? CalcFormatIds(transfer!.Formats);

        public uint WriteToHGlobal(ushort id, ref IntPtr handle)
            => snapshot is not null
                ? snapshot.WriteToHGlobal(id, ref handle)
                : OleDataObjectHelper.WriteDataToHGlobal(transfer!, ClipboardFormatRegistry.GetOrAddFormat(id), ref handle);

        public uint WriteToGdi(ushort id, ref IntPtr handle)
            => transfer is not null
                ? OleDataObjectHelper.WriteDataToGdi(transfer, ClipboardFormatRegistry.GetOrAddFormat(id), ref handle)
                : DV_E_TYMED;
    }
}
