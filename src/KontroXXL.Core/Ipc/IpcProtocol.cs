namespace KontroXXL.Core.Ipc;

/// <summary>
/// Servis ile masaustu arayuzu arasindaki yerel protokolun sabitleri.
/// </summary>
/// <remarks>
/// <para>
/// <b>Neden bir protokol var:</b> iki surec ayni seri portu acamaz. LCD'nin sahibi
/// servistir ve oyle kalir; arayuz porta HIC dokunmaz, dunyayi buradan ogrenir ve
/// komutlarini buradan gonderir. Ayni gerekce <c>config.json</c> icin de gecerli:
/// tek yazici servistir, arayuz <c>config.set</c> komutu gonderir.
/// </para>
/// <para>
/// <b>Tasima:</b> <c>$XDG_RUNTIME_DIR/kontroxxl.sock</c> uzerinde bir AF_UNIX stream
/// soketi. Ag soketi YOK: veri makineyi terk etmez ve <c>XDG_RUNTIME_DIR</c> zaten
/// yalnizca kullaniciya acik (0700).
/// </para>
/// <para>
/// <b>Cerceveleme:</b> satir basina bir JSON nesnesi. Metin alanlari (alarm basliklari)
/// satir sonu icerebildigi icin kodlayici <c>\n</c>'i kacisli yazar — cerceve bu yuzden
/// bozulmaz, bkz. <see cref="IpcCodec"/> testleri.
/// </para>
/// </remarks>
public static class IpcProtocol
{
    /// <summary>Protokol surumu. Uyumsuz bir degisiklikte artar.</summary>
    public const int Version = 1;

    /// <summary><c>$XDG_RUNTIME_DIR</c> altindaki soket dosyasinin adi.</summary>
    public const string SocketName = "kontroxxl.sock";

    /// <summary>
    /// Kabul edilen en uzun satir. Bir istemci sonsuz uzunlukta bir satir yollayarak
    /// servisin bellegini doldurmasin diye var; asilirsa BAGLANTI kapatilir, servis degil.
    /// </summary>
    public const int MaxLineBytes = 256 * 1024;

    // --- Mesaj tipleri (ayirici alan: "t") ---
    public const string TypeHello = "hello";
    public const string TypeState = "state";
    public const string TypeCommand = "cmd";
    public const string TypeAck = "ack";

    // --- Komut adlari ---
    public const string CmdCatalogRefresh = "catalog.refresh";
    public const string CmdAppStart = "app.start";
    public const string CmdAppStop = "app.stop";
    public const string CmdAppRestart = "app.restart";
    public const string CmdNasPower = "nas.power";
    public const string CmdLcdOn = "lcd.on";
    public const string CmdLcdOff = "lcd.off";
    public const string CmdConfigReload = "config.reload";
    public const string CmdConfigSet = "config.set";
    public const string CmdConfigSetApiKey = "config.setApiKey";

    // --- Sik kullanilan arguman anahtarlari ---
    public const string ArgName = "name";
    public const string ArgAction = "action";
    public const string ArgKey = "key";
}
