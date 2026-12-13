Add-Type @"
using System;
using System.IO;
using System.Runtime.InteropServices;

[ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ID3DBlob {
    [PreserveSig] IntPtr GetBufferPointer();
    [PreserveSig] UIntPtr GetBufferSize();
}

public static class Hlsl {
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Unicode)]
    static extern int D3DCompileFromFile(string file, IntPtr defines, IntPtr include,
        [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target,
        uint flags1, uint flags2, out ID3DBlob code, out ID3DBlob errors);

    static byte[] Bytes(ID3DBlob b) {
        var data = new byte[(int)b.GetBufferSize()];
        Marshal.Copy(b.GetBufferPointer(), data, 0, data.Length);
        return data;
    }

    public static void Compile(string src, string dst, string target) {
        ID3DBlob code, errors;
        int hr = D3DCompileFromFile(src, IntPtr.Zero, IntPtr.Zero, "main", target, 0, 0, out code, out errors);
        if (hr < 0) throw new Exception(errors != null ? System.Text.Encoding.ASCII.GetString(Bytes(errors)) : "HRESULT 0x" + hr.ToString("X8"));
        File.WriteAllBytes(dst, Bytes(code));
    }
}
"@

[Hlsl]::Compile("$PSScriptRoot\PixelShader.hlsl", "$PSScriptRoot\PixelShader.cso", "ps_5_0")