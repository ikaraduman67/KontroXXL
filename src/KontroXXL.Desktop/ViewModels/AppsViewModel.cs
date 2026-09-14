using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KontroXXL.Core.Ipc;
using KontroXXL.Desktop.Services;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>NAS uygulamalari: listele, baslat, durdur, yeniden baslat.</summary>
public sealed partial class AppsViewModel : ObservableObject
{
    readonly ICommandSink _sink;
    readonly Action<string> _report;

    public AppsViewModel(ICommandSink sink, Action<string> report)
    {
        _sink = sink;
        _report = report;
    }

    public ObservableCollection<AppRow> Apps { get; } = new();

    [ObservableProperty] AppRow? _selected;

    public void Apply(NasState nas)
    {
        for (int i = 0; i < nas.Apps.Count; i++)
        {
            if (i < Apps.Count)
            {
                Apps[i].Name = nas.Apps[i].Name;
                Apps[i].State = nas.Apps[i].State;
                Apps[i].Running = nas.Apps[i].Running;
            }
            else
            {
                Apps.Add(new AppRow
                {
                    Name = nas.Apps[i].Name,
                    State = nas.Apps[i].State,
                    Running = nas.Apps[i].Running,
                });
            }
        }
        while (Apps.Count > nas.Apps.Count) Apps.RemoveAt(Apps.Count - 1);
    }

    [RelayCommand] Task StartAsync(AppRow? row) => ActAsync(row, IpcProtocol.CmdAppStart);
    [RelayCommand] Task StopAsync(AppRow? row) => ActAsync(row, IpcProtocol.CmdAppStop);
    [RelayCommand] Task RestartAsync(AppRow? row) => ActAsync(row, IpcProtocol.CmdAppRestart);

    [RelayCommand]
    async Task RefreshAsync()
    {
        var ack = await _sink.SendAsync(IpcProtocol.CmdCatalogRefresh);
        _report(ack.Message);
    }

    async Task ActAsync(AppRow? row, string command)
    {
        if (row is null || row.Name.Length == 0) return;

        var ack = await _sink.SendAsync(command,
            new Dictionary<string, string> { [IpcProtocol.ArgName] = row.Name });

        _report(ack.Message);
    }
}
