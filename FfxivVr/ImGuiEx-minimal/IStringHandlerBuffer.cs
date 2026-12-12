using System;
using System.Runtime.CompilerServices;
using System.Text;

namespace OtterGui.Text.HelperObjects;

public interface IStringHandlerBuffer
{
    public static abstract int Size { get; }
    public static abstract unsafe byte* Buffer { get; }
    public static abstract Span<byte> Span { get; }
    public static abstract unsafe bool Write(ReadOnlySpan<char> text, out byte* end);

    [MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.AggressiveInlining)]
    public static unsafe bool Write<T>(ReadOnlySpan<char> text, out byte* end) where T : IStringHandlerBuffer
    {
        if (Encoding.UTF8.TryGetBytes(text, T.Span, out var written))
        {
            if (written < T.Size)
                T.Buffer[written] = 0;
            end = T.Buffer + written;
            return true;
        }

        T.Buffer[0] = 0;
        end = T.Buffer;
        return false;
    }
}
