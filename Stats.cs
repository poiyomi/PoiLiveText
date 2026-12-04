using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace PoiLiveText
{
    // -1 is not known.
    public sealed class Stats
    {
        public volatile int Cpu = -1, Ram = -1, Gpu = -1, GpuHeat = -1, Vram = -1;
        public volatile float RamUsed = -1, VramUsed = -1;
        public volatile string Window = "";

        const double Gigabyte = 1 << 30;

        long idleBefore, totalBefore;
        bool looked, nvidia, asking, noTool;
        IntPtr card;

        static Stats()
        {
            NativeLibrary.SetDllImportResolver(typeof(Stats).Assembly, (name, assembly, path) =>
                name == "nvml" && OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libnvidia-ml.so.1", out IntPtr library) ? library : IntPtr.Zero);
        }

        public void Read(bool processor, bool memory, bool graphics, bool window)
        {
            if (processor) try { Processor(); } catch { }
            if (memory) try { Memory(); } catch { }
            if (graphics) try { Graphics(); } catch { }
            if (window) try { Front(); } catch { }
        }

        // Needs two reads, so the first one shows nothing.
        void Processor()
        {
            long idle, total;
            if (OperatingSystem.IsWindows())
            {
                if (!GetSystemTimes(out idle, out long kernel, out long user)) return;
                total = kernel + user;
            }
            else
            {
                var parts = File.ReadLines("/proc/stat").First().Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(long.Parse).ToArray();
                idle = parts[3] + parts[4];
                total = parts.Take(8).Sum();
            }
            if (totalBefore > 0 && total > totalBefore) Cpu = (int)Math.Clamp(Math.Round(100.0 * (1 - (double)(idle - idleBefore) / (total - totalBefore))), 0, 100);
            idleBefore = idle;
            totalBefore = total;
        }

        void Memory()
        {
            double total = 0, free = 0;
            if (OperatingSystem.IsWindows())
            {
                var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
                if (!GlobalMemoryStatusEx(ref status)) return;
                total = status.Total;
                free = status.Available;
            }
            else
                foreach (string line in File.ReadLines("/proc/meminfo").Take(8))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts[0] == "MemTotal:") total = double.Parse(parts[1], CultureInfo.InvariantCulture) * 1024;
                    else if (parts[0] == "MemAvailable:") free = double.Parse(parts[1], CultureInfo.InvariantCulture) * 1024;
                }
            if (total <= 0) return;
            Ram = (int)Math.Round(100 * (1 - free / total));
            RamUsed = (float)((total - free) / Gigabyte);
        }

        void Graphics()
        {
            if (!looked)
            {
                looked = true;
                try { nvidia = nvmlInit() == 0 && nvmlHandle(0, out card) == 0; }
                catch { nvidia = false; }
            }
            if (nvidia)
            {
                if (nvmlUse(card, out var use) == 0) Gpu = (int)use.Gpu;
                if (nvmlHeat(card, 0, out uint heat) == 0) GpuHeat = (int)heat;
                if (nvmlMemory(card, out var memory) == 0 && memory.Total > 0) Video(memory.Used, memory.Total);
            }
            else if (OperatingSystem.IsLinux()) Radeon();
        }

        void Video(double used, double total)
        {
            Vram = (int)Math.Round(100 * used / total);
            VramUsed = (float)(used / Gigabyte);
        }

        void Radeon()
        {
            foreach (string device in Directory.GetDirectories("/sys/class/drm", "card?").Select(found => found + "/device"))
            {
                if (!File.Exists(device + "/gpu_busy_percent")) continue;
                Gpu = int.Parse(File.ReadAllText(device + "/gpu_busy_percent").Trim(), CultureInfo.InvariantCulture);
                if (File.Exists(device + "/mem_info_vram_total"))
                {
                    double total = double.Parse(File.ReadAllText(device + "/mem_info_vram_total").Trim(), CultureInfo.InvariantCulture);
                    if (total > 0) Video(double.Parse(File.ReadAllText(device + "/mem_info_vram_used").Trim(), CultureInfo.InvariantCulture), total);
                }
                if (Directory.Exists(device + "/hwmon"))
                    foreach (string sensor in Directory.GetDirectories(device + "/hwmon").Select(found => found + "/temp1_input").Where(File.Exists).Take(1))
                        GpuHeat = int.Parse(File.ReadAllText(sensor).Trim(), CultureInfo.InvariantCulture) / 1000;
                return;
            }
        }

        void Front()
        {
            if (OperatingSystem.IsWindows())
            {
                var title = new StringBuilder(256);
                IntPtr window = GetForegroundWindow();
                Window = window != IntPtr.Zero && GetWindowText(window, title, title.Capacity) > 0 ? title.ToString() : "";
            }
            else if (OperatingSystem.IsLinux() && !asking && !noTool)
            {
                asking = true;
                NowPlaying.Run("xdotool", "getactivewindow getwindowname").ContinueWith(read =>
                {
                    bool worked = read.Status == TaskStatus.RanToCompletion;
                    Window = worked ? read.Result.Trim() : "";
                    noTool = !worked;
                    asking = false;
                });
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryStatus
        {
            public uint Length, Load;
            public ulong Total, Available, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, AvailableExtended;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CardUse { public uint Gpu, Memory; }

        [StructLayout(LayoutKind.Sequential)]
        struct CardMemory { public ulong Total, Free, Used; }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

        [DllImport("nvml", EntryPoint = "nvmlInit_v2")]
        static extern int nvmlInit();

        [DllImport("nvml", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        static extern int nvmlHandle(uint index, out IntPtr device);

        [DllImport("nvml", EntryPoint = "nvmlDeviceGetUtilizationRates")]
        static extern int nvmlUse(IntPtr device, out CardUse use);

        [DllImport("nvml", EntryPoint = "nvmlDeviceGetTemperature")]
        static extern int nvmlHeat(IntPtr device, int sensor, out uint degrees);

        [DllImport("nvml", EntryPoint = "nvmlDeviceGetMemoryInfo")]
        static extern int nvmlMemory(IntPtr device, out CardMemory memory);
    }
}
