namespace Translator.Models;

/// <summary>Servisten gelen bir çeviri.</summary>
public sealed record CeviriSonucu(
    Dil KaynakDil,
    Dil HedefDil,
    string KaynakMetin,
    string CeviriMetni,
    double? Eslesme,
    IReadOnlyList<Alternatif> Alternatifler,
    TimeSpan Sure)
{
    public DateTime Zaman { get; init; } = DateTime.Now;

    /// <summary>Servisin verdiği eşleşme kalitesi (0–1) yüzde olarak.</summary>
    public string EslesmeMetni => Eslesme is { } e ? $"%{e * 100:0}" : "bilinmiyor";
}

/// <summary>
/// Sözlük kısmı: MyMemory'nin çeviri belleğinde bulunan diğer eşleşmeler
/// (aynı ifadenin farklı çevirileri).
/// </summary>
/// <param name="Metin">Önerilen çeviri.</param>
/// <param name="KaynakSegment">Bellekteki kaynak cümle (girilen metne benzeyen).</param>
/// <param name="Benzerlik">Kaynak cümlenin girilen metne benzerliği (0–1).</param>
/// <param name="MakineCevirisi">Çeviriyi bir insan değil makine çeviri motoru mu üretti?</param>
public sealed record Alternatif(string Metin, string KaynakSegment, double? Benzerlik, bool MakineCevirisi)
{
    public string Aciklama
    {
        get
        {
            var tur = MakineCevirisi ? "makine çevirisi" : "çeviri belleği";
            return Benzerlik is { } b ? $"%{b * 100:0} benzer · {tur} · \"{KaynakSegment}\"" : $"{tur} · \"{KaynakSegment}\"";
        }
    }
}

/// <summary>Geçmişte saklanan (diske yazılan) bir çeviri kaydı.</summary>
public sealed class GecmisKaydi
{
    public DateTime Zaman { get; set; }
    public string KaynakKod { get; set; } = string.Empty;
    public string HedefKod { get; set; } = string.Empty;
    public string KaynakMetin { get; set; } = string.Empty;
    public string CeviriMetni { get; set; } = string.Empty;

    public static GecmisKaydi Olustur(CeviriSonucu sonuc) => new()
    {
        Zaman = sonuc.Zaman,
        KaynakKod = sonuc.KaynakDil.Kod,
        HedefKod = sonuc.HedefDil.Kod,
        KaynakMetin = sonuc.KaynakMetin,
        CeviriMetni = sonuc.CeviriMetni
    };

    private string DilAdi(string kod) => Dil.Bul(kod)?.Ad ?? kod;

    /// <summary>Geçmiş listesindeki başlık satırı.</summary>
    public string Baslik => $"{Zaman:dd.MM HH:mm} · {DilAdi(KaynakKod)} → {DilAdi(HedefKod)}";

    /// <summary>Geçmiş listesindeki özet satırı.</summary>
    public string Ozet => $"{Kisalt(KaynakMetin)}  →  {Kisalt(CeviriMetni)}";

    private static string Kisalt(string metin)
    {
        var tekSatir = metin.ReplaceLineEndings(" ");
        return tekSatir.Length <= 40 ? tekSatir : tekSatir[..40] + "…";
    }
}
