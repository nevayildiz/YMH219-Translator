using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Speech.Synthesis;
using Translator.Interop;
using Translator.Models;

namespace Translator.Services;

/// <summary>Çevrilen metni seçilen dilin sesiyle okuyan servis.</summary>
public interface ISesliOkuyucu : IDisposable
{
    bool OkuyorMu { get; }

    /// <summary>Metni okumaya başlar (beklemez). Dil için ses yoksa <see cref="CeviriException"/>.</summary>
    void Oku(string metin, Dil dil);

    void Durdur();
}

public static class SesliOkuyucu
{
    /// <summary>İşletim sistemine uygun okuyucuyu oluşturur.</summary>
    public static ISesliOkuyucu Olustur()
    {
        if (OperatingSystem.IsMacOS()) return new MacSesliOkuyucu();
        if (OperatingSystem.IsWindows()) return new WindowsSesliOkuyucu();
        throw new CeviriException("Sesli okuma bu işletim sisteminde desteklenmiyor (yalnızca macOS ve Windows).");
    }
}

/// <summary>
/// macOS: AVFoundation'ın AVSpeechSynthesizer sınıfı (Objective-C çalışma zamanı üzerinden P/Invoke).
/// Tüm çağrılar UI (ana) iş parçacığından yapılmalıdır.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacSesliOkuyucu : ISesliOkuyucu
{
    private const string AVFoundation = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    private const nint HemenDurdur = 0; // AVSpeechBoundaryImmediate

    private IntPtr _sentezleyici;

    public MacSesliOkuyucu()
    {
        try
        {
            NativeLibrary.Load(AVFoundation);
        }
        catch (Exception ex)
        {
            throw new CeviriException("AVFoundation yüklenemedi; sesli okuma kullanılamıyor.", ex);
        }

        var sinif = ObjC.GetClass("AVSpeechSynthesizer");
        if (sinif == IntPtr.Zero)
            throw new CeviriException("Bu macOS sürümünde AVSpeechSynthesizer bulunamadı.");

        _sentezleyici = ObjC.Send(ObjC.Send(sinif, ObjC.Sel("alloc")), ObjC.Sel("init"));
        if (_sentezleyici == IntPtr.Zero)
            throw new CeviriException("Sesli okuma motoru başlatılamadı.");
    }

    public bool OkuyorMu =>
        _sentezleyici != IntPtr.Zero && ObjC.SendBool(_sentezleyici, ObjC.Sel("isSpeaking"));

    public void Oku(string metin, Dil dil)
    {
        if (_sentezleyici == IntPtr.Zero) throw new ObjectDisposedException(nameof(MacSesliOkuyucu));
        Durdur();

        using var havuz = new ObjC.AutoreleasePool();

        // Dile uygun sistem sesi: [AVSpeechSynthesisVoice voiceWithLanguage:@"tr-TR"]
        var ses = ObjC.SendPtr(ObjC.GetClass("AVSpeechSynthesisVoice"),
            ObjC.Sel("voiceWithLanguage:"), ObjC.ToNSString(dil.SesKodu));
        if (ses == IntPtr.Zero)
            throw new CeviriException(
                $"Sistemde {dil.Ad} okuma sesi yüklü değil. Sistem Ayarları › Erişilebilirlik › Seslendirilen İçerik bölümünden ekleyebilirsiniz.");

        var ifade = ObjC.SendPtr(ObjC.GetClass("AVSpeechUtterance"),
            ObjC.Sel("speechUtteranceWithString:"), ObjC.ToNSString(metin));
        if (ifade == IntPtr.Zero)
            throw new CeviriException("Okunacak metin hazırlanamadı.");

        ObjC.SendPtr(ifade, ObjC.Sel("setVoice:"), ses);
        ObjC.SendPtr(_sentezleyici, ObjC.Sel("speakUtterance:"), ifade);
    }

    public void Durdur()
    {
        if (_sentezleyici == IntPtr.Zero) return;
        ObjC.SendBoolInt(_sentezleyici, ObjC.Sel("stopSpeakingAtBoundary:"), HemenDurdur);
    }

    public void Dispose()
    {
        if (_sentezleyici == IntPtr.Zero) return;
        Durdur();
        ObjC.Send(_sentezleyici, ObjC.Sel("release"));
        _sentezleyici = IntPtr.Zero;
    }
}

/// <summary>Windows: System.Speech (SpeechSynthesizer); dile uygun yüklü ses seçilir.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSesliOkuyucu : ISesliOkuyucu
{
    private readonly SpeechSynthesizer _sentezleyici = new();

    public WindowsSesliOkuyucu() => _sentezleyici.SetOutputToDefaultAudioDevice();

    public bool OkuyorMu => _sentezleyici.State == SynthesizerState.Speaking;

    public void Oku(string metin, Dil dil)
    {
        Durdur();
        var dilOneki = dil.SesKodu.Split('-')[0];
        var ses = _sentezleyici.GetInstalledVoices()
            .Where(v => v.Enabled)
            .FirstOrDefault(v => v.VoiceInfo.Culture.Name.StartsWith(dilOneki, StringComparison.OrdinalIgnoreCase));
        if (ses is null)
            throw new CeviriException($"Sistemde {dil.Ad} okuma sesi yüklü değil (Ayarlar › Zaman ve dil › Konuşma).");

        _sentezleyici.SelectVoice(ses.VoiceInfo.Name);
        _sentezleyici.SpeakAsync(metin);
    }

    public void Durdur() => _sentezleyici.SpeakAsyncCancelAll();

    public void Dispose()
    {
        Durdur();
        _sentezleyici.Dispose();
    }
}
