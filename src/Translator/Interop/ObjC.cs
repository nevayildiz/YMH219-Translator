using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Translator.Interop;

/// <summary>
/// macOS Objective-C çalışma zamanına P/Invoke ile erişim. AVFoundation sınıflarına
/// (AVSpeechSynthesizer) ek bir paket olmadan mesaj göndermek için kullanılır.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    [DllImport(Lib, EntryPoint = "objc_getClass")]
    public static extern IntPtr GetClass(string name);

    [DllImport(Lib, EntryPoint = "sel_registerName")]
    public static extern IntPtr Sel(string name);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern IntPtr SendPtr(IntPtr receiver, IntPtr selector, IntPtr arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern void SendFloat(IntPtr receiver, IntPtr selector, float arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SendBool(IntPtr receiver, IntPtr selector);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    public static extern bool SendBoolInt(IntPtr receiver, IntPtr selector, nint arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nuint SendCount(IntPtr receiver, IntPtr selector);

    [DllImport(Lib, EntryPoint = "objc_autoreleasePoolPush")]
    private static extern IntPtr AutoreleasePoolPush();

    [DllImport(Lib, EntryPoint = "objc_autoreleasePoolPop")]
    private static extern void AutoreleasePoolPop(IntPtr pool);

    /// <summary>C# metnini (autorelease) NSString nesnesine çevirir.</summary>
    public static IntPtr ToNSString(string text)
    {
        var utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try
        {
            return SendPtr(GetClass("NSString"), Sel("stringWithUTF8String:"), utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    /// <summary>NSString nesnesini C# metnine çevirir.</summary>
    public static string FromNSString(IntPtr nsString) =>
        nsString == IntPtr.Zero
            ? string.Empty
            : Marshal.PtrToStringUTF8(Send(nsString, Sel("UTF8String"))) ?? string.Empty;

    /// <summary>Geçici (autorelease) nesnelerin bellekte birikmemesi için kapsam.</summary>
    public readonly struct AutoreleasePool : IDisposable
    {
        private readonly IntPtr _pool;
        public AutoreleasePool() => _pool = AutoreleasePoolPush();
        public void Dispose() => AutoreleasePoolPop(_pool);
    }
}
