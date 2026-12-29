using System;
using System.Runtime.InteropServices;

namespace Relucent
{
    static class Signature
    {
        const int WTD_UI_NONE = 2;
        const int WTD_CHOICE_FILE = 1;
        const int WTD_STATEACTION_VERIFY = 1;
        const int WTD_STATEACTION_CLOSE = 2;
        const int WTD_CACHE_ONLY_URL_RETRIEVAL = 0x1000;

        static readonly IntPtr InvalidWindow = new IntPtr(-1);
        static readonly Guid GenericVerify = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        public static bool IsValid(string path)
        {
            Guid action = GenericVerify;
            var file = new FileInfo { Size = Marshal.SizeOf(typeof(FileInfo)), Path = path };
            IntPtr filePointer = Marshal.AllocHGlobal(file.Size);
            Marshal.StructureToPtr(file, filePointer, false);
            var data = new TrustData
            {
                Size = Marshal.SizeOf(typeof(TrustData)),
                UIChoice = WTD_UI_NONE,
                UnionChoice = WTD_CHOICE_FILE,
                File = filePointer,
                StateAction = WTD_STATEACTION_VERIFY,
                ProviderFlags = WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            try
            {
                int result = WinVerifyTrust(InvalidWindow, ref action, ref data);
                data.StateAction = WTD_STATEACTION_CLOSE;
                WinVerifyTrust(InvalidWindow, ref action, ref data);
                return result == 0;
            }
            finally
            {
                Marshal.DestroyStructure(filePointer, typeof(FileInfo));
                Marshal.FreeHGlobal(filePointer);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfo
        {
            public int Size;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string Path;
            public IntPtr File;
            public IntPtr KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public int Size;
            public IntPtr PolicyCallbackData;
            public IntPtr SipClientData;
            public int UIChoice;
            public int RevocationChecks;
            public int UnionChoice;
            public IntPtr File;
            public int StateAction;
            public IntPtr StateData;
            public IntPtr UrlReference;
            public int ProviderFlags;
            public int UIContext;
            public IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll")]
        static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
    }
}
