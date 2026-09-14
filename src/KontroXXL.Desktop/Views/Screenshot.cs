using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace KontroXXL.Desktop.Views;

/// <summary>
/// TESHIS: acik pencereyi PNG'ye yazar.
/// </summary>
/// <remarks>
/// Bu makinede hicbir ekran goruntusu araci yok (<c>gnome-screenshot</c>, <c>grim</c>,
/// <c>import</c>, <c>xwd</c> — hicbiri kurulu degil) ve kurmak sudo ister. Kanit bu
/// yuzden uygulamanin KENDI cizimiyle aliniyor: <see cref="RenderTargetBitmap"/> gercek
/// gorsel agaci rasterlestirir, yani pencerede ne varsa o — servisten gelen CANLI veri dahil.
/// <b>Kompozitor yakalamasi DEGILDIR:</b> pencere dekorasyonu, golge ve tepsi ikonu
/// bu goruntude gorunmez.
/// </remarks>
public static class Screenshot
{
    public static bool Capture(Window window, string path)
    {
        try
        {
            var size = window.ClientSize;
            int w = (int)Math.Max(320, size.Width);
            int h = (int)Math.Max(240, size.Height);

            using var bitmap = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
            bitmap.Render(window);

            string full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            using var stream = File.Create(full);
            bitmap.Save(stream);

            Console.Error.WriteLine($"Ekran goruntusu yazildi: {full} ({w}x{h})");
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Ekran goruntusu alinamadi: " + ex.Message);
            return false;
        }
    }
}
