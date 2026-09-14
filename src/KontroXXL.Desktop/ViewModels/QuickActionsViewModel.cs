using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>Hizli islemler: NAS gucu, LCD arka isigi, liste tazeleme.</summary>
/// <remarks>
/// NAS guc komutlari ONAY ister. Onay penceresini ViewModel ACMAZ; cagiran taraf bir
/// onay fonksiyonu enjekte eder. Boylece bu sinif Avalonia'ya bagimli olmaz ve
/// "REBOOT gercekten gonderiliyor mu" testle dogrulanabilir.
/// </remarks>
public sealed partial class QuickActionsViewModel : ObservableObject
{
    readonly ICommandSink _sink;
    readonly Action<string> _report;
    readonly Func<string, Task<bool>> _confirm;

    public QuickActionsViewModel(ICommandSink sink, Action<string> report,
                                 Func<string, Task<bool>> confirm)
    {
        _sink = sink;
        _report = report;
        _confirm = confirm;
    }

    [ObservableProperty] string _lcdLine0 = "";
    [ObservableProperty] string _lcdLine1 = "";
    [ObservableProperty] bool _lcdConnected;
    [ObservableProperty] bool _backlight;
    [ObservableProperty] string _serialPort = "";

    public void Apply(LcdState lcd)
    {
        LcdLine0 = lcd.Line0;
        LcdLine1 = lcd.Line1;
        LcdConnected = lcd.Connected;
        Backlight = lcd.Backlight;
        SerialPort = lcd.Port;
    }

    [RelayCommand]
    async Task NasRebootAsync()
    {
        if (!await _confirm("NAS cihazını yeniden başlatmak istiyor musunuz?")) return;
        await PowerAsync("REBOOT");
    }

    [RelayCommand]
    async Task NasShutdownAsync()
    {
        if (!await _confirm("NAS cihazını kapatmak istiyor musunuz?")) return;
        await PowerAsync("SHUTDOWN");
    }

    [RelayCommand]
    async Task LcdOnAsync() => _report((await _sink.SendAsync(IpcProtocol.CmdLcdOn)).Message);

    [RelayCommand]
    async Task LcdOffAsync() => _report((await _sink.SendAsync(IpcProtocol.CmdLcdOff)).Message);

    [RelayCommand]
    async Task RefreshCatalogAsync() =>
        _report((await _sink.SendAsync(IpcProtocol.CmdCatalogRefresh)).Message);

    async Task PowerAsync(string action)
    {
        var ack = await _sink.SendAsync(IpcProtocol.CmdNasPower,
            new Dictionary<string, string> { [IpcProtocol.ArgAction] = action });
        _report(ack.Message);
    }
}
