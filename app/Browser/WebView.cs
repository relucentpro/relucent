using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Relucent
{
    public sealed class WebCookie
    {
        public string Name;
        public string Value;
    }

    public sealed class WebView : IDisposable
    {
        const string RuntimeId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        const int LOAD_WITH_ALTERED_SEARCH_PATH = 8;
        const int BackgroundColor = 0x090808FF;

        static readonly Guid ICoreWebView2_2 = new Guid("9E8F0CF8-E670-4B5E-B2BC-73E061E3184C");
        static readonly Guid ICoreWebView2_18 = new Guid("7A626017-28BE-49B2-B865-3BA2B3522D90");
        static readonly Guid ICoreWebView2Controller2 = new Guid("C979903E-D4CA-4228-92EB-47EE3FA96EAB");

        IntPtr environment;
        IntPtr controller;
        IntPtr view;
        IntPtr cookieManager;

        public event Action<string> SourceChanged;
        public event Action PageLoaded;
        public event Action CloseRequested;
        public event Action Failed;
        public Func<string, bool> AllowPage = url => true;
        public Func<string, bool> AllowPopup = url => false;
        public Action<Popup> OpenPopup = popup => popup.Dispose();
        public Func<string, bool> OpenLink = url => false;

        WebView()
        {
        }

        public string Source
        {
            get { return GetString(view, Method.View.GetSource); }
        }

        public static async Task<WebView> Open(IntPtr window, string userDataFolder)
        {
            IntPtr environment = await CreateEnvironment(userDataFolder);
            try
            {
                return await Create(environment, window);
            }
            finally
            {
                Marshal.Release(environment);
            }
        }

        static Task<IntPtr> CreateEnvironment(string userDataFolder)
        {
            string library = FindLibrary();
            if (library == null) throw new FileNotFoundException("Microsoft Edge WebView2 is not installed.");
            IntPtr module = LoadLibraryEx(library, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH);
            if (module == IntPtr.Zero) throw new Win32Exception();
            IntPtr entryPoint = GetProcAddress(module, "CreateWebViewEnvironmentWithOptionsInternal");
            if (entryPoint == IntPtr.Zero) throw new EntryPointNotFoundException("This WebView2 version is not supported.");

            var create = Marshal.GetDelegateForFunctionPointer<CreateEnvironmentFunction>(entryPoint);
            return GetResult<IEnvironmentCompletedHandler>(handler => create(true, 0, userDataFolder, IntPtr.Zero, handler));
        }

        static async Task<WebView> Create(IntPtr environment, IntPtr window)
        {
            var webView = new WebView { environment = AddRef(environment) };
            try
            {
                webView.controller = await GetResult<IControllerCompletedHandler>(handler =>
                    GetMethod<CreateController>(environment, Method.Environment.CreateController)(environment, window, handler));
                ThrowIfFailed(GetMethod<GetPointer>(webView.controller, Method.Controller.GetCoreWebView2)(webView.controller, out webView.view));
                webView.Configure();
                return webView;
            }
            catch
            {
                webView.Dispose();
                throw;
            }
        }

        public void Navigate(string url)
        {
            ThrowIfFailed(GetMethod<PutString>(view, Method.View.Navigate)(view, url));
        }

        public void Reload()
        {
            GetMethod<Call>(view, Method.View.Reload)(view);
        }

        public void Back()
        {
            GetMethod<Call>(view, Method.View.GoBack)(view);
        }

        public void SetBounds(int x, int y, int width, int height)
        {
            if (controller == IntPtr.Zero) return;
            var bounds = new RECT { Left = x, Top = y, Right = x + width, Bottom = y + height };
            GetMethod<PutBounds>(controller, Method.Controller.PutBounds)(controller, bounds);
        }

        public void NotifyMoved()
        {
            if (controller != IntPtr.Zero) GetMethod<Call>(controller, Method.Controller.NotifyParentWindowPositionChanged)(controller);
        }

        public void Focus()
        {
            if (controller != IntPtr.Zero) GetMethod<PutInt>(controller, Method.Controller.MoveFocus)(controller, 0);
        }

        public Task<List<WebCookie>> GetCookies(string url)
        {
            var loaded = new TaskCompletionSource<List<WebCookie>>();
            var completed = new CompletedHandler((result, list) =>
            {
                var cookies = new List<WebCookie>();
                int count = 0;
                if (result >= 0) GetMethod<GetInt>(list, Method.CookieList.GetCount)(list, out count);
                for (int i = 0; i < count; i++)
                {
                    IntPtr cookie;
                    if (GetMethod<GetItem>(list, Method.CookieList.GetValueAtIndex)(list, i, out cookie) < 0) continue;
                    cookies.Add(new WebCookie
                    {
                        Name = GetString(cookie, Method.Cookie.GetName),
                        Value = GetString(cookie, Method.Cookie.GetValue)
                    });
                    Marshal.Release(cookie);
                }
                loaded.TrySetResult(cookies);
            });
            UseHandler<ICookiesCompletedHandler>(completed, handler =>
                GetMethod<LoadCookies>(cookieManager, Method.CookieManager.GetCookies)(cookieManager, url, handler));
            return loaded.Task;
        }

        public void SetCookie(string name, string value, string domain)
        {
            IntPtr cookie;
            ThrowIfFailed(GetMethod<CreateCookie>(cookieManager, Method.CookieManager.CreateCookie)(cookieManager, name, value, domain, "/", out cookie));
            GetMethod<PutInt>(cookie, Method.Cookie.PutIsHttpOnly)(cookie, 1);
            GetMethod<PutInt>(cookie, Method.Cookie.PutIsSecure)(cookie, 1);
            ThrowIfFailed(GetMethod<PutPointer>(cookieManager, Method.CookieManager.AddOrUpdateCookie)(cookieManager, cookie));
            Marshal.Release(cookie);
        }

        public void Dispose()
        {
            if (controller != IntPtr.Zero) GetMethod<Call>(controller, Method.Controller.Close)(controller);
            foreach (IntPtr pointer in new[] { cookieManager, view, controller, environment })
            {
                if (pointer != IntPtr.Zero) Marshal.Release(pointer);
            }
            cookieManager = view = controller = environment = IntPtr.Zero;
        }

        void Configure()
        {
            IntPtr settings;
            ThrowIfFailed(GetMethod<GetPointer>(view, Method.View.GetSettings)(view, out settings));
            GetMethod<PutInt>(settings, Method.Settings.PutIsStatusBarEnabled)(settings, 0);
            GetMethod<PutInt>(settings, Method.Settings.PutAreDevToolsEnabled)(settings, 0);
            GetMethod<PutInt>(settings, Method.Settings.PutAreHostObjectsAllowed)(settings, 0);
            Marshal.Release(settings);

            IntPtr view2 = QueryInterface(view, ICoreWebView2_2);
            ThrowIfFailed(GetMethod<GetPointer>(view2, Method.View.GetCookieManager)(view2, out cookieManager));
            Marshal.Release(view2);

            IntPtr controller2 = QueryInterface(controller, ICoreWebView2Controller2);
            if (controller2 != IntPtr.Zero)
            {
                GetMethod<PutInt>(controller2, Method.Controller.PutDefaultBackgroundColor)(controller2, BackgroundColor);
                Marshal.Release(controller2);
            }

            AddEventHandlers();
        }

        void AddEventHandlers()
        {
            AddEventHandler<INavigationStartingHandler>(view, Method.View.AddNavigationStarting, args =>
            {
                string url = GetString(args, Method.EventArgs.GetUri);
                if (AllowPage(url)) return;
                GetMethod<PutInt>(args, Method.EventArgs.PutNavigationCancel)(args, 1);
                OpenLink(url);
            });
            AddEventHandler<ISourceChangedHandler>(view, Method.View.AddSourceChanged, args =>
            {
                if (SourceChanged != null) SourceChanged(Source);
            });
            AddEventHandler<INavigationCompletedHandler>(view, Method.View.AddNavigationCompleted, args =>
            {
                if (PageLoaded != null) PageLoaded();
            });
            AddEventHandler<IProcessFailedHandler>(view, Method.View.AddProcessFailed, args =>
            {
                if (Failed != null) Failed();
            });
            AddEventHandler<INewWindowRequestedHandler>(view, Method.View.AddNewWindowRequested, args =>
            {
                string url = GetString(args, Method.EventArgs.GetUri);
                GetMethod<PutInt>(args, Method.EventArgs.PutNewWindowHandled)(args, 1);
                if (!AllowPage(url)) return;
                if (AllowPopup(url)) OpenPopup(new Popup(environment, args, url));
                else Navigate(url);
            });
            AddEventHandler<IWindowCloseRequestedHandler>(view, Method.View.AddWindowCloseRequested, args =>
            {
                if (CloseRequested != null) CloseRequested();
            });

            IntPtr view18 = QueryInterface(view, ICoreWebView2_18);
            if (view18 == IntPtr.Zero) return;
            AddEventHandler<ILaunchingExternalUriSchemeHandler>(view18, Method.View.AddLaunchingExternalUriScheme, args =>
            {
                if (OpenLink(GetString(args, Method.EventArgs.GetUri))) GetMethod<PutInt>(args, Method.EventArgs.PutExternalUriCancel)(args, 1);
            });
            Marshal.Release(view18);
        }

        static string FindLibrary()
        {
            foreach (RegistryKey root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (string software in new[] { @"SOFTWARE\WOW6432Node", "SOFTWARE" })
                {
                    using (RegistryKey key = root.OpenSubKey(software + @"\Microsoft\EdgeUpdate\Clients\" + RuntimeId))
                    {
                        if (key == null) continue;
                        string folder = key.GetValue("location") as string;
                        string version = key.GetValue("pv") as string;
                        if (folder == null || version == null) continue;
                        string library = Path.Combine(folder, version, @"EBWebView\x64\EmbeddedBrowserWebView.dll");
                        if (File.Exists(library)) return library;
                    }
                }
            }
            return null;
        }

        static T GetMethod<T>(IntPtr instance, int index) where T : class
        {
            IntPtr table = Marshal.ReadIntPtr(instance);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, index * IntPtr.Size));
        }

        static void AddEventHandler<T>(IntPtr source, int index, Action<IntPtr> action)
        {
            UseHandler<T>(new EventHandler(action), handler =>
            {
                long token;
                return GetMethod<AddHandler>(source, index)(source, handler, out token);
            });
        }

        static Task<IntPtr> GetResult<T>(Func<IntPtr, int> action)
        {
            var completed = new TaskCompletionSource<IntPtr>();
            var handler = new CompletedHandler((result, value) =>
            {
                if (result < 0) completed.TrySetException(Marshal.GetExceptionForHR(result));
                else completed.TrySetResult(AddRef(value));
            });
            UseHandler<T>(handler, action);
            return completed.Task;
        }

        static void UseHandler<T>(object handler, Func<IntPtr, int> action)
        {
            IntPtr pointer = Marshal.GetComInterfaceForObject(handler, typeof(T));
            try
            {
                ThrowIfFailed(action(pointer));
            }
            finally
            {
                Marshal.Release(pointer);
            }
        }

        static IntPtr QueryInterface(IntPtr instance, Guid id)
        {
            IntPtr result;
            return Marshal.QueryInterface(instance, ref id, out result) < 0 ? IntPtr.Zero : result;
        }

        static IntPtr AddRef(IntPtr pointer)
        {
            Marshal.AddRef(pointer);
            return pointer;
        }

        static string GetString(IntPtr instance, int index)
        {
            IntPtr text;
            if (GetMethod<GetPointer>(instance, index)(instance, out text) < 0) return "";
            string value = Marshal.PtrToStringUni(text) ?? "";
            Marshal.FreeCoTaskMem(text);
            return value;
        }

        static void ThrowIfFailed(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result);
        }

        static class Method
        {
            public static class Environment
            {
                public const int CreateController = 3;
            }

            public static class Controller
            {
                public const int PutBounds = 6;
                public const int MoveFocus = 12;
                public const int NotifyParentWindowPositionChanged = 23;
                public const int Close = 24;
                public const int GetCoreWebView2 = 25;
                public const int PutDefaultBackgroundColor = 27;
            }

            public static class View
            {
                public const int GetSettings = 3;
                public const int GetSource = 4;
                public const int Navigate = 5;
                public const int AddNavigationStarting = 7;
                public const int AddSourceChanged = 11;
                public const int AddNavigationCompleted = 15;
                public const int AddProcessFailed = 25;
                public const int Reload = 31;
                public const int GoBack = 40;
                public const int AddNewWindowRequested = 44;
                public const int AddWindowCloseRequested = 59;
                public const int GetCookieManager = 66;
                public const int AddLaunchingExternalUriScheme = 117;
            }

            public static class Settings
            {
                public const int PutIsStatusBarEnabled = 10;
                public const int PutAreDevToolsEnabled = 12;
                public const int PutAreHostObjectsAllowed = 16;
            }

            public static class CookieManager
            {
                public const int CreateCookie = 3;
                public const int GetCookies = 5;
                public const int AddOrUpdateCookie = 6;
            }

            public static class CookieList
            {
                public const int GetCount = 3;
                public const int GetValueAtIndex = 4;
            }

            public static class Cookie
            {
                public const int GetName = 3;
                public const int GetValue = 4;
                public const int PutIsHttpOnly = 11;
                public const int PutIsSecure = 15;
            }

            public static class EventArgs
            {
                public const int GetUri = 3;
                public const int PutNewWindow = 4;
                public const int PutNewWindowHandled = 6;
                public const int GetNewWindowDeferral = 9;
                public const int PutExternalUriCancel = 7;
                public const int PutNavigationCancel = 8;
            }

            public static class Deferral
            {
                public const int Complete = 3;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        delegate int CreateEnvironmentFunction(
            [MarshalAs(UnmanagedType.I1)] bool checkRunningInstance,
            int runtimeType,
            [MarshalAs(UnmanagedType.LPWStr)] string userDataFolder,
            IntPtr options,
            IntPtr handler);

        delegate int CreateCookie(
            IntPtr instance,
            [MarshalAs(UnmanagedType.LPWStr)] string name,
            [MarshalAs(UnmanagedType.LPWStr)] string value,
            [MarshalAs(UnmanagedType.LPWStr)] string domain,
            [MarshalAs(UnmanagedType.LPWStr)] string path,
            out IntPtr cookie);

        delegate int CreateController(IntPtr instance, IntPtr window, IntPtr handler);
        delegate int LoadCookies(IntPtr instance, [MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr handler);
        delegate int AddHandler(IntPtr instance, IntPtr handler, out long token);
        delegate int Call(IntPtr instance);
        delegate int GetPointer(IntPtr instance, out IntPtr value);
        delegate int GetInt(IntPtr instance, out int value);
        delegate int GetItem(IntPtr instance, int index, out IntPtr item);
        delegate int PutPointer(IntPtr instance, IntPtr value);
        delegate int PutInt(IntPtr instance, int value);
        delegate int PutString(IntPtr instance, [MarshalAs(UnmanagedType.LPWStr)] string value);
        delegate int PutBounds(IntPtr instance, RECT bounds);

        [ComImport, Guid("4E8A3389-C9D8-4BD2-B6B5-124FEE6CC14D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnvironmentCompletedHandler
        {
            [PreserveSig]
            int Invoke(int result, IntPtr value);
        }

        [ComImport, Guid("6C4819F3-C9B7-4260-8127-C9F5BDE7F68C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IControllerCompletedHandler
        {
            [PreserveSig]
            int Invoke(int result, IntPtr value);
        }

        [ComImport, Guid("5A4F5069-5C15-47C3-8646-F4DE1C116670"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICookiesCompletedHandler
        {
            [PreserveSig]
            int Invoke(int result, IntPtr value);
        }

        [ComImport, Guid("9ADBE429-F36D-432B-9DDC-F8881FBD76E3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface INavigationStartingHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("3C067F9F-5388-4772-8B48-79F7EF1AB37C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISourceChangedHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("D33A35BF-1C49-4F98-93AB-006E0533FE1C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface INavigationCompletedHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("79E0AEA4-990B-42D9-AA1D-0FCC2E5BC7F1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProcessFailedHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("D4C185FE-C81C-4989-97AF-2D3FA7AB5651"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface INewWindowRequestedHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("5C19E9E0-092F-486B-AFFA-CA8231913039"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IWindowCloseRequestedHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        [ComImport, Guid("74F712E0-8165-43A9-A13F-0CCE597E75DF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILaunchingExternalUriSchemeHandler
        {
            [PreserveSig]
            int Invoke(IntPtr sender, IntPtr args);
        }

        sealed class CompletedHandler : IEnvironmentCompletedHandler, IControllerCompletedHandler, ICookiesCompletedHandler
        {
            readonly Action<int, IntPtr> action;

            public CompletedHandler(Action<int, IntPtr> action)
            {
                this.action = action;
            }

            public int Invoke(int result, IntPtr value)
            {
                action(result, value);
                return 0;
            }
        }

        sealed class EventHandler : INavigationStartingHandler, ISourceChangedHandler, INavigationCompletedHandler,
            IProcessFailedHandler, INewWindowRequestedHandler, IWindowCloseRequestedHandler, ILaunchingExternalUriSchemeHandler
        {
            readonly Action<IntPtr> action;

            public EventHandler(Action<IntPtr> action)
            {
                this.action = action;
            }

            public int Invoke(IntPtr sender, IntPtr args)
            {
                action(args);
                return 0;
            }
        }

        public sealed class Popup : IDisposable
        {
            readonly IntPtr environment;
            readonly IntPtr args;
            readonly IntPtr deferral;
            bool finished;

            internal Popup(IntPtr environment, IntPtr args, string url)
            {
                ThrowIfFailed(GetMethod<GetPointer>(args, Method.EventArgs.GetNewWindowDeferral)(args, out deferral));
                this.environment = AddRef(environment);
                this.args = AddRef(args);
                Url = url;
            }

            public string Url { get; private set; }

            public Task<WebView> CreateView(IntPtr window)
            {
                return Create(environment, window);
            }

            public void Show(WebView webView)
            {
                ThrowIfFailed(GetMethod<PutPointer>(args, Method.EventArgs.PutNewWindow)(args, webView.view));
                Dispose();
            }

            public void Dispose()
            {
                if (finished) return;
                finished = true;
                GetMethod<Call>(deferral, Method.Deferral.Complete)(deferral);
                Marshal.Release(deferral);
                Marshal.Release(args);
                Marshal.Release(environment);
            }
        }
    }
}
