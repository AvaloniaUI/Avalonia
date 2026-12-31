using System;
using System.IO;
using Avalonia.NSkia;

namespace Avalonia.Skia
{
    internal static class SkDataHelper
    {
        /// <summary>
        /// Reads the rest of a stream into a new <see cref="SkData"/>.
        /// </summary>
        public static unsafe SkData FromStream(Stream stream)
        {
            if (stream.CanSeek)
            {
                var length = checked((int)(stream.Length - stream.Position));
                var data = SkData.MakeUninitialized((nuint)length)
                           ?? throw new InvalidOperationException("Unable to allocate Skia data");

                try
                {
                    stream.ReadExactly(new Span<byte>((void*)data.WritableData(), length));
                    return data;
                }
                catch
                {
                    data.Dispose();
                    throw;
                }
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);

            return SkData.MakeWithCopy(memory.GetBuffer().AsSpan(0, (int)memory.Length))
                   ?? throw new InvalidOperationException("Unable to allocate Skia data");
        }

        public static unsafe ReadOnlySpan<byte> AsReadOnlySpan(this SkData data) =>
            new((void*)data.Data, checked((int)data.Size));
    }
}
