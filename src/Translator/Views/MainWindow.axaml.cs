using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Translator.Models;
using Translator.Services;

namespace Translator.Views;

public partial class MainWindow : Window
{
    private readonly CeviriServisi _servis;
    private readonly CeviriGecmisi _gecmis = new(Path.Combine(Ayarlar.Klasor, "gecmis.json"));
    private readonly ISesliOkuyucu? _okuyucu;
    private readonly string? _okuyucuHatasi;
    private readonly DispatcherTimer _okumaZamanlayici = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private CancellationTokenSource? _iptal;
    private Dil? _ceviriDili; // CeviriBox'taki metnin dili (sesli okuma bunu kullanır)
    private DateTime _temizleOnayi;

    public MainWindow()
    {
        InitializeComponent();

        KaynakDilBox.ItemsSource = Dil.Liste;
        HedefDilBox.ItemsSource = Dil.Liste;
        KaynakDilBox.SelectedItem = Dil.Bul("en");
        HedefDilBox.SelectedItem = Dil.Bul("tr");

        // Yerel ayarlar (isteğe bağlı e-posta) → servis
        var ayarlar = new Ayarlar();
        try
        {
            ayarlar = Ayarlar.Yukle();
        }
        catch (CeviriException ex)
        {
            ShowMessage(ex.Message, isError: true);
        }
        _servis = new CeviriServisi(ayarlar.Eposta);

        // Geçmiş
        try
        {
            _gecmis.Yukle();
        }
        catch (CeviriException ex)
        {
            ShowMessage(ex.Message, isError: true);
        }
        GecmisList.ItemsSource = _gecmis.Kayitlar;
        GecmisList.SelectionChanged += OnGecmisSecildi;
        _gecmis.Kayitlar.CollectionChanged += (_, _) => GuncelleGecmisBasligi();
        GuncelleGecmisBasligi();

        // Sesli okuma (desteklenmiyorsa düğme kapalı kalır)
        try
        {
            _okuyucu = SesliOkuyucu.Olustur();
        }
        catch (CeviriException ex)
        {
            _okuyucuHatasi = ex.Message;
        }
        _okumaZamanlayici.Tick += (_, _) => GuncelleOkuButonu();

        KaynakMetinBox.TextChanged += (_, _) => UpdateUi();
        CeviriBox.TextChanged += (_, _) => UpdateUi(); // Kopyala / Sesli Oku düğmeleri çeviri varken açık
        // Tünel (tunnel) aşamasında yakalanır; aksi halde çok satırlı TextBox Enter'ı kendisi işler.
        KaynakMetinBox.AddHandler(KeyDownEvent, OnKaynakKeyDown, RoutingStrategies.Tunnel);

        Opened += (_, _) => KaynakMetinBox.Focus();
        Closed += (_, _) =>
        {
            _iptal?.Cancel();
            _okumaZamanlayici.Stop();
            _okuyucu?.Dispose();
            _servis.Dispose();
        };

        UpdateUi();
    }

    private bool Mesgul => _iptal is not null;

    // =====================================================================
    // Çeviri
    // =====================================================================

    private void OnCevirClick(object? sender, RoutedEventArgs e) => _ = CevirAsync();

