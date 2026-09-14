using System.Globalization;

namespace KontroXXL.Core.Telemetry;

/// <summary>GPU yuzde yuk, sicaklik (C) ve fan yuzdesi.</summary>
public readonly record struct GpuReading(int Utilization, int Temperature, int FanSpeed);

/// <summary>
/// <c>nvidia-smi --query-gpu=utilization.gpu,temperature.gpu,fan.speed
/// --format=csv,noheader,nounits</c> ciktisini okur.
/// </summary>
/// <remarks>
/// Ayristirma alan bazinda savunmalidir: fansiz kartlarda ucuncu sutun "[N/A]" gelir.
/// Windows tarafinda tum satir tek bir <c>int.Parse</c> zincirindeydi; "[N/A]" gorunce
/// istisna atip okumayi tamamen iptal ediyor, GPU degerleri onbellekte donuyordu.
/// Burada okunamayan alan 0 olur, okuma yine de gecerli sayilir.
/// </remarks>
public static class NvidiaSmiParser
{
    public static bool TryParse(string? output, out GpuReading reading)
    {
        reading = default;
        if (string.IsNullOrWhiteSpace(output)) return false;

        foreach (string rawLine in output!.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0) continue;

            var fields = line.Split(',');
            // En az iki sutun yoksa bu bir CSV satiri degil — surucu hata metnidir.
            if (fields.Length < 2) return false;

            reading = new GpuReading(
                Number(fields[0]),
                Number(fields[1]),
                fields.Length >= 3 ? Number(fields[2]) : 0);
            return true;   // birden fazla GPU varsa ilki
        }

        return false;
    }

    static int Number(string field)
        => int.TryParse(field.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
}
