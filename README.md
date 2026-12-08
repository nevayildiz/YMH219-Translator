# YMH219-Translator: Çok Dilli Sözlük ve Çeviri Uygulaması

Kullanıcının girdiği metni seçtiği dile çeviren masaüstü uygulaması. Çeviri, ücretsiz ve **anahtarsız**
[MyMemory](https://mymemory.translated.net) çeviri API'sine `HttpClient` ile **asenkron** (`async/await`) istek
gönderilerek yapılır; servisten dönen JSON cevabı `System.Text.Json` ile çözümlenir. İstek sürerken arayüz donmaz,
istek iptal edilebilir. MyMemory'nin çeviri belleğindeki diğer eşleşmeler "sözlük" olarak listelenir.

> **Not (Avalonia):** Föyde Windows Forms istenmektedir. Geliştirme macOS (Apple Silicon) üzerinde yapıldığı için
> hocanın onayıyla Windows Forms yerine aynı olay tabanlı modeli kullanan, çapraz platform **Avalonia UI**
> tercih edildi. TextBox, ComboBox ve Button kontrolleri Windows Forms'takilerle aynı görevi görür.

## Kullanılan Teknolojiler / NuGet Paketleri

| Paket / Bileşen | Sürüm | Kullanım |
|---|---|---|
| .NET 8 / C# 12 | — | Uygulama çatısı |
| `System.Net.Http.HttpClient` | .NET 8 ile gelir | MyMemory API'sine GET isteği |
| `System.Text.Json` | .NET 8 ile gelir | JSON cevabını çözümleme, geçmişi JSON olarak saklama |
| Avalonia UI (`Avalonia`, `.Desktop`, `.Themes.Fluent`, `.Fonts.Inter`) | 11.2.3 | Arayüz |
| `System.Speech` | 8.0.0 | Windows'ta sesli okuma (macOS'ta sistemin AVSpeechSynthesizer'ı kullanılır) |

### API tercihi: MyMemory (anahtarsız)

- İstek: `GET https://api.mymemory.translated.net/get?q=<metin>&langpair=<kaynak>|<hedef>`
- **API anahtarı gerekmez**, bu yüzden repoda gizli bilgi yoktur.
- Bir istekte en fazla **500 bayt** (UTF-8) metin kabul edilir; uygulama sayaçla gösterir ve uzun metni göndermez.
- Anonim kullanımda günlük ücretsiz kota sınırlıdır. Kotayı artırmak için MyMemory'ye isteğe bağlı bir e-posta
  gönderilebilir. Bu e-posta **kaynak koda yazılmaz**, yerel ayar dosyasından okunur (aşağıya bakın) ve
  `.gitignore` ile repo dışında tutulur.

## Proje Yapısı

```
src/Translator/
├── Models/
│   ├── Dil.cs                 # Hazır dil listesi (kod, Türkçe ad, ses kodu)
│   └── CeviriSonucu.cs        # Çeviri sonucu, sözlük alternatifleri, geçmiş kaydı
├── Services/
│   ├── CeviriServisi.cs       # HttpClient + async/await + JSON çözümleme + hata yönetimi
│   ├── CeviriGecmisi.cs       # Geçmiş: JSON'a otomatik kayıt, TXT/CSV dışa aktarma
│   ├── SesliOkuyucu.cs        # Sesli okuma (macOS: AVSpeechSynthesizer, Windows: System.Speech)
│   ├── Ayarlar.cs             # Yerel ayar dosyası (isteğe bağlı e-posta)
│   └── CeviriException.cs     # Kullanıcıya gösterilebilir hata
├── Interop/ObjC.cs            # macOS Objective-C çalışma zamanı köprüsü (sesli okuma için)
└── Views/MainWindow           # Arayüz
```

### Nasıl çalışır?

1. **Doğrulama:** Metin boş mu, 500 baytı aşıyor mu, kaynak ve hedef dil aynı mı kontrol edilir.
2. **İstek:** `CeviriServisi.CevirAsync` adresi `Uri.EscapeDataString` ile kodlayıp `HttpClient.GetAsync` ile
   gönderir. Kullanıcının **İptal** düğmesi ve **15 saniyelik zaman aşımı** tek bir `CancellationToken`'da
   birleştirilir. `await` sırasında arayüz iş parçacığı serbest kaldığı için pencere donmaz.
3. **JSON çözümleme:** Cevap `JsonSerializer.Deserialize` ile `[JsonPropertyName]` etiketli sınıflara
   çevrilir. MyMemory bazı alanları bazen sayı bazen metin gönderdiği için (`"responseStatus": 200` veya `"403"`)
   bu alanlar `JsonElement` olarak okunur. HTML kodlu karakterler (`&#39;` gibi) çözülür.
4. **Sözlük:** Cevaptaki `matches` dizisi (çeviri belleğindeki diğer eşleşmeler) tekilleştirilip benzerliğe göre
   sıralanır ve listelenir.
5. **Hata yönetimi:** Her sorun anlaşılır bir `CeviriException` mesajına çevrilir, uygulama kapanmaz:

| Durum | Kullanıcıya gösterilen |
|---|---|
| İnternet yok (DNS çözümlenemedi) | "Çeviri sunucusunun adresi çözümlenemedi. İnternet bağlantınız yok gibi görünüyor." |
| Sunucuya bağlanılamadı | "Çeviri sunucusuna bağlanılamadı. İnternet bağlantınızı kontrol edin." |
| 15 sn içinde yanıt yok | "Çeviri servisi 15 saniye içinde yanıt vermedi…" |
| HTTP hata kodu | "Çeviri servisi hata döndürdü (HTTP 503 …)" |
| Günlük kota doldu | "MyMemory günlük ücretsiz çeviri kotası doldu…" |
| Servis isteği reddetti | "Çeviri servisi isteği reddetti (kod 403): …" |
| Bozuk JSON | "Çeviri servisinden gelen cevap çözümlenemedi (geçersiz JSON)." |
| Boş / çok uzun metin, aynı dil | İstek gönderilmeden uyarı |
| Kullanıcı iptali | "Çeviri iptal edildi." |

## Kurulum ve Çalıştırma

Gereksinim: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) ve internet bağlantısı.

