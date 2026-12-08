using System.Text.Json;

namespace Translator.Services;

/// <summary>
/// Yerel ayar dosyası: <c>~/Library/Application Support/YMH219-Translator/ayarlar.json</c>
/// (Windows: <c>%LOCALAPPDATA%\YMH219-Translator\ayarlar.json</c>).
/// Kişisel bilgiler (e-posta, API anahtarı) kaynak koda yazılmaz, repoya da girmez.
/// <code>{ "Eposta": "ornek@firat.edu.tr" }</code>
/// </summary>
public sealed class Ayarlar
{
    public static string Klasor { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YMH219-Translator");

    public static string Dosya => Path.Combine(Klasor, "ayarlar.json");

    /// <summary>İsteğe bağlı: MyMemory günlük kotasını artırmak için gönderilen e-posta.</summary>
    public string? Eposta { get; set; }

    /// <summary>Ayar dosyasını okur; dosya yoksa varsayılan ayarları döner, bozuksa hata verir.</summary>
    public static Ayarlar Yukle()
    {
        if (!File.Exists(Dosya)) return new Ayarlar();
        try
        {
            return JsonSerializer.Deserialize<Ayarlar>(File.ReadAllText(Dosya)) ?? new Ayarlar();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new CeviriException($"Ayar dosyası okunamadı, varsayılanlar kullanılıyor ({Dosya}): {ex.Message}", ex);
        }
    }
}
