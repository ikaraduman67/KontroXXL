using System.Diagnostics;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// Kisa omurlu bir yardimci komutu calistirip standart cikisini dondurur.
/// </summary>
/// <remarks>
/// Zaman asimi ZORUNLU: <c>nvidia-smi</c> surucu yeniden yuklenirken dakikalarca
/// asili kalabilir. Asili kalan bir cagri telemetri dongusunu kilitler ve LCD donar.
/// Bu yuzden sure dolunca surec OLDURULUR ve cagri bos deger dondurur.
/// </remarks>
public static class ProcessRunner
{
    public static string? Run(string fileName, string arguments, int timeoutMs = 2000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var p = Process.Start(psi);
            if (p is null) return null;

            // Cikisi OKUMADAN once WaitForExit cagirmak, cikti boru tamponunu
            // doldurdugunda kilitlenir. Once oku, sonra bekle.
            string stdout = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            return p.ExitCode == 0 ? stdout : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Argumanlari TEK TEK verir (kabuk tirnaklama yok). Kullanicidan gelen metin
    /// (alarm basligi gibi) bir komut satirina gomulecekse bu asiri yuklemeyi kullanin:
    /// <c>Arguments</c> dizesi bosluk ve tirnaga gore bolunur, <c>ArgumentList</c>
    /// bolunmez — yani metin icindeki tirnak ya da <c>--option</c> benzeri bir parca
    /// arguman sinirini kaydiramaz.
    /// </summary>
    public static string? Run(string fileName, IEnumerable<string> arguments, int timeoutMs = 2000)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string a in arguments) psi.ArgumentList.Add(a);

            using var p = Process.Start(psi);
            if (p is null) return null;

            string stdout = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            return p.ExitCode == 0 ? stdout : null;
        }
        catch { return null; }
    }

    /// <summary>PATH uzerinde bir komut var mi.</summary>
    public static bool Exists(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path)) return false;

        foreach (string dir in path.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            try { if (File.Exists(Path.Combine(dir, fileName))) return true; }
            catch { }
        }
        return false;
    }
}
