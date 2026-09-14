using System;
using System.Linq;
using System.Management;
using KontroXXL.Shared.Serial;

namespace KontroXXL_WinApp
{
    /// <summary>
    /// SerialLink'in Windows'a ozgu TEK parcasi: hangi COM portunun Arduino oldugunu
    /// WMI'ye sorar. Faz L1'de SerialLink KontroXXL.Shared'a tasinirken buraya ayrildi,
    /// cunku Core/Shared'a System.Management giremez (spec 4.1 katmanlama kurali).
    /// </summary>
    public sealed class WindowsSerialPortResolver
    {
        readonly Func<string> _preferredPort;
        readonly Func<bool> _autoDetect;

        public WindowsSerialPortResolver(Func<string> preferredPort, Func<bool> autoDetect)
        {
            _preferredPort = preferredPort;
            _autoDetect = autoDetect;
        }

        /// <summary>Acilacak COM portu; aday yoksa null.</summary>
        public string Resolve()
        {
            string preferred = _preferredPort();
            var available = SerialLink.SafePortNames();

            if (!_autoDetect() && !string.IsNullOrEmpty(preferred) && available.Contains(preferred))
                return preferred;

            string detected = DetectArduinoPort(available);
            if (!string.IsNullOrEmpty(detected)) return detected;

            // Otomatik algılama tutmadıysa tercih edilen porta yine de bir şans ver.
            return available.Contains(preferred) ? preferred : null;
        }

        /// <summary>WMI ile Arduino/CH340/CP210x cihazının COM adını bulur.</summary>
        public static string DetectArduinoPort(string[] available)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                           "SELECT Caption FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%)'"))
                foreach (var device in searcher.Get())
                {
                    string caption = device["Caption"]?.ToString();
                    if (string.IsNullOrEmpty(caption)) continue;
                    if (!(caption.Contains("Arduino") || caption.Contains("USB Serial") ||
                          caption.Contains("CH340") || caption.Contains("CP210"))) continue;

                    int start = caption.LastIndexOf("(COM", StringComparison.Ordinal) + 1;
                    int end = caption.LastIndexOf(')');
                    if (start <= 0 || end <= start) continue;

                    string name = caption.Substring(start, end - start);
                    if (available.Length == 0 || available.Contains(name)) return name;
                }
            }
            catch { }
            return null;
        }
    }
}
