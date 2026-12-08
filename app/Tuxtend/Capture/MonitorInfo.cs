using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Vortice.DXGI;

namespace Tuxtend.Capture;

public record MonitorInfo(int Number, uint Adapter, uint Output, string DeviceName, string FriendlyName,
                          int Left, int Top, int Width, int Height)
{
    public bool IsPrimary => Left == 0 && Top == 0;
    public bool LooksVirtual =>
        FriendlyName.Contains("virtual", StringComparison.OrdinalIgnoreCase) ||
        FriendlyName.Contains("idd", StringComparison.OrdinalIgnoreCase) ||
        FriendlyName.Contains("mtt", StringComparison.OrdinalIgnoreCase);

    public string Display =>
        $"{Number}.  {FriendlyName}   {Width}×{Height}   ({Left}, {Top})" +
        (IsPrimary ? "   · " + L.Primary : "") +
        (LooksVirtual ? "   · " + L.Virtual : "");

    [SupportedOSPlatform("windows")]
    public static List<MonitorInfo> List()
    {
        var list = new List<MonitorInfo>();
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out IDXGIAdapter1? adapter).Success; a++)
        {
            using (adapter)
            {
                for (uint o = 0; adapter!.EnumOutputs(o, out IDXGIOutput? output).Success; o++)
                {
                    using (output)
                    {
                        var d = output!.Description;
                        if (!d.AttachedToDesktop) continue;
                        var r = d.DesktopCoordinates;
                        list.Add(new MonitorInfo(0, a, o, d.DeviceName, FriendlyNameOf(d.DeviceName),
                            r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                    }
                }
            }
        }
        // Windows ayarlarındaki gibi soldan sağa, yukarıdan aşağı numarala
        return list.OrderBy(m => m.Left).ThenBy(m => m.Top)
                   .Select((m, i) => m with { Number = i + 1 }).ToList();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    private static string FriendlyNameOf(string deviceName)
    {
        try
        {
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            if (EnumDisplayDevices(deviceName, 0, ref dd, 0) && !string.IsNullOrWhiteSpace(dd.DeviceString))
                return dd.DeviceString.Trim();
        }
        catch { }
        return deviceName.Replace(@"\\.\", "");
    }
}
