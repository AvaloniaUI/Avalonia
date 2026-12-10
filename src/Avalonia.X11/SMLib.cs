using System;
using System.Runtime.InteropServices;

namespace Avalonia.X11
{
    internal static unsafe partial class SMLib
    {
        private const string LibSm = "libSM.so.6";

        [DllImport(LibSm, CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr SmcOpenConnection(
            [MarshalAs(UnmanagedType.LPStr)] string? networkId,
            IntPtr content,
            int xsmpMajorRev,
            int xsmpMinorRev,
            nuint mask,
            ref SmcCallbacks callbacks,
            [MarshalAs(UnmanagedType.LPStr)] string? previousId,
            ref IntPtr clientIdRet,
            int errorLength,
            [Out] byte[] errorStringRet
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern int SmcCloseConnection(
            IntPtr smcConn,
            int count,
            string[] reasonMsgs
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern void SmcSaveYourselfDone(
            IntPtr smcConn,
            bool success
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern int SmcInteractRequest(
            IntPtr smcConn,
            SmDialogValue dialogType,
            IntPtr interactProc,
            IntPtr clientData
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern void SmcInteractDone(
            IntPtr smcConn,
            bool success
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr SmcGetIceConnection(
            IntPtr smcConn
        );

        [DllImport(LibSm, CallingConvention = CallingConvention.StdCall)]
        public static extern IntPtr SmcSetErrorHandler(
            IntPtr handler
        );

        [LibraryImport(LibSm)]
        public static partial void SmcSetProperties(IntPtr smcConn, int numProps, [In] SmProp*[] props);

        [StructLayout(LayoutKind.Sequential)]
        public struct SmPropValue
        {
            public int Length;
            public IntPtr Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SmProp
        {
            public byte* Name;
            public byte* Type;
            public int NumVals;
            public SmPropValue* Vals;
        }

        public const byte SmRestartNever = 3;

        public enum SmDialogValue
        {
            SmDialogError = 0
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SmcCallbacks
        {
            public IntPtr SaveYourself;
            private readonly IntPtr Unused0;
            public IntPtr Die;
            private readonly IntPtr Unused1;
            public IntPtr SaveComplete;
            private readonly IntPtr Unused2;
            public IntPtr ShutdownCancelled;
            private readonly IntPtr Unused3;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void IceWatchProc(
            IntPtr iceConn,
            IntPtr clientData,
            bool opening,
            IntPtr* watchData
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcDieProc(
            IntPtr smcConn,
            IntPtr clientData
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcInteractProc(
            IntPtr smcConn,
            IntPtr clientData
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcSaveCompleteProc(
            IntPtr smcConn,
            IntPtr clientData
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcSaveYourselfProc(
            IntPtr smcConn,
            IntPtr clientData,
            int saveType,
            bool shutdown,
            int interactStyle,
            bool fast
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcShutdownCancelledProc(
            IntPtr smcConn,
            IntPtr clientData
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        public delegate void SmcErrorHandler(
            IntPtr smcConn,
            bool swap,
            int offendingMinorOpcode,
            nuint offendingSequence,
            int errorClass,
            int severity,
            IntPtr values
        );
    }
}
