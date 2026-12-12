using System;
using System.Runtime.CompilerServices;

namespace OtterGui.Text.HelperObjects;

/// <summary>
/// Exception thrown when the formatter encounters an error while trying to format,
/// or if the supplied format results in text longer than the static buffers allow.
/// </summary>
public class ImUtf8FormatException() : Exception("Could not format UTF8 String.");

public static class ImTextExtensions
{
     /// <summary> Return the formatted span of a text handler or throw if you can not. </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static ReadOnlySpan<byte> Span<T>(this ref Utf8StringHandler<T> text) where T : IStringHandlerBuffer
        => text.GetSpan(out var span) ? span : throw new ImUtf8FormatException();

     /// <summary> Return the transcoded span of the text or throw if you can not. </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    internal static unsafe ReadOnlySpan<byte> Span<T>(this ReadOnlySpan<char> text) where T : IStringHandlerBuffer
        => T.Write(text, out var end) ? new ReadOnlySpan<byte>(T.Buffer, (int)(end - T.Buffer)) : throw new ImUtf8FormatException();
}
