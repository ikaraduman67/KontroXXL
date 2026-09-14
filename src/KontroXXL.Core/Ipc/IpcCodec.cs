using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace KontroXXL.Core.Ipc;

/// <summary>
/// Satir ↔ mesaj cevirisi. <b>Hicbir metot firlatmaz</b>; cozulemeyen satir null doner.
/// </summary>
/// <remarks>
/// <para>
/// Sozlesme, <c>TruenasClient</c>'inkiyle ayni ruhta: karsi tarafin kotu gunu bu tarafi
/// dusurmemeli. Bozuk ya da tanimadigi bir satir gelirse istemci de sunucu da o satiri
/// ATLAR — baglanti kapanmaz. Bir gun protokol buyudugunde eski bir arayuzun yeni bir
/// servise baglanip cokmemesinin tek sebebi bu.
/// </para>
/// <para>
/// <b>Cerceve guvenligi:</b> protokol satir tabanli, alarm basliklari ise cok satirli
/// olabilir (<c>AlertNotificationPolicy</c> govdeyi <c>Environment.NewLine</c> ile birlestirir).
/// <c>JsonSerializer</c> dizedeki <c>\n</c>'i kacisli yazar, yani kodlanan satirin icinde
/// gercek bir satir sonu bulunmaz. Bu, testle kilitlenmis bir davranistir.
/// </para>
/// </remarks>
public static class IpcCodec
{
    static readonly JsonSerializerOptions Options = new()
    {
        // Turkce harfler kacissiz gecsin: bildirim ve uyari metinleri burada tasiniyor.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,

        // Ileri uyumluluk: yeni bir servis EK alan yollarsa eski arayuz duser degil, atlar.
        // (System.Text.Json'da varsayilan zaten budur; niyet acik olsun diye yaziliyor.)
        PropertyNameCaseInsensitive = false,
        WriteIndented = false,
    };

    /// <summary>Mesaji tek satirlik JSON'a cevirir (sonda satir sonu YOKTUR).</summary>
    public static string Encode(IpcMessage message)
    {
        if (message is null) return "";
        return JsonSerializer.Serialize(message, message.GetType(), Options);
    }

    /// <summary>
    /// Bir satiri cozer. Tanimadigi tip, bozuk JSON, bos satir ya da <c>t</c> alani
    /// olmayan nesne icin <c>null</c> doner.
    /// </summary>
    public static IpcMessage? Decode(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        try
        {
            using var doc = JsonDocument.Parse(line!);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty("t", out var t)) return null;
            if (t.ValueKind != JsonValueKind.String) return null;

            return t.GetString() switch
            {
                IpcProtocol.TypeHello => JsonSerializer.Deserialize<HelloMessage>(line!, Options),
                IpcProtocol.TypeState => JsonSerializer.Deserialize<StateMessage>(line!, Options),
                IpcProtocol.TypeCommand => JsonSerializer.Deserialize<CommandMessage>(line!, Options),
                IpcProtocol.TypeAck => JsonSerializer.Deserialize<AckMessage>(line!, Options),
                _ => null,          // bilinmeyen tip: atla, cokme
            };
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    /// <summary>Satirin bayt uzunlugu sinira siğiyor mu.</summary>
    public static bool FitsLineLimit(string line) =>
        line is not null && Encoding.UTF8.GetByteCount(line) <= IpcProtocol.MaxLineBytes;
}
