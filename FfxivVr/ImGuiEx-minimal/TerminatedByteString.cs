using System;
using System.Text;

namespace OtterGui.Text;

/// <summary> A null-terminated UTF8 string. </summary>
public readonly struct TerminatedByteString
{
    internal TerminatedByteString(byte[] text)
        => _text = text;

    private readonly byte[] _text;
}
