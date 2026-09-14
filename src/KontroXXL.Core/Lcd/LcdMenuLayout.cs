namespace KontroXXL.Core.Lcd;

/// <summary>Ana menude yer alabilecek girdiler.</summary>
public enum LcdMenuEntry { Apps, Pools, Shortcuts, NasPower }

/// <summary>
/// Ana menunun o anki icerigi. Faz L1'de eklendi: Linux'ta kisayol tanimli degilse
/// SHORTCUTS satiri menude HIC gorunmemeli, "No Shortcuts" diyen bos bir ekran
/// acmamali.
/// </summary>
/// <remarks>
/// Ekleme GERIYE DONUK UYUMLUDUR: layout verilmeyen her cagri <see cref="Full"/>
/// kullanir, yani Windows uygulamasinin ve mevcut testlerin davranisi birebir aynidir.
/// Numaralandirma ekrandaki sirayla uretildigi ve TIKLAMA da ayni listeden
/// cozuldugu icin, gorunen "3. NAS POWER" ile tiklaninca acilan sey ayrisamaz.
/// </remarks>
public sealed class LcdMenuLayout
{
    /// <summary>Donmus dort ogeli menu.</summary>
    public static readonly LcdMenuLayout Full = new(new[]
    {
        LcdMenuEntry.Apps, LcdMenuEntry.Pools, LcdMenuEntry.Shortcuts, LcdMenuEntry.NasPower,
    });

    public LcdMenuLayout(IReadOnlyList<LcdMenuEntry> entries) => Entries = entries;

    public IReadOnlyList<LcdMenuEntry> Entries { get; }

    public int Count => Entries.Count;

    /// <summary>Sinir disi indeks ilk ogeye duser — cagiran taraf kilitlenmesin.</summary>
    public LcdMenuEntry At(int index) =>
        Count == 0 ? LcdMenuEntry.NasPower : Entries[Math.Clamp(index, 0, Count - 1)];

    /// <summary>O anki liste uzunluklarina gore menuyu kurar.</summary>
    public static LcdMenuLayout For(MenuCounts counts)
    {
        if (counts.Shortcuts > 0) return Full;

        return new LcdMenuLayout(new[]
        {
            LcdMenuEntry.Apps, LcdMenuEntry.Pools, LcdMenuEntry.NasPower,
        });
    }

    /// <summary>LCD'de gorunecek 16 karakterlik satir ("1. NAS APPS").</summary>
    public string Label(int index)
    {
        if (Count == 0) return LcdText.Fit("");
        int i = Math.Clamp(index, 0, Count - 1);
        return LcdText.Fit($"{i + 1}. {Name(Entries[i])}");
    }

    static string Name(LcdMenuEntry entry) => entry switch
    {
        LcdMenuEntry.Apps => "NAS APPS",
        LcdMenuEntry.Pools => "NAS POOLS",
        LcdMenuEntry.Shortcuts => "SHORTCUTS",
        _ => "NAS POWER",
    };
}