```bash
git clone https://github.com/nevayildiz/YMH219-Translator.git
cd YMH219-Translator
dotnet run --project src/Translator
```

Rider / Visual Studio ile `YMH219-Translator.sln` açılıp **Translator** projesi çalıştırılır.

**Kullanım:** Kaynak ve hedef dili seçin, metni yazın, **Çevir** düğmesine basın (veya Ctrl/⌘ + Enter).

**İsteğe bağlı ayar dosyası:** Günlük kotayı artırmak için şu dosyayı oluşturun:
- macOS: `~/Library/Application Support/YMH219-Translator/ayarlar.json`
- Windows: `%LOCALAPPDATA%\YMH219-Translator\ayarlar.json`

```json
{ "Eposta": "ornek@firat.edu.tr" }
```

## Temel Özellikler

**Asgari gereksinimler**
- ✅ Kaynak ve hedef dil seçimi, metin girişi
- ✅ API'ye asenkron istek; çeviri arayüzde gösterilir, istek sürerken arayüz donmaz (ilerleme çubuğu + İptal)
- ✅ Anahtarsız MyMemory API'si (tercih ve nedeni yukarıda)
- ✅ Ağ, servis, kota ve JSON hatalarında anlaşılır mesaj; uygulama kapanmaz
- ✅ Çeviri işlemi ayrı bir servis sınıfında: `CeviriServisi`

**İsteğe bağlı geliştirmeler**
- ✅ Çeviri geçmişini tutma ve listeleme (tıklayınca geri yükleme; uygulama kapanınca da saklanır)
- ✅ Geçmişi dosyaya kaydetme (okunabilir `.txt` veya Excel uyumlu `.csv`)
- ✅ Hazır dil listesi (15 dil, Türkçe adlarıyla menü)
- ✅ Çevrilen metni hedef dilin sesiyle sesli okutma
- ➕ Sözlük: MyMemory çeviri belleğindeki diğer çeviriler ve benzerlik oranları
- ➕ Dilleri ve metni yer değiştirme (⇄), panoya kopyalama, bayt sayacı, eşleşme kalitesi ve yanıt süresi

## Ekran Görüntüleri

**Çeviri ve sözlük**: çok satırlı İngilizce metin Türkçeye çevrildi; eşleşme kalitesi ve yanıt süresi sağ altta,
MyMemory çeviri belleğindeki diğer çeviriler "Sözlük" bölümünde, çeviri geçmişi sağda.

![Çeviri](docs/screenshots/ceviri.png)

**Çevrimdışı hata**: Wi-Fi kapalıyken çeviri istendiğinde uygulama donmadan ve kapanmadan bekler, süre dolunca
durum "Hata" olur ve anlaşılır mesaj gösterilir.

![Çevrimdışı hata](docs/screenshots/cevrimdisi-hata.png)

**Sesli okuma**: çeviri hedef dilin (Türkçe) sesiyle okunurken düğme "Durdur"a dönüşür.

![Sesli okuma](docs/screenshots/sesli-okuma.png)

**Farklı dil ve geçmiş**: Türkçe → Korece çeviri, sözlükte birden fazla öneri; geçmişte önceki çeviriler.

![Korece ve geçmiş](docs/screenshots/korece-gecmis.png)

## Bilinen Sınırlamalar / Geliştirme Notları

- MyMemory bir istekte en fazla 500 bayt kabul eder; Türkçe karakterler 2 bayt sayıldığı için bu yaklaşık
  250–500 karaktere denk gelir. Daha uzun metinler cümlelere bölünerek gönderilebilir (yapılmadı).
- Anonim günlük kota sınırlıdır; kota dolunca uygulama uyarı verir.
- macOS'ta Wi-Fi kapatıldığında istek hemen hata vermek yerine bağlantıyı beklediği için çevrimdışı durum
  "15 saniye içinde yanıt vermedi" mesajıyla bildirilir; ağ kartı olmayan / DNS'in hemen düştüğü durumlarda
  "İnternet bağlantınız yok gibi görünüyor" mesajı çıkar.
- Çeviri belleğinden gelen sonuçlar insanlar tarafından girildiği için bazen bağlamdan kopuk olabilir
  (ör. Korece örnekte "Günaydın" için "- 수고가 많군" önerisi); makine çevirisi ile çeviri belleği sözlükte ayrıca belirtilir.
- MyMemory "otomatik dil algılama" desteklemediği için kaynak dil elle seçilir.
- Çeviri kalitesi servise bağlıdır; kısa ve kalıplaşmış ifadelerde çeviri belleği, diğerlerinde makine çevirisi kullanılır.
- Sesli okuma, işletim sisteminde o dil için ses yüklüyse çalışır; yoksa nasıl ekleneceği söylenir.

---

**Öğrenci:** Neva Yıldız · **Numara:** 250541034 · Nesne Tabanlı Programlama (YMH 219)
