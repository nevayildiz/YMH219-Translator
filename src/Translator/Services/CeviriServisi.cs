using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Translator.Models;

namespace Translator.Services;

/// <summary>
/// MyMemory çeviri API'sine (anahtarsız, ücretsiz) HttpClient ile asenkron istek atar ve
/// dönen JSON cevabını <see cref="CeviriSonucu"/> nesnesine çevirir.
///
/// İstek: GET https://api.mymemory.translated.net/get?q=METİN&amp;langpair=en|tr
/// </summary>
public sealed class CeviriServisi : IDisposable
{
    private const string ApiAdresi = "https://api.mymemory.translated.net/get";

    /// <summary>MyMemory'nin kabul ettiği en uzun metin (UTF-8 bayt).</summary>
    public const int EnFazlaBayt = 500;

    private static readonly TimeSpan ZamanAsimi = TimeSpan.FromSeconds(15);
    private const int EnFazlaAlternatif = 8;

    private readonly HttpClient _http;
    private readonly string? _eposta;

    /// <param name="eposta">
    /// İsteğe bağlı: MyMemory'ye "de" parametresiyle gönderilen e-posta; günlük ücretsiz kotayı artırır.
    /// Kaynak koda yazılmaz, yerel ayar dosyasından okunur (bkz. <see cref="Ayarlar"/>).
    /// </param>
    public CeviriServisi(string? eposta = null)
    {
        _eposta = string.IsNullOrWhiteSpace(eposta) ? null : eposta.Trim();
        _http = new HttpClient
        {
            // Zaman aşımı istek başına CancellationToken ile uygulanır (iptal ile ayırt edebilmek için).
            Timeout = Timeout.InfiniteTimeSpan
        };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("YMH219-Translator", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>Metnin MyMemory sınırına göre uzunluğu (UTF-8 bayt).</summary>
    public static int BaytSayisi(string metin) => Encoding.UTF8.GetByteCount(metin);

    /// <summary>
    /// Metni çevirir. Kullanıcı <paramref name="iptal"/> ile iptal ederse <see cref="OperationCanceledException"/>,
    /// diğer tüm sorunlarda anlaşılır mesajlı <see cref="CeviriException"/> fırlatır.
    /// </summary>
    public async Task<CeviriSonucu> CevirAsync(string metin, Dil kaynak, Dil hedef, CancellationToken iptal = default)
    {
        metin = metin.Trim();
        Dogrula(metin, kaynak, hedef);

        var adres = $"{ApiAdresi}?q={Uri.EscapeDataString(metin)}" +
                    $"&langpair={Uri.EscapeDataString($"{kaynak.Kod}|{hedef.Kod}")}";
        if (_eposta is not null)
            adres += $"&de={Uri.EscapeDataString(_eposta)}";

        // Kullanıcının iptali ve zaman aşımı tek bir token'da birleştirilir.
        using var zamanAsimi = CancellationTokenSource.CreateLinkedTokenSource(iptal);
        zamanAsimi.CancelAfter(ZamanAsimi);

        var kronometre = Stopwatch.StartNew();
        string json;
        try
        {
            using var cevap = await _http.GetAsync(adres, zamanAsimi.Token);

            if (cevap.StatusCode == HttpStatusCode.TooManyRequests)
                throw KotaHatasi();
            if (!cevap.IsSuccessStatusCode)
                throw new CeviriException(
                    $"Çeviri servisi hata döndürdü (HTTP {(int)cevap.StatusCode} {cevap.ReasonPhrase}). Biraz sonra tekrar deneyin.");

            json = await cevap.Content.ReadAsStringAsync(zamanAsimi.Token);
        }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested)
        {
            throw; // Kullanıcı iptal etti: arayüz bunu hata olarak değil "iptal edildi" olarak gösterir.
        }
        catch (OperationCanceledException ex)
        {
            throw new CeviriException(
                $"Çeviri servisi {ZamanAsimi.TotalSeconds:0} saniye içinde yanıt vermedi. Bağlantınızı kontrol edip tekrar deneyin.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new CeviriException(BaglantiHatasiMesaji(ex), ex);
        }
        kronometre.Stop();

        return Cozumle(json, metin, kaynak, hedef, kronometre.Elapsed);
    }

    private static void Dogrula(string metin, Dil kaynak, Dil hedef)
    {
        if (metin.Length == 0)
            throw new CeviriException("Çevrilecek bir metin yazın.");
        if (kaynak.Kod == hedef.Kod)
            throw new CeviriException("Kaynak ve hedef dil aynı olamaz.");
        var bayt = BaytSayisi(metin);
        if (bayt > EnFazlaBayt)
            throw new CeviriException(
                $"Metin çok uzun: {bayt} bayt. MyMemory en fazla {EnFazlaBayt} bayt kabul ediyor; metni kısaltın.");
    }

    private static string BaglantiHatasiMesaji(HttpRequestException ex) => ex.HttpRequestError switch
    {
        HttpRequestError.NameResolutionError =>
            "Çeviri sunucusunun adresi çözümlenemedi. İnternet bağlantınız yok gibi görünüyor.",
        HttpRequestError.ConnectionError =>
            "Çeviri sunucusuna bağlanılamadı. İnternet bağlantınızı kontrol edin.",
        HttpRequestError.SecureConnectionError =>
            "Çeviri sunucusuyla güvenli (HTTPS) bağlantı kurulamadı.",
        _ => $"Çeviri servisine ulaşılamadı: {ex.Message}"
    };

    private static CeviriException KotaHatasi() => new(
        "MyMemory günlük ücretsiz çeviri kotası doldu. Yarın tekrar deneyin veya ayar dosyasına " +
        "e-posta adresinizi ekleyerek kotayı artırın (README'ye bakın).");

    // =====================================================================
    // JSON çözümleme
    // =====================================================================

    /// <summary>
    /// MyMemory cevabını çözümler. Servis bazı alanları bazen sayı bazen metin olarak gönderdiği için
    /// (ör. "responseStatus": 200 veya "403") bu alanlar <see cref="JsonElement"/> olarak okunur.
    /// </summary>
    internal static CeviriSonucu Cozumle(string json, string metin, Dil kaynak, Dil hedef, TimeSpan sure)
    {
        MyMemoryCevabi? cevap;
        try
        {
            cevap = JsonSerializer.Deserialize<MyMemoryCevabi>(json);
        }
        catch (JsonException ex)
        {
            throw new CeviriException("Çeviri servisinden gelen cevap çözümlenemedi (geçersiz JSON).", ex);
        }

        if (cevap?.ResponseData is null)
            throw new CeviriException("Çeviri servisinden beklenmeyen bir cevap geldi (responseData yok).");

        var durum = SayiOku(cevap.ResponseStatus) ?? 200;
        var ceviri = WebUtility.HtmlDecode(cevap.ResponseData.TranslatedText ?? string.Empty).Trim();

        if (cevap.QuotaFinished == true || durum == 429 ||
            ceviri.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
            throw KotaHatasi();

        if (durum != 200)
        {
            var detay = MetinOku(cevap.ResponseDetails);
            throw new CeviriException(
                $"Çeviri servisi isteği reddetti (kod {durum}): {(string.IsNullOrWhiteSpace(detay) ? ceviri : detay)}");
        }

        if (ceviri.Length == 0)
            throw new CeviriException("Çeviri servisi boş bir çeviri döndürdü.");

        var alternatifler = EslesmeleriOku(cevap.Matches)
            .Select(m => new Alternatif(
                Metin: WebUtility.HtmlDecode(m.Translation ?? string.Empty).Trim(),
                KaynakSegment: WebUtility.HtmlDecode(m.Segment ?? string.Empty).Trim(),
                Benzerlik: SayiOku(m.Match),
                MakineCevirisi: (m.CreatedBy ?? string.Empty).StartsWith("MT", StringComparison.OrdinalIgnoreCase)))
            .Where(a => a.Metin.Length > 0)
            .GroupBy(a => a.Metin, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => g.OrderByDescending(a => a.Benzerlik ?? 0).First())
            .OrderByDescending(a => a.Benzerlik ?? 0)
            .Take(EnFazlaAlternatif)
            .ToList();

        return new CeviriSonucu(kaynak, hedef, metin, ceviri, SayiOku(cevap.ResponseData.Match), alternatifler, sure);
    }

    /// <summary>
    /// "matches" normalde bir dizidir; hata cevaplarında boş metin ("") gelebildiği için ayrıca kontrol edilir.
    /// </summary>
    private static List<MyMemoryEslesme> EslesmeleriOku(JsonElement matches)
    {
        if (matches.ValueKind != JsonValueKind.Array) return new List<MyMemoryEslesme>();
        try
        {
            return matches.Deserialize<List<MyMemoryEslesme>>() ?? new List<MyMemoryEslesme>();
        }
        catch (JsonException)
        {
            return new List<MyMemoryEslesme>(); // Alternatifler isteğe bağlı; ana çeviriyi engellemesin.
        }
    }

    /// <summary>Sayı ya da sayı içeren metin olan bir JSON değerini okur.</summary>
    private static double? SayiOku(JsonElement deger) => deger.ValueKind switch
    {
        JsonValueKind.Number => deger.GetDouble(),
        JsonValueKind.String when double.TryParse(deger.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null
    };

    private static string? MetinOku(JsonElement deger) => deger.ValueKind switch
    {
        JsonValueKind.String => deger.GetString(),
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        _ => deger.ToString()
    };

    public void Dispose() => _http.Dispose();

    // MyMemory cevabının yalnızca kullanılan alanları (JSON alan adları birebir).
    private sealed class MyMemoryCevabi
    {
        [JsonPropertyName("responseData")] public MyMemoryVeri? ResponseData { get; set; }
        [JsonPropertyName("responseStatus")] public JsonElement ResponseStatus { get; set; }
        [JsonPropertyName("responseDetails")] public JsonElement ResponseDetails { get; set; }
        [JsonPropertyName("quotaFinished")] public bool? QuotaFinished { get; set; }
        [JsonPropertyName("matches")] public JsonElement Matches { get; set; }
    }

    private sealed class MyMemoryVeri
    {
        [JsonPropertyName("translatedText")] public string? TranslatedText { get; set; }
        [JsonPropertyName("match")] public JsonElement Match { get; set; }
    }

    private sealed class MyMemoryEslesme
    {
        [JsonPropertyName("segment")] public string? Segment { get; set; }
        [JsonPropertyName("translation")] public string? Translation { get; set; }
        [JsonPropertyName("match")] public JsonElement Match { get; set; }
        [JsonPropertyName("created-by")] public string? CreatedBy { get; set; }
    }
}
