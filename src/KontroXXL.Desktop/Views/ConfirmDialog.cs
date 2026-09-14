using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace KontroXXL.Desktop.Views;

/// <summary>
/// Yikici komutlar icin evet/hayir penceresi (NAS yeniden baslat / kapat).
/// </summary>
/// <remarks>
/// Elle kuruluyor cunku Avalonia'nin kendi mesaj kutusu yok ve tek bir dialog icin
/// ucuncu bir NuGet paketi getirmek gereksiz. ViewModel bu sinifi TANIMAZ: onay
/// <c>Func&lt;string, Task&lt;bool&gt;&gt;</c> olarak enjekte edilir.
/// </remarks>
public static class ConfirmDialog
{
    public static async Task<bool> ShowAsync(Window owner, string question)
    {
        bool answer = false;

        var yes = new Button { Content = "Evet", MinWidth = 90, Background = new SolidColorBrush(Color.FromRgb(0x3C, 0x14, 0x14)) };
        var no = new Button { Content = "Hayır", MinWidth = 90, IsDefault = true };

        var dialog = new Window
        {
            Title = "KontroXXL",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x1C)),
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 18,
                Children =
                {
                    new TextBlock
                    {
                        Text = question,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = Brushes.White,
                        FontSize = 14,
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 10,
                        Children = { no, yes },
                    },
                },
            },
        };

        yes.Click += (_, _) => { answer = true; dialog.Close(); };
        no.Click += (_, _) => { answer = false; dialog.Close(); };

        await dialog.ShowDialog(owner);
        return answer;
    }
}
