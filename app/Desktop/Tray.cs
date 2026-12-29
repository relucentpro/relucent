using System;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Relucent
{
    sealed class Tray : IDisposable
    {
        const int WM_LBUTTONUP = 0x0202;
        const int WM_RBUTTONUP = 0x0205;
        const int NIN_BALLOONUSERCLICK = 0x0405;
        const int CallbackMessage = 0x8001;

        const int NIM_ADD = 0;
        const int NIM_MODIFY = 1;
        const int NIM_DELETE = 2;
        const int NIF_MESSAGE = 0x01;
        const int NIF_ICON = 0x02;
        const int NIF_TIP = 0x04;
        const int NIF_INFO = 0x10;

        const int IMAGE_ICON = 1;
        const int IDI_APPLICATION = 32512;
        const int SM_CXSMICON = 49;
        const int SM_CYSMICON = 50;

        readonly IntPtr window;
        readonly Action open;
        readonly Func<ContextMenu> createMenu;
        readonly IntPtr icon;
        readonly int taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        bool visible;

        public Tray(IntPtr window, Action open, Func<ContextMenu> createMenu)
        {
            this.window = window;
            this.open = open;
            this.createMenu = createMenu;
            icon = LoadImage(GetModuleHandle(null), (IntPtr)IDI_APPLICATION, IMAGE_ICON, GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), 0);
        }

        public void Show(string notification)
        {
            NOTIFYICONDATA data = CreateIconData();
            if (notification != null)
            {
                data.Flags |= NIF_INFO;
                data.InfoTitle = "Relucent";
                data.Info = notification;
            }
            Shell_NotifyIcon(visible ? NIM_MODIFY : NIM_ADD, ref data);
            visible = true;
        }

        public void Hide()
        {
            if (!visible) return;
            NOTIFYICONDATA data = CreateIconData();
            Shell_NotifyIcon(NIM_DELETE, ref data);
            visible = false;
        }

        public void HandleMessage(int message, IntPtr lParam)
        {
            if (message == taskbarCreated && visible)
            {
                visible = false;
                Show(null);
            }
            if (message != CallbackMessage) return;
            switch ((int)lParam)
            {
                case WM_LBUTTONUP:
                case NIN_BALLOONUSERCLICK:
                    open();
                    break;
                case WM_RBUTTONUP:
                    OpenMenu();
                    break;
            }
        }

        public void Dispose()
        {
            Hide();
            DestroyIcon(icon);
        }

        void OpenMenu()
        {
            Native.SetForegroundWindow(window);
            ContextMenu menu = createMenu();
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        NOTIFYICONDATA CreateIconData()
        {
            return new NOTIFYICONDATA
            {
                Size = Marshal.SizeOf(typeof(NOTIFYICONDATA)),
                Window = window,
                Id = 1,
                Flags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
                CallbackMessage = CallbackMessage,
                Icon = icon,
                Tip = "Relucent",
                Info = "",
                InfoTitle = ""
            };
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int Size;
            public IntPtr Window;
            public int Id;
            public int Flags;
            public int CallbackMessage;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Tip;
            public int State;
            public int StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Info;
            public int Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string InfoTitle;
            public int InfoFlags;
            public Guid ItemId;
            public IntPtr BalloonIcon;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool Shell_NotifyIcon(int action, ref NOTIFYICONDATA data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadImage(IntPtr module, IntPtr name, int type, int width, int height, int flags);

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
    }
}
