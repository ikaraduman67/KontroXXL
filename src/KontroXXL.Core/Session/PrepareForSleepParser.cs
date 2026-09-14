namespace KontroXXL.Core.Session;

/// <summary>
/// <c>org.freedesktop.login1.Manager.PrepareForSleep</c> sinyalinin tasidigi karar.
/// </summary>
public enum SleepSignal
{
    /// <summary>Satir bu sinyale ait degil ya da okunamadi — hicbir sey yapilmamali.</summary>
    None,

    /// <summary>Sistem uykuya gidiyor (<c>true</c>). Veda yazilip kilit birakilmali.</summary>
    GoingToSleep,

    /// <summary>Sistem uyandi (<c>false</c>). Ekran bastan cizilmeli, kilit geri alinmali.</summary>
    WokeUp,
}

/// <summary>
/// <c>gdbus monitor</c> ciktisindan <c>PrepareForSleep</c> sinyalini okur.
/// </summary>
/// <remarks>
/// <para>
/// Neden ayri bir sinif: Faz L1'de karar <c>line.Contains("true")</c> ile veriliyordu.
/// Bu, sinyalin ARGUMANINA degil SATIRIN TAMAMINA bakar. <c>gdbus monitor</c> satiri
/// gonderenin adini, nesne yolunu ve arayuz adini da tasir; bu alanlarda gecen bir
/// "true"/"false" kelimesi karari sessizce ters cevirebilirdi. Burada yalnizca uye
/// adindan SONRAKI arguman bolumune bakilir ve "true"/"false" TAM KELIME olarak aranir
/// ("construe" icindeki "true" eslesmez).
/// </para>
/// <para>
/// Ikisi birden ya da hicbiri bulunursa <see cref="SleepSignal.None"/> doner: belirsiz
/// bir satir yuzunden LCD'yi yanlis zamanda karartmak, hic tepki vermemekten kotudur.
/// </para>
/// </remarks>
public static class PrepareForSleepParser
{
    const string Member = "PrepareForSleep";

    public static SleepSignal Parse(string? line)
    {
        if (string.IsNullOrEmpty(line)) return SleepSignal.None;

        int at = line!.IndexOf(Member, StringComparison.Ordinal);
        if (at < 0) return SleepSignal.None;

        // Yalnizca uye adindan sonrasi ARGUMAN bolumudur: "(true,)" / "(false,)".
        string args = line.Substring(at + Member.Length);

        bool t = ContainsWord(args, "true");
        bool f = ContainsWord(args, "false");

        if (t == f) return SleepSignal.None;      // ikisi de yok ya da ikisi de var
        return t ? SleepSignal.GoingToSleep : SleepSignal.WokeUp;
    }

    /// <summary>Harf/rakam komsusu olmayan, tam kelime esleme (kucuk/buyuk harf duyarsiz).</summary>
    static bool ContainsWord(string haystack, string word)
    {
        int from = 0;
        while (true)
        {
            int i = haystack.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return false;

            bool leftOk = i == 0 || !IsWordChar(haystack[i - 1]);
            int end = i + word.Length;
            bool rightOk = end >= haystack.Length || !IsWordChar(haystack[end]);

            if (leftOk && rightOk) return true;
            from = i + 1;
        }
    }

    static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
}