    private void OnKaynakKeyDown(object? sender, KeyEventArgs e)
    {
        var kisayol = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.Enter && kisayol)
        {
            e.Handled = true;
            _ = CevirAsync();
        }
    }

    private async Task CevirAsync()
    {
        if (Mesgul) return;
        HideMessage();

        if (KaynakDilBox.SelectedItem is not Dil kaynak || HedefDilBox.SelectedItem is not Dil hedef)
        {
            ShowMessage("Kaynak ve hedef dili seçin.", isError: true);
            return;
        }

        _iptal = new CancellationTokenSource();
        Durum("Çevriliyor…", "#F9A825");
        UpdateUi();

        try
        {
            // await sırasında UI iş parçacığı serbesttir: pencere donmaz, İptal düğmesi çalışır.
            var sonuc = await _servis.CevirAsync(KaynakMetinBox.Text ?? string.Empty, kaynak, hedef, _iptal.Token);
            GosterSonuc(sonuc);
            Durum("Hazır", "#2E7D32");

            try
            {
                _gecmis.Ekle(sonuc);
            }
            catch (CeviriException ex)
            {
                ShowMessage(ex.Message, isError: true);
            }
        }
        catch (OperationCanceledException)
        {
            Durum("Hazır", "#2E7D32");
            ShowMessage("Çeviri iptal edildi.", isError: false);
        }
        catch (CeviriException ex)
        {
            Durum("Hata", "#C62828");
            ShowMessage(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            Durum("Hata", "#C62828");
            ShowMessage($"Beklenmeyen hata: {ex.Message}", isError: true);
        }
        finally
        {
            _iptal.Dispose();
            _iptal = null;
            UpdateUi();
        }
    }

    private void OnIptalClick(object? sender, RoutedEventArgs e) => _iptal?.Cancel();

    private void GosterSonuc(CeviriSonucu sonuc)
    {
        CeviriBox.Text = sonuc.CeviriMetni;
        _ceviriDili = sonuc.HedefDil;
        BilgiText.Text = $"Eşleşme: {sonuc.EslesmeMetni} · {sonuc.Sure.TotalMilliseconds:0} ms";

        AlternatifList.ItemsSource = sonuc.Alternatifler;
        AlternatifList.IsVisible = sonuc.Alternatifler.Count > 0;
        AlternatifBosText.IsVisible = sonuc.Alternatifler.Count == 0;
        AlternatifBosText.Text = "Bu metin için çeviri belleğinde başka eşleşme bulunamadı.";
    }

    private void TemizleSonuc()
    {
        CeviriBox.Text = string.Empty;
        _ceviriDili = null;
        BilgiText.Text = string.Empty;
        AlternatifList.ItemsSource = null;
        AlternatifList.IsVisible = false;
        AlternatifBosText.IsVisible = true;
        AlternatifBosText.Text = "Çeviri yapıldığında MyMemory çeviri belleğindeki diğer eşleşmeler burada listelenir.";
    }

    private void OnTemizleClick(object? sender, RoutedEventArgs e)
    {
        HideMessage();
        KaynakMetinBox.Text = string.Empty;
        TemizleSonuc();
        KaynakMetinBox.Focus();
    }

    /// <summary>Dilleri yer değiştirir; çeviri varsa onu yeni kaynak metin yapar.</summary>
    private void OnDegistirClick(object? sender, RoutedEventArgs e)
    {
        (KaynakDilBox.SelectedItem, HedefDilBox.SelectedItem) = (HedefDilBox.SelectedItem, KaynakDilBox.SelectedItem);

        if (!string.IsNullOrWhiteSpace(CeviriBox.Text))
        {
            KaynakMetinBox.Text = CeviriBox.Text;
            TemizleSonuc();
        }
        KaynakMetinBox.Focus();
    }

    private async void OnKopyalaClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(CeviriBox.Text) || Clipboard is null) return;
        try
        {
            await Clipboard.SetTextAsync(CeviriBox.Text);
            ShowMessage("Çeviri panoya kopyalandı.", isError: false);
        }
        catch (Exception ex)
        {
            ShowMessage($"Panoya kopyalanamadı: {ex.Message}", isError: true);
        }
    }

    // =====================================================================
    // Sesli okuma
    // =====================================================================

    private void OnOkuClick(object? sender, RoutedEventArgs e)
    {
        HideMessage();
        if (_okuyucu is null)
        {
            ShowMessage(_okuyucuHatasi ?? "Sesli okuma kullanılamıyor.", isError: true);
            return;
        }

        if (_okuyucu.OkuyorMu)
        {
            _okuyucu.Durdur();
            GuncelleOkuButonu();
            return;
        }

        var metin = CeviriBox.Text;
        var dil = _ceviriDili ?? HedefDilBox.SelectedItem as Dil;
        if (string.IsNullOrWhiteSpace(metin) || dil is null) return;

        try
        {
            _okuyucu.Oku(metin, dil);
            OkuButton.Content = "■ Durdur";
            _okumaZamanlayici.Start();
        }
        catch (CeviriException ex)
        {
            ShowMessage(ex.Message, isError: true);
        }
        catch (Exception ex)
        {
            ShowMessage($"Sesli okuma başlatılamadı: {ex.Message}", isError: true);
        }
    }

    private void GuncelleOkuButonu()
    {
        if (_okuyucu?.OkuyorMu == true) return;
        _okumaZamanlayici.Stop();
        OkuButton.Content = "🔊 Sesli Oku";
    }

    // =====================================================================
    // Geçmiş
    // =====================================================================

    private void OnGecmisSecildi(object? sender, SelectionChangedEventArgs e)
    {
        if (GecmisList.SelectedItem is not GecmisKaydi kayit || Mesgul) return;

        var kaynak = Dil.Bul(kayit.KaynakKod);
        var hedef = Dil.Bul(kayit.HedefKod);
        if (kaynak is not null) KaynakDilBox.SelectedItem = kaynak;
        if (hedef is not null) HedefDilBox.SelectedItem = hedef;

        KaynakMetinBox.Text = kayit.KaynakMetin;
        TemizleSonuc();
        CeviriBox.Text = kayit.CeviriMetni;
        _ceviriDili = hedef;
        BilgiText.Text = $"Geçmişten · {kayit.Zaman:dd.MM.yyyy HH:mm}";
    }

    private void GuncelleGecmisBasligi()
    {
        GecmisBaslik.Text = $"Çeviri Geçmişi ({_gecmis.Kayitlar.Count})";
        UpdateUi();
    }

    private async void OnGecmisKaydetClick(object? sender, RoutedEventArgs e)
    {
        HideMessage();
        if (_gecmis.Kayitlar.Count == 0)
        {
            ShowMessage("Kaydedilecek geçmiş yok.", isError: true);
            return;
        }

        var dosya = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Çeviri geçmişini kaydet",
            SuggestedFileName = $"ceviri_gecmisi_{DateTime.Now:yyyyMMdd_HHmm}.txt",
            DefaultExtension = "txt",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Metin dosyası") { Patterns = new[] { "*.txt" } },
                new FilePickerFileType("CSV (Excel)") { Patterns = new[] { "*.csv" } }
            }
        });
        if (dosya is null) return;

        var csv = dosya.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
        var icerik = csv ? _gecmis.CsvOlarak() : _gecmis.MetinOlarak();
        var kodlama = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true); // BOM: Excel Türkçe karakterleri doğru açar

        try
        {
            var yol = dosya.TryGetLocalPath();
            if (yol is not null)
            {
                await File.WriteAllTextAsync(yol, icerik, kodlama);
            }
            else
            {
                await using var akis = await dosya.OpenWriteAsync();
                await using var yazici = new StreamWriter(akis, kodlama);
                await yazici.WriteAsync(icerik);
            }
            ShowMessage($"{_gecmis.Kayitlar.Count} kayıt kaydedildi: {yol ?? dosya.Name}", isError: false);
        }
        catch (Exception ex)
        {
            ShowMessage($"Dosya kaydedilemedi: {ex.Message}", isError: true);
        }
    }

    /// <summary>Yanlışlıkla silmeyi önlemek için iki tıklama: ilk tıklama onay ister.</summary>
    private void OnGecmisTemizleClick(object? sender, RoutedEventArgs e)
    {
        HideMessage();
        if (DateTime.Now - _temizleOnayi > TimeSpan.FromSeconds(3))
        {
            _temizleOnayi = DateTime.Now;
            GecmisTemizleButton.Content = "Emin misiniz?";
            DispatcherTimer.RunOnce(() => GecmisTemizleButton.Content = "Geçmişi Temizle", TimeSpan.FromSeconds(3));
            return;
        }

        _temizleOnayi = default;
        GecmisTemizleButton.Content = "Geçmişi Temizle";
        try
        {
            _gecmis.Temizle();
            ShowMessage("Çeviri geçmişi temizlendi.", isError: false);
        }
        catch (CeviriException ex)
        {
            ShowMessage(ex.Message, isError: true);
        }
    }

    // =====================================================================
    // Arayüz yardımcıları
    // =====================================================================

    private void UpdateUi()
    {
        var metin = KaynakMetinBox.Text ?? string.Empty;
        var bayt = CeviriServisi.BaytSayisi(metin.Trim());
        var cokUzun = bayt > CeviriServisi.EnFazlaBayt;

        SayacText.Text = $"{bayt} / {CeviriServisi.EnFazlaBayt} bayt";
        SayacText.Foreground = cokUzun ? new SolidColorBrush(Color.Parse("#C62828")) : new SolidColorBrush(Color.Parse("#666"));

        CevirButton.IsEnabled = !Mesgul && !string.IsNullOrWhiteSpace(metin) && !cokUzun;
        IptalButton.IsEnabled = Mesgul;
        IstekProgress.IsVisible = Mesgul;
        KaynakDilBox.IsEnabled = !Mesgul;
        HedefDilBox.IsEnabled = !Mesgul;
        DegistirButton.IsEnabled = !Mesgul;
        TemizleButton.IsEnabled = !Mesgul;
        KopyalaButton.IsEnabled = !string.IsNullOrEmpty(CeviriBox.Text);
        OkuButton.IsEnabled = _okuyucu is not null && !string.IsNullOrWhiteSpace(CeviriBox.Text);
        GecmisKaydetButton.IsEnabled = _gecmis.Kayitlar.Count > 0;
        GecmisTemizleButton.IsEnabled = _gecmis.Kayitlar.Count > 0;
    }

    private void Durum(string metin, string renk)
    {
        StatusText.Text = metin;
        StatusDot.Fill = new SolidColorBrush(Color.Parse(renk));
    }

    private void ShowMessage(string text, bool isError)
    {
        MessageText.Text = text;
        MessageText.Foreground = isError
            ? new SolidColorBrush(Color.Parse("#C62828"))
            : new SolidColorBrush(Color.Parse("#2E7D32"));
        MessageText.IsVisible = true;
    }

    private void HideMessage() => MessageText.IsVisible = false;
}
