using System;
using System.Runtime.InteropServices;

namespace Avalonia.Platform.Internal;

/// <summary>
/// libc functions with an off_t argument, that has a different size depending on the C library.
/// </summary>
/// <remarks>
/// off_t has the size of a pointer on 64-bit platforms. On 32-bit platforms, it's 32 bits wide
/// with glibc (unless _FILE_OFFSET_BITS=64 is defined, which makes mmap() an alias of mmap64()),
/// but always 64 bits wide with musl, which doesn't export the *64() functions. Passing an off_t
/// of the wrong size shifts the next arguments, and the functions then fail with EINVAL.
///
/// Runtime marshalling is disabled, so errno must be read with Marshal.GetLastSystemError().
/// </remarks>
internal static class UnixLargeFileMethods
{
    [DllImport("libc", EntryPoint = "mmap")]
    private static extern IntPtr mmap_native(IntPtr addr, IntPtr length, int prot, int flags, int fd, IntPtr offset);

    [DllImport("libc", EntryPoint = "mmap64")]
    private static extern IntPtr mmap64_native(IntPtr addr, IntPtr length, int prot, int flags, int fd, long offset);

    [DllImport("libc", EntryPoint = "mmap")]
    private static extern IntPtr mmap_off64_native(IntPtr addr, IntPtr length, int prot, int flags, int fd, long offset);

    [DllImport("libc", EntryPoint = "ftruncate")]
    private static extern int ftruncate_native(int fd, IntPtr length);

    [DllImport("libc", EntryPoint = "ftruncate64")]
    private static extern int ftruncate64_native(int fd, long length);

    [DllImport("libc", EntryPoint = "ftruncate")]
    private static extern int ftruncate_off64_native(int fd, long length);

    private static bool s_noMmap64;
    private static bool s_noFtruncate64;

    public static IntPtr mmap(IntPtr addr, IntPtr length, int prot, int flags, int fd, long offset)
    {
        if (IntPtr.Size == 8)
            return mmap_native(addr, length, prot, flags, fd, new IntPtr(offset));

        if (!s_noMmap64)
        {
            try
            {
                return mmap64_native(addr, length, prot, flags, fd, offset);
            }
            catch (EntryPointNotFoundException)
            {
                // musl: off_t is 64 bits wide
                s_noMmap64 = true;
            }
        }

        return mmap_off64_native(addr, length, prot, flags, fd, offset);
    }

    public static int ftruncate(int fd, long length)
    {
        if (IntPtr.Size == 8)
            return ftruncate_native(fd, new IntPtr(length));

        if (!s_noFtruncate64)
        {
            try
            {
                return ftruncate64_native(fd, length);
            }
            catch (EntryPointNotFoundException)
            {
                // musl: off_t is 64 bits wide
                s_noFtruncate64 = true;
            }
        }

        return ftruncate_off64_native(fd, length);
    }
}
