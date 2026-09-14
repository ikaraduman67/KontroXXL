using System.Diagnostics;
using KontroXXL.Core.Logging;
using KontroXXL.Core.Shortcuts;
using KontroXXL.Shared.Configuration;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// SHORTCUTS menusundeki bir kaydi calistirir. Windows'ta bu bir
/// <c>ShellExecute</c> idi; Linux'ta karsiligi <c>/bin/sh -c</c>.
/// </summary>
/// <remarks>
/// config.json'daki <c>Path</c> alani burada bir KABUK KOMUTU olarak yorumlanir,
/// <c>Arguments</c> varsa sonuna eklenir. Boylece "flatpak run md.obsidian.Obsidian"
/// gibi tek satirlik komutlar da, duz bir yurutulebilir yolu da calisir.
///
/// Surec KASTEN beklenmez: kisayol bir GUI uygulamasi acabilir ve LCD dongusu
/// onun kapanmasini bekleyemez. Cikis kodu da bu yuzden kontrol edilmez; tek
/// garanti, baslatilamayan bir komutun loga dusmesidir.
/// </remarks>
public sealed class ShellShortcutRunner
{
    readonly ILog _log;

    public ShellShortcutRunner(ILog log) => _log = log;

    public void Run(ShortcutItem? shortcut)
    {
        if (shortcut is null) return;

        // Komutun kurulmasi Core'da (ShortcutCommand, testli); burada yalnizca calistirma var.
        string? command = ShortcutCommand.Build(shortcut.Path, shortcut.Arguments);
        if (command is null)
        {
            _log.Info($"Kisayol '{shortcut.Name}' bos, calistirilmadi.");
            return;
        }

        try
        {
            var psi = new ProcessStartInfo("/bin/sh")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add(command);

            using var p = Process.Start(psi);
            _log.Info($"Kisayol calistirildi: {shortcut.Name} -> {command}");
        }
        catch (Exception ex)
        {
            _log.Error("Kisayol calistirilamadi: " + shortcut.Name, ex);
        }
    }
}
