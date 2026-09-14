namespace KontroXXL.Core.Shortcuts;

/// <summary>
/// config.json'daki bir kisayol kaydindan calistirilacak kabuk komutunu kurar.
/// </summary>
/// <remarks>
/// Windows'ta <c>Path</c> bir yurutulebilir, <c>Arguments</c> ayri bir alandi ve ikisi
/// <c>ShellExecute</c>'a verilirdi. Linux'ta karsilik <c>/bin/sh -c &lt;komut&gt;</c>,
/// dolayisiyla ikisi tek bir dizgede birlestirilir. Birlestirme SAF bir fonksiyon
/// oldugu icin Core'da ve testlidir; Linux tarafinda yalnizca surec baslatma kaldi.
/// </remarks>
public static class ShortcutCommand
{
    /// <returns>Calistirilacak komut; kayit bossa <c>null</c>.</returns>
    public static string? Build(string? path, string? arguments)
    {
        string command = (path ?? "").Trim();
        if (command.Length == 0) return null;

        string extra = (arguments ?? "").Trim();
        return extra.Length == 0 ? command : command + " " + extra;
    }
}
