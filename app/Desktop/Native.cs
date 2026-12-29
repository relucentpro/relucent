using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Relucent
{
    public struct ProcessInfo
    {
        public int Id;
        public int ParentId;
        public string Name;
        public long StartTime;
        public long CpuTime;
        public long PageFaults;
        public long Memory;
    }

    static class Native
    {
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_ROUND = 2;

        const int PROCESS_TERMINATE = 0x0001;
        const int PROCESS_SET_QUOTA = 0x0100;
        const int PROCESS_SET_INFORMATION = 0x0200;
        const int PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        const int SystemProcessInformation = 5;
        const int ProcessCommandLineInformation = 60;
        const int STATUS_INFO_LENGTH_MISMATCH = unchecked((int)0xC0000004);

        const int QUOTA_LIMITS_HARDWS_MIN_DISABLE = 0x2;
        const int QUOTA_LIMITS_HARDWS_MAX_ENABLE = 0x4;
        const int QUOTA_LIMITS_HARDWS_MAX_DISABLE = 0x8;

        const int NORMAL_PRIORITY_CLASS = 0x20;
        const int IDLE_PRIORITY_CLASS = 0x40;
        const int ProcessMemoryPriority = 0;
        const int ProcessPowerThrottling = 4;
        const int MEMORY_PRIORITY_VERY_LOW = 1;
        const int MEMORY_PRIORITY_NORMAL = 5;
        const int PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 1;

        const int SW_SHOWNOACTIVATE = 4;
        const int SW_SHOWMINNOACTIVE = 7;
        const int SW_RESTORE = 9;
        const int SWP_NOZORDER = 0x0004;
        const int SWP_NOACTIVATE = 0x0010;
        const int SWP_NOSENDCHANGING = 0x0400;
        const int SWP_ASYNCWINDOWPOS = 0x4000;
        const int GW_OWNER = 4;
        const int WM_CLOSE = 0x0010;
        const int SPI_GETWORKAREA = 0x0030;
        const int MONITOR_DEFAULTTONEAREST = 2;
        const string MessageBoxClass = "#32770";

        const int CommandLineBufferSize = 64 * 1024;
        const long MinWorkingSet = ByteSize.Megabyte;
        const long DefaultMaxWorkingSet = 8192 * ByteSize.Megabyte;

        static readonly object bufferLock = new object();
        static IntPtr buffer;
        static int bufferSize;

        public static List<ProcessInfo> GetProcesses(params string[] names)
        {
            var processes = new List<ProcessInfo>();
            lock (bufferLock)
            {
                if (!QueryProcesses()) return processes;
                IntPtr entry = buffer;
                while (true)
                {
                    var process = Marshal.PtrToStructure<SYSTEM_PROCESS_INFORMATION>(entry);
                    string name = process.ImageName.ToString();
                    if (names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        processes.Add(new ProcessInfo
                        {
                            Id = (int)process.UniqueProcessId,
                            ParentId = (int)process.InheritedFromUniqueProcessId,
                            Name = name,
                            StartTime = process.CreateTime,
                            CpuTime = process.UserTime + process.KernelTime,
                            PageFaults = process.PageFaultCount,
                            Memory = process.WorkingSetPrivateSize
                        });
                    }
                    if (process.NextEntryOffset == 0) return processes;
                    entry += process.NextEntryOffset;
                }
            }
        }

        public static bool TrimMemory(int processId)
        {
            return UseProcess(processId, PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, process => EmptyWorkingSet(process));
        }

        public static bool SetMemoryLimit(int processId, long bytes)
        {
            return ChangeWorkingSet(processId, bytes, QUOTA_LIMITS_HARDWS_MAX_ENABLE);
        }

        public static bool RemoveMemoryLimit(int processId)
        {
            return ChangeWorkingSet(processId, DefaultMaxWorkingSet, QUOTA_LIMITS_HARDWS_MAX_DISABLE);
        }

        public static void SetLowPriority(int processId, bool low)
        {
            UseProcess(processId, PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_INFORMATION, process =>
            {
                int memoryPriority = low ? MEMORY_PRIORITY_VERY_LOW : MEMORY_PRIORITY_NORMAL;
                int throttling = low ? PROCESS_POWER_THROTTLING_EXECUTION_SPEED : 0;
                var power = new PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = throttling, StateMask = throttling };
                SetPriorityClass(process, low ? IDLE_PRIORITY_CLASS : NORMAL_PRIORITY_CLASS);
                SetProcessInformation(process, ProcessPowerThrottling, ref power, Marshal.SizeOf(power));
                return SetProcessInformation(process, ProcessMemoryPriority, ref memoryPriority, sizeof(int));
            });
        }

        public static bool Kill(int processId)
        {
            return UseProcess(processId, PROCESS_TERMINATE, process => TerminateProcess(process, 0));
        }

        public static string GetCommandLine(int processId)
        {
            string commandLine = "";
            UseProcess(processId, PROCESS_QUERY_LIMITED_INFORMATION, process =>
            {
                int needed;
                IntPtr text = Marshal.AllocHGlobal(CommandLineBufferSize);
                if (NtQueryInformationProcess(process, ProcessCommandLineInformation, text, CommandLineBufferSize, out needed) >= 0)
                {
                    commandLine = Marshal.PtrToStructure<UNICODE_STRING>(text).ToString();
                }
                Marshal.FreeHGlobal(text);
                return true;
            });
            return commandLine;
        }

        public static IntPtr FindMainWindow(int processId)
        {
            bool isMessageBox;
            return FindMainWindow(processId, out isMessageBox);
        }

        public static IntPtr FindMainWindow(int processId, out bool isMessageBox)
        {
            IntPtr largest = IntPtr.Zero;
            IntPtr messageBox = IntPtr.Zero;
            long largestArea = 0;
            var className = new StringBuilder(32);
            EnumWindows((window, _) =>
            {
                int owner;
                GetWindowThreadProcessId(window, out owner);
                if (owner != processId || !IsWindowVisible(window) || GetWindow(window, GW_OWNER) != IntPtr.Zero) return true;
                GetClassName(window, className, className.Capacity);
                if (className.ToString() == MessageBoxClass)
                {
                    messageBox = window;
                    return true;
                }
                Rect bounds;
                GetWindowRect(window, out bounds);
                long area = IsIconic(window) ? 1 : (long)bounds.Width * bounds.Height;
                if (area > largestArea)
                {
                    largestArea = area;
                    largest = window;
                }
                return true;
            }, IntPtr.Zero);
            isMessageBox = largest == IntPtr.Zero && messageBox != IntPtr.Zero;
            return isMessageBox ? messageBox : largest;
        }

        public static int GetForegroundProcess()
        {
            int processId;
            GetWindowThreadProcessId(GetForegroundWindow(), out processId);
            return processId;
        }

        public static void BringToFront(IntPtr window)
        {
            if (IsIconic(window)) ShowWindowAsync(window, SW_RESTORE);
            SetForegroundWindow(window);
        }

        public static void RestoreInBackground(IntPtr window)
        {
            ShowWindowAsync(window, SW_SHOWNOACTIVATE);
        }

        public static void MinimizeInBackground(IntPtr window)
        {
            ShowWindowAsync(window, SW_SHOWMINNOACTIVE);
        }

        public static void MoveWindow(IntPtr window, Rect bounds)
        {
            const int flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING | SWP_ASYNCWINDOWPOS;
            SetWindowPos(window, IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags);
        }

        public static void SetTitle(IntPtr window, string title)
        {
            var current = new StringBuilder(256);
            GetWindowText(window, current, current.Capacity);
            if (current.ToString() != title) SetWindowText(window, title);
        }

        public static void CloseWindow(IntPtr window)
        {
            PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        public static Rect GetWorkArea()
        {
            Rect area;
            SystemParametersInfo(SPI_GETWORKAREA, 0, out area, 0);
            return area;
        }

        public static SystemMemory GetSystemMemory()
        {
            var status = new MEMORYSTATUSEX { Length = Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            GlobalMemoryStatusEx(ref status);
            return new SystemMemory { Total = status.TotalPhysical, Free = status.AvailablePhysical };
        }

        public static void SetWindowAttribute(IntPtr window, int attribute, int value)
        {
            DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));
        }

        public static Thickness GetMaximizedMargin(IntPtr window, double scale)
        {
            Rect bounds;
            var monitor = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetWindowRect(window, out bounds);
            GetMonitorInfo(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), ref monitor);
            Rect area = monitor.WorkArea;
            return new Thickness(
                (area.Left - bounds.Left) / scale,
                (area.Top - bounds.Top) / scale,
                (bounds.Right - area.Right) / scale,
                (bounds.Bottom - area.Bottom) / scale);
        }

        static bool QueryProcesses()
        {
            int needed;
            int status;
            while ((status = NtQuerySystemInformation(SystemProcessInformation, buffer, bufferSize, out needed)) == STATUS_INFO_LENGTH_MISMATCH)
            {
                bufferSize = needed + 64 * 1024;
                buffer = buffer == IntPtr.Zero ? Marshal.AllocHGlobal(bufferSize) : Marshal.ReAllocHGlobal(buffer, (IntPtr)bufferSize);
            }
            return status >= 0;
        }

        static bool ChangeWorkingSet(int processId, long maximum, int maximumFlag)
        {
            return UseProcess(processId, PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA, process =>
                SetProcessWorkingSetSizeEx(process, (IntPtr)MinWorkingSet, (IntPtr)maximum, QUOTA_LIMITS_HARDWS_MIN_DISABLE | maximumFlag));
        }

        static bool UseProcess(int processId, int access, Func<IntPtr, bool> action)
        {
            IntPtr process = OpenProcess(access, false, processId);
            if (process == IntPtr.Zero) return false;
            try
            {
                return action(process);
            }
            finally
            {
                CloseHandle(process);
            }
        }

        public struct SystemMemory
        {
            public long Total;
            public long Free;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left, Top, Right, Bottom;

            public Rect(int left, int top, int width, int height)
            {
                Left = left;
                Top = top;
                Right = left + width;
                Bottom = top + height;
            }

            public int Width
            {
                get { return Right - Left; }
            }

            public int Height
            {
                get { return Bottom - Top; }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct UNICODE_STRING
        {
            public ushort Length, MaximumLength;
            public IntPtr Buffer;

            public override string ToString()
            {
                return Length == 0 ? "" : Marshal.PtrToStringUni(Buffer, Length / sizeof(char));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_PROCESS_INFORMATION
        {
            public int NextEntryOffset;
            public int NumberOfThreads;
            public long WorkingSetPrivateSize;
            public uint HardFaultCount;
            public uint NumberOfThreadsHighWatermark;
            public ulong CycleTime;
            public long CreateTime;
            public long UserTime;
            public long KernelTime;
            public UNICODE_STRING ImageName;
            public int BasePriority;
            public IntPtr UniqueProcessId;
            public IntPtr InheritedFromUniqueProcessId;
            public int HandleCount;
            public int SessionId;
            public IntPtr UniqueProcessKey;
            public IntPtr PeakVirtualSize;
            public IntPtr VirtualSize;
            public uint PageFaultCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_POWER_THROTTLING_STATE
        {
            public int Version, ControlMask, StateMask;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public int Length, MemoryLoad;
            public long TotalPhysical, AvailablePhysical;
            public long TotalPageFile, AvailablePageFile;
            public long TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO
        {
            public int Size;
            public Rect Monitor, WorkArea;
            public int Flags;
        }

        delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int informationClass, IntPtr buffer, int size, out int needed);

        [DllImport("ntdll.dll")]
        static extern int NtQueryInformationProcess(IntPtr process, int informationClass, IntPtr buffer, int size, out int needed);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int processId);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool TerminateProcess(IntPtr process, int exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetPriorityClass(IntPtr process, int priority);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessInformation(IntPtr process, int informationClass, ref PROCESS_POWER_THROTTLING_STATE value, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessInformation(IntPtr process, int informationClass, ref int value, int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessWorkingSetSizeEx(IntPtr process, IntPtr minimum, IntPtr maximum, int flags);

        [DllImport("psapi.dll", SetLastError = true)]
        static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr window, int relationship);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr window, StringBuilder name, int size);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr window, out Rect bounds);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr window, StringBuilder text, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetWindowText(IntPtr window, string text);

        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int processId);

        [DllImport("user32.dll")]
        static extern bool ShowWindowAsync(IntPtr window, int command);

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, int flags);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(int action, int parameter, out Rect value, int flags);

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [DllImport("user32.dll")]
        static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
