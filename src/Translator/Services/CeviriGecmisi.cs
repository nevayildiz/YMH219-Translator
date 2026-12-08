using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Translator.Models;

namespace Translator.Services;

/// <summary>
/// Çeviri geçmişi: en yeni kayıt en üstte. Her değişiklikte JSON dosyasına yazılır,
/// uygulama yeniden açıldığında geri yüklenir. İstenirse metin veya CSV olarak dışa aktarılır.
/// </summary>
public sealed class CeviriGecmisi
{
    public const int EnFazlaKayit = 200;

    private static readonly JsonSerializerOptions JsonAyarlari = new() { WriteIndented = true };

    private readonly string _dosya;

    /// <summary>Arayüzdeki liste doğrudan bu koleksiyona bağlanır (ekleme/silme otomatik yansır).</summary>
    public ObservableCollection<GecmisKaydi> Kayitlar { get; } = new();

    public CeviriGecmisi(string dosya) => _dosya = dosya;

    public void Yukle()
    {
        if (!File.Exists(_dosya)) return;

        List<GecmisKaydi>? kayitlar;
        try
        {
            kayitlar = JsonSerializer.Deserialize<List<GecmisKaydi>>(File.ReadAllText(_dosya));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new CeviriException($"Kayıtlı çeviri geçmişi okunamadı; boş geçmişle başlanıyor. ({ex.Message})", ex);
        }

        Kayitlar.Clear();
        foreach (var kayit in (kayitlar ?? new List<GecmisKaydi>()).Take(EnFazlaKayit))
            Kayitlar.Add(kayit);
    }

    /// <summary>Çeviriyi geçmişin başına ekler. Aynı çeviri zaten varsa en üste taşınır.</summary>
    public void Ekle(CeviriSonucu sonuc)
    {
        var mevcut = Kayitlar.FirstOrDefault(k =>
            k.KaynakKod == sonuc.KaynakDil.Kod && k.HedefKod == sonuc.HedefDil.Kod &&
            k.KaynakMetin == sonuc.KaynakMetin && k.CeviriMetni == sonuc.CeviriMetni);
        if (mevcut is not null)
            Kayitlar.Remove(mevcut);

        Kayitlar.Insert(0, GecmisKaydi.Olustur(sonuc));
        while (Kayitlar.Count > EnFazlaKayit)
            Kayitlar.RemoveAt(Kayitlar.Count - 1);

        Kaydet();
    }

    public void Temizle()
    {
        Kayitlar.Clear();
        Kaydet();
    }

    private void Kaydet()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_dosya)!);
            File.WriteAllText(_dosya, JsonSerializer.Serialize(Kayitlar.ToList(), JsonAyarlari));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CeviriException($"Çeviri geçmişi diske yazılamadı: {ex.Message}", ex);
        }
    }

    // =====================================================================
    // Dışa aktarma
    // =====================================================================

    /// <summary>Okunabilir düz metin: her kayıt için tarih, diller, kaynak ve çeviri.</summary>
    public string MetinOlarak()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"YMH219 Çeviri Geçmişi · {DateTime.Now:dd.MM.yyyy HH:mm} · {Kayitlar.Count} kayıt");
        sb.AppendLine(new string('=', 60));
        foreach (var k in Kayitlar)
        {
            sb.AppendLine();
            sb.AppendLine($"[{k.Zaman:dd.MM.yyyy HH:mm}] {DilAdi(k.KaynakKod)} → {DilAdi(k.HedefKod)}");
            sb.AppendLine(k.KaynakMetin);
            sb.AppendLine("→ " + k.CeviriMetni);
        }
        return sb.ToString();
    }

    /// <summary>Excel'de açılabilen CSV (noktalı virgül ayraçlı).</summary>
    public string CsvOlarak()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Tarih;Kaynak Dil;Hedef Dil;Kaynak Metin;Çeviri");
        foreach (var k in Kayitlar)
        {
            sb.AppendLine(string.Join(';',
                k.Zaman.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                CsvAlani(DilAdi(k.KaynakKod)),
                CsvAlani(DilAdi(k.HedefKod)),
                CsvAlani(k.KaynakMetin),
                CsvAlani(k.CeviriMetni)));
        }
        return sb.ToString();
    }

    private static string DilAdi(string kod) => Dil.Bul(kod)?.Ad ?? kod;

    private static string CsvAlani(string deger) =>
        deger.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0
            ? "\"" + deger.Replace("\"", "\"\"") + "\""
            : deger;
}
