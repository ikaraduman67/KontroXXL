using CommunityToolkit.Mvvm.ComponentModel;
using KontroXXL.Core.Ipc;

namespace KontroXXL.Desktop.ViewModels;

/// <summary>PC sekmesi: CPU/RAM/GPU/ag + kucuk gecmis grafikleri.</summary>
public sealed partial class PcViewModel : ObservableObject
{
    [ObservableProperty] int _cpu;
    [ObservableProperty] int _ram;
    [ObservableProperty] int _gpu;
    [ObservableProperty] int _gpuTemp;
    [ObservableProperty] int _gpuFan;
    [ObservableProperty] double _ghz;
    [ObservableProperty] double _netMbps;

    public HistorySeries CpuHistory { get; } = new();
    public HistorySeries RamHistory { get; } = new();
    public HistorySeries GpuHistory { get; } = new();
    public HistorySeries NetHistory { get; } = new();

    public string GhzText => $"{Ghz:F2} GHz";
    public string NetText => $"{NetMbps:F1} Mbps";

    public void Apply(PcState pc)
    {
        Cpu = pc.Cpu;
        Ram = pc.Ram;
        Gpu = pc.Gpu;
        GpuTemp = pc.GpuTemp;
        GpuFan = pc.GpuFan;
        Ghz = pc.Ghz;
        NetMbps = pc.NetMbps;

        CpuHistory.Add(pc.Cpu);
        RamHistory.Add(pc.Ram);
        GpuHistory.Add(pc.Gpu);
        NetHistory.Add(pc.NetMbps);

        OnPropertyChanged(nameof(GhzText));
        OnPropertyChanged(nameof(NetText));
    }
}
