namespace Translator.Models;

/// <summary>
/// Çeviride seçilebilen bir dil.
/// </summary>
/// <param name="Kod">MyMemory'nin beklediği ISO 639-1 kodu (ör. "tr", "en", "zh-CN").</param>
/// <param name="Ad">Arayüzde görünen Türkçe adı.</param>
/// <param name="SesKodu">Sesli okumada kullanılan BCP-47 kodu (ör. "tr-TR").</param>
public sealed record Dil(string Kod, string Ad, string SesKodu)
{
    /// <summary>Hazır dil listesi (menü). Türkçe ve İngilizce başta, diğerleri ada göre.</summary>
    public static IReadOnlyList<Dil> Liste { get; } = new[]
    {
        new Dil("tr", "Türkçe", "tr-TR"),
        new Dil("en", "İngilizce", "en-US"),
        new Dil("de", "Almanca", "de-DE"),
        new Dil("ar", "Arapça", "ar-SA"),
        new Dil("az", "Azerbaycanca", "az-AZ"),
        new Dil("zh-CN", "Çince (Basitleştirilmiş)", "zh-CN"),
        new Dil("nl", "Felemenkçe", "nl-NL"),
        new Dil("fr", "Fransızca", "fr-FR"),
        new Dil("ko", "Korece", "ko-KR"),
        new Dil("es", "İspanyolca", "es-ES"),
        new Dil("it", "İtalyanca", "it-IT"),
        new Dil("ja", "Japonca", "ja-JP"),
        new Dil("pt", "Portekizce", "pt-PT"),
        new Dil("ru", "Rusça", "ru-RU"),
        new Dil("el", "Yunanca", "el-GR")
    };

    /// <summary>Koda göre dili bulur; bilinmeyen kod için null.</summary>
    public static Dil? Bul(string? kod) =>
        Liste.FirstOrDefault(d => string.Equals(d.Kod, kod, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Ad;
}
