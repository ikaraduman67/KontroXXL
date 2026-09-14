using KontroXXL.Core.Logging;

namespace KontroXXL.Linux.Platform;

/// <summary>
/// Log'u hem dosyaya (donen <see cref="RollingFileLogger"/>) hem standart cikisa yazar.
/// </summary>
/// <remarks>
/// Standart cikis systemd tarafindan journald'a alinir; boylece
/// <c>journalctl --user -u kontroxxl</c> ile canli izlenebilir. Dosya kopyasi ise
/// servis kayitli degilken (elle <c>dotnet run</c>) ve gecmise bakmak icin gerekli.
/// </remarks>
public sealed class ConsoleTeeLog : ILog, IDisposable
{
    readonly ILog _inner;
    readonly LogLevel _consoleLevel;

    public ConsoleTeeLog(ILog inner, LogLevel consoleLevel = LogLevel.Info)
    {
        _inner = inner;
        _consoleLevel = consoleLevel;
    }

    public void Debug(string msg)
    {
        _inner.Debug(msg);
        Echo(LogLevel.Debug, "DBG", msg);
    }

    public void Info(string msg)
    {
        _inner.Info(msg);
        Echo(LogLevel.Info, "INF", msg);
    }

    public void Error(string msg, Exception? ex = null)
    {
        _inner.Error(msg, ex);
        Echo(LogLevel.Error, "ERR", ex is null ? msg : $"{msg} :: {ex.Message}");
    }

    void Echo(LogLevel level, string tag, string msg)
    {
        if (level < _consoleLevel) return;
        try { Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{tag}] {msg}"); }
        catch { /* stdout kapali olabilir; log yazamamak uygulamayi dusurmemeli */ }
    }

    public void Dispose() => (_inner as IDisposable)?.Dispose();
}
