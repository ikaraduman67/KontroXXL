namespace KontroXXL.Core.Serial;

/// <summary>
/// Linux'ta hangi seri cihazin acilacagina karar verir. Saf fonksiyon: dosya sistemine
/// DOKUNMAZ, listeler disaridan verilir, boylece testte her kombinasyon kurulabilir.
/// </summary>
/// <remarks>
/// OLCUM (2026-09-14, bu makine): tek by-id girdisi
/// <c>usb-1a86_USB2.0-Serial-if00-port0</c>. Icinde "CH340" METNI YOKTUR — yalnizca
/// QinHeng'in satici kimligi <c>1a86</c> gecer. Dolayisiyla "*CH340*" gibi bir glob
/// burada hicbir zaman eslesmez; kesif satici kimligini ve genel "serial/uart"
/// imzalarini da gormek zorunda.
///
/// by-id yolu ttyUSB0/1'e TERCIH EDILIR: ayni adapter her takildiginda ayni by-id
/// adini alir, ttyUSB numarasi ise takma sirasina gore kayar.
/// </remarks>
public static class SerialPortResolver
{
    static readonly string[] Signatures =
    {
        "ch340", "ch341", "1a86",          // QinHeng (bu makinedeki adapter)
        "arduino",
        "cp210", "silicon_labs",           // Silicon Labs
        "ft232", "ftdi",                   // FTDI
        "pl2303", "prolific",              // Prolific
        "usb-serial", "usb2.0-serial", "usb_serial",
        "uart",
    };

    /// <param name="configured">config.json'daki port; bos birakilabilir.</param>
    /// <param name="byIdPaths"><c>/dev/serial/by-id/*</c> tam yollari.</param>
    /// <param name="ttyDevices"><c>/dev/ttyUSB*</c> ve <c>/dev/ttyACM*</c> tam yollari.</param>
    /// <returns>Acilacak yol, yoksa null.</returns>
    public static string? Resolve(string? configured, IReadOnlyList<string>? byIdPaths, IReadOnlyList<string>? ttyDevices)
    {
        var byId = byIdPaths ?? Array.Empty<string>();
        var ttys = ttyDevices ?? Array.Empty<string>();

        // 1) Kullanicinin acik secimi — ama yalnizca GERCEKTEN VARSA. Olmayan bir porta
        //    sonsuza dek yapismak, kabloyu baska yuvaya takan kullaniciyi kilitlerdi.
        if (!string.IsNullOrWhiteSpace(configured))
        {
            string want = configured!.Trim();
            foreach (string p in ttys) if (string.Equals(p, want, StringComparison.Ordinal)) return p;
            foreach (string p in byId) if (string.Equals(p, want, StringComparison.Ordinal)) return p;
        }

        // 2) Tanidik bir adapterin kararli by-id yolu.
        foreach (string p in byId)
            if (LooksLikeSerialAdapter(p)) return p;

        // 3) Ham cihaz dugumu. ttyUSB (USB-seri kopru) ttyACM'den (CDC-ACM) once gelir:
        //    bizim adapterimiz bir ttyUSB, listeleme alfabetik gelirse ttyACM basa gecerdi.
        string? usb = FirstWith(ttys, "/ttyusb");
        if (usb != null) return usb;

        string? acm = FirstWith(ttys, "/ttyacm");
        if (acm != null) return acm;

        return ttys.Count > 0 ? ttys[0] : null;
    }

    /// <summary>by-id adi bir USB-seri adapterine mi benziyor.</summary>
    public static bool LooksLikeSerialAdapter(string? byIdPath)
    {
        if (string.IsNullOrWhiteSpace(byIdPath)) return false;

        string name = byIdPath!.Replace('\\', '/');
        int slash = name.LastIndexOf('/');
        if (slash >= 0) name = name.Substring(slash + 1);
        name = name.ToLowerInvariant();

        foreach (string sig in Signatures)
            if (name.Contains(sig, StringComparison.Ordinal)) return true;

        return false;
    }

    static string? FirstWith(IReadOnlyList<string> paths, string fragment)
    {
        foreach (string p in paths)
            if (p.Replace('\\', '/').ToLowerInvariant().Contains(fragment, StringComparison.Ordinal))
                return p;
        return null;
    }
}
