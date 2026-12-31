// TabletHome: an iPad-style home screen that appears when the keyboard is detached.
// Builds with the C# 5 compiler that ships with Windows (see build.ps1).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using MacTrackpad;
using WF = System.Windows.Forms;

[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
// Raise this for each release; release.ps1 publishes it under the same number.
[assembly: System.Reflection.AssemblyVersion("1.2.0")]

namespace TabletHome
{
    enum Mode { Auto = 0, Tablet = 1, Desktop = 2 }

    class AppEntry
    {
        public string Name, Id;
        ImageSource icon;
        public bool IsPale; // nearly white icon that needs a coloured tile behind it

        public ImageSource Icon
        {
            get { return icon; }
            set
            {
                icon = value;
                var b = value as BitmapSource;
                if (b == null) return;
                var c = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
                var px = new byte[c.PixelWidth * c.PixelHeight * 4];
                c.CopyPixels(px, c.PixelWidth * 4, 0);
                int solid = 0, white = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    if (px[i + 3] < 128) continue;
                    solid++;
                    if (px[i] > 225 && px[i + 1] > 225 && px[i + 2] > 225) white++;
                }
                IsPale = solid > 0 && white > solid * 0.9;
            }
        }
    }

    static class Native
    {
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        public delegate bool EnumProc(IntPtr hwnd, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int size, flags; public IntPtr cursor; public POINT at; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
        // False while the pointer is hidden, by a program or because a finger or pen is in use.
        public static bool PointerShown(out POINT p) { var c = new CURSORINFO(); c.size = Marshal.SizeOf(c); bool ok = GetCursorInfo(ref c); p = c.at; return ok && c.flags == 1; }
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        public static extern void SHCreateItemFromParsingName(string path, IntPtr ctx, [In, MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("shell32.dll")] public static extern void SHGetSetSettings(ref SHELLSTATE s, uint mask, bool set);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int left, top, right, bottom; }
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [StructLayout(LayoutKind.Sequential)] public struct LUID { public uint low; public int high; }
        [StructLayout(LayoutKind.Sequential)] public struct DISPLAYPATH
        {
            public LUID source; public uint sourceId, sourceMode, sourceFlags;
            public LUID target; public uint targetId, targetMode, technology, rotation, scaling, rateTop, rateBottom, scanLines; public int available; public uint targetFlags;
            public uint flags;
        }
        [StructLayout(LayoutKind.Sequential, Size = 64)] public struct DISPLAYMODE { public uint type; }
        // Positions on Windows' list of scales, counted from the recommended one. Undocumented.
        [StructLayout(LayoutKind.Sequential)] public struct SCALEGET { public int type; public uint size; public LUID adapter; public uint id; public int min, current, max; }
        [StructLayout(LayoutKind.Sequential)] public struct SCALESET { public int type; public uint size; public LUID adapter; public uint id; public int step; }
        [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] DISPLAYPATH[] p, ref uint modes, [Out] DISPLAYMODE[] m, IntPtr topology);
        [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(ref SCALEGET g);
        [DllImport("user32.dll")] public static extern int DisplayConfigSetDeviceInfo(ref SCALESET s);

        // The main screen in the units a window is laid out in, which depend on the display scale.
        public static Rect ScreenFor(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).EnsureHandle();
            var m = HwndSource.FromHwnd(h).CompositionTarget.TransformFromDevice; var b = WF.Screen.PrimaryScreen.Bounds;
            return new Rect(b.Left * m.M11, b.Top * m.M22, b.Width * m.M11, b.Height * m.M22);
        }
        [DllImport("user32.dll")] public static extern int GetWindowRgnBox(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw); // takes over the region
        [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA { public int size; public IntPtr window; public uint message, edge; public RECT place; public IntPtr state; }
        [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA d);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x, y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);

        // A normal click at a place on the screen, also when the mouse buttons are swapped.
        public static void ClickAt(int x, int y)
        {
            bool swapped = GetSystemMetrics(23) != 0;
            SetCursorPos(x, y);
            mouse_event(swapped ? 8u : 2u, 0, 0, 0, UIntPtr.Zero);
            mouse_event(swapped ? 16u : 4u, 0, 0, 0, UIntPtr.Zero);
        }

        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
        [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPLACEMENT { public int length, flags, showCmd, minX, minY, maxX, maxY, left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct SHELLSTATE { public uint Flags1, Unused1, Unused2; public int Sort, SortDir; public uint Version, NotUsed, Flags2; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        // The trailing field pads this to the size of the native union (64-bit).
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public KEYBDINPUT ki; public long pad; }

        public static readonly IntPtr OwnKey = new IntPtr(0x54484F4D); // marks keys sent by this program

        static INPUT Key(byte vk, bool up)
        {
            var i = new INPUT(); i.type = 1; i.ki.vk = vk;
            i.ki.flags = (vk == 0x5B || vk == 0x5C ? 1u : 0u) | (up ? 2u : 0u); // the Win keys are extended keys
            i.ki.extra = OwnKey;
            return i;
        }

        // Presses Win plus a key. All four events go in one batch so nothing can slip in between.
        public static void WinShortcut(byte vk)
        {
            var all = new[] { Key(0x5B, false), Key(vk, false), Key(vk, true), Key(0x5B, true) };
            int size = Marshal.SizeOf(typeof(INPUT));
            uint sent = SendInput(4, all, size);
            if (sent > 0 && sent < 4) SendInput(2, new[] { Key(vk, true), Key(0x5B, true) }, size); // never leave Win held down
        }

        // Windows lets a program come forward only after input. An empty mouse event counts as that.
        public static bool BringForward(IntPtr h)
        {
            if (GetForegroundWindow() == h) return true;
            SendInput(1, new[] { new INPUT() }, Marshal.SizeOf(typeof(INPUT)));
            return SetForegroundWindow(h);
        }

        public static void Press(byte vk) { SendInput(2, new[] { Key(vk, false), Key(vk, true) }, Marshal.SizeOf(typeof(INPUT))); }

        // Types text into whatever has the keyboard.
        public static void Type(string text)
        {
            var all = new List<INPUT>();
            foreach (char c in text)
                for (uint up = 0; up <= 2; up += 2) { var i = new INPUT(); i.type = 1; i.ki.scan = c; i.ki.flags = 4 | up; i.ki.extra = OwnKey; all.Add(i); } // 4: a character, not a key
            if (all.Count > 0) SendInput((uint)all.Count, all.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        // Lets go of the Win key without opening Start: Windows only opens it when no other key
        // was pressed in between, so an unused key goes first.
        public static void ReleaseWinQuietly(byte vk)
        {
            SendInput(3, new[] { Key(0xE8, false), Key(0xE8, true), Key(vk, true) }, Marshal.SizeOf(typeof(INPUT)));
        }

        public delegate IntPtr KeyProc(int code, IntPtr msg, ref KEYINFO k);
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYINFO { public uint vk, scan, flags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, KeyProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr msg, ref KEYINFO k);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        // Also true for a press that was over before anyone looked, such as a tap on the trackpad.
        public static bool WasPressed(int vk) { return GetAsyncKeyState(vk) != 0; }
        public static bool IsDown(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        [DllImport("powrprof.dll")] static extern bool GetPwrCapabilities([Out] byte[] caps);

        // PCs with modern standby, such as Surface, sleep by turning the screen off.
        public static bool SleepsWithScreen()
        {
            var caps = new byte[128];
            return GetPwrCapabilities(caps) && caps[20] != 0; // AoAc
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid set; public int id; }
        [StructLayout(LayoutKind.Explicit, Size = 24)] struct PROPVARIANT { [FieldOffset(0)] public ushort type; [FieldOffset(8)] public IntPtr text; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PROPERTYKEY k); [PreserveSig] int GetValue(ref PROPERTYKEY k, out PROPVARIANT v); }
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, out IPropertyStore s);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);

        public static string TitleOf(IntPtr h) { var s = new StringBuilder(200); GetWindowText(h, s, s.Capacity); return s.ToString(); }

        // The app id the taskbar would use for a window, or null, and the program it runs from.
        public static string AppIdOf(IntPtr h, out string exe)
        {
            string id = null; exe = "";
            IPropertyStore s; Guid iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out s) == 0 && s != null)
            {
                var k = new PROPERTYKEY { set = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), id = 5 }; PROPVARIANT v;
                if (s.GetValue(ref k, out v) == 0) { if (v.type == 31) id = Marshal.PtrToStringUni(v.text); PropVariantClear(ref v); }
                Marshal.ReleaseComObject(s);
            }
            uint pid; GetWindowThreadProcessId(h, out pid);
            IntPtr p = OpenProcess(0x1000, false, pid);
            if (p == IntPtr.Zero) return id;
            int n = 1024; var b = new StringBuilder(n);
            if (QueryFullProcessImageName(p, 0, b, ref n)) exe = b.ToString();
            n = 1024; b = new StringBuilder(n);
            if (string.IsNullOrEmpty(id)) id = GetApplicationUserModelId(p, ref n, b) == 0 ? b.ToString() : null;
            CloseHandle(p);
            return id;
        }

        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem2 { void BindToHandler(); void GetParent(); void GetDisplayName(); void GetAttributes(); void Compare(); [PreserveSig] int GetPropertyStore(uint flags, ref Guid iid, out IPropertyStore s); }
        [DllImport("shell32.dll")] static extern int SHCreateItemFromIDList(IntPtr list, ref Guid iid, out IShellItem2 item);

        // The apps in the taskbar's own list of pins, in order: the app id, or else the program that a
        // shortcut starts. Null when the list looks different from what is expected.
        public static List<KeyValuePair<string, string>> ReadPins(byte[] b)
        {
            var pins = new List<KeyValuePair<string, string>>();
            int at = 0;
            while (at + 5 <= b.Length && b[at] == 0) // each entry: 0, its size, and the place of the item
            {
                int size = BitConverter.ToInt32(b, at + 1);
                if (size <= 0 || size > b.Length - at - 5) return null;
                IntPtr list = Marshal.AllocCoTaskMem(size + 2);
                IShellItem2 item = null; IPropertyStore s = null;
                try
                {
                    Marshal.Copy(b, at + 5, list, size); Marshal.WriteInt16(list, size, 0);
                    Guid iid = typeof(IShellItem2).GUID, store = typeof(IPropertyStore).GUID;
                    if (SHCreateItemFromIDList(list, ref iid, out item) == 0 && item.GetPropertyStore(0, ref store, out s) == 0)
                    {
                        string id = TextOf(s, "9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 5), exe = TextOf(s, "B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2);
                        if (id != "" || exe != "") pins.Add(new KeyValuePair<string, string>(id, exe));
                    }
                }
                finally
                {
                    if (s != null) Marshal.ReleaseComObject(s);
                    if (item != null) Marshal.ReleaseComObject(item);
                    Marshal.FreeCoTaskMem(list);
                }
                at += 5 + size;
            }
            return at < b.Length && b[at] == 0xFF ? pins : null;
        }

        static string TextOf(IPropertyStore s, string set, int id)
        {
            var k = new PROPERTYKEY { set = new Guid(set), id = id }; PROPVARIANT v;
            if (s.GetValue(ref k, out v) != 0) return "";
            string text = v.type == 31 ? Marshal.PtrToStringUni(v.text) : "";
            PropVariantClear(ref v);
            return text ?? "";
        }

        public static string ClassOf(IntPtr h)
        {
            var s = new StringBuilder(128);
            GetClassName(h, s, s.Capacity);
            return s.ToString();
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage; public int biXPels, biYPels; public uint biClrUsed, biClrImportant;
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }

        public static ImageSource LoadIcon(string appId, int px)
        {
            IntPtr hbm = IntPtr.Zero;
            try
            {
                IShellItemImageFactory f;
                SHCreateItemFromParsingName("shell:AppsFolder\\" + appId, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out f);
                SIZE s; s.cx = px; s.cy = px;
                if (f.GetImage(s, 4 /* icon only */, out hbm) != 0) return null;
                var bi = new BITMAPINFOHEADER();
                bi.biSize = 40; bi.biWidth = px; bi.biHeight = -px; bi.biPlanes = 1; bi.biBitCount = 32;
                var bits = new byte[px * px * 4];
                IntPtr dc = GetDC(IntPtr.Zero);
                int got = GetDIBits(dc, hbm, 0, (uint)px, bits, ref bi, 0);
                ReleaseDC(IntPtr.Zero, dc);
                if (got == 0) return null;
                var src = BitmapSource.Create(px, px, 96, 96, PixelFormats.Pbgra32, null, bits, px * 4);
                src.Freeze();
                return src;
            }
            catch { return null; }
            finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); }
        }
    }

    // Plain-text settings stored beside the exe.
    class Settings
    {
        readonly string path;
        public Mode Mode = Mode.Auto;
        public List<string> Dock = new List<string>();
        public List<string> Pins; // apps pinned to the taskbar that the Dock knows about; null before the first look
        public HashSet<string> Hidden = new HashSet<string>();
        public HashSet<string> Shown = new HashSet<string>();
        public readonly List<string> Order = new List<string>(); // pages: app ids and folder keys
        public readonly List<Folder> Folders = new List<Folder>();
        public double FloatY = 0.5;
        public bool FirstRun = true;
        public bool Bigger = true; // raise the display scale in tablet mode
        public bool WinKey = true; // the Windows key and Start button open this home screen
        public bool MacPad = true; // trackpad gestures like on a Mac
        public bool FloatButton = true; // the round Home button over apps
        // Without the Windows key option a swipe up opens Start, so the button is the way home then.
        public bool NeedsButton { get { return FloatButton || !WinKey; } }

        public Settings(string p)
        {
            path = p;
            if (!File.Exists(p)) return;
            FirstRun = false;
            var filed = new List<string>();
            foreach (var line in File.ReadAllLines(p))
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string k = line.Substring(0, i), v = line.Substring(i + 1);
                if (k == "mode") Enum.TryParse(v, true, out Mode);
                else if (k == "dock") Dock.Add(v);
                else if (k == "pins") Pins = v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                else if (k == "winkey") WinKey = v != "off";
                else if (k == "macpad") MacPad = v != "off";
                else if (k == "homebutton") FloatButton = v != "off";
                else if (k == "scale") Bigger = v != "off";
                else if (k == "hide") Hidden.Add(v);
                else if (k == "show") Shown.Add(v);
                else if (k == "order") Order.Add(v);
                else if (k == "infolder") filed.Add(v);
                else if (k == "folder")
                {
                    int b = v.IndexOf('|');
                    if (b > 0 && !Folders.Any(f => f.Id == v.Substring(0, b))) Folders.Add(new Folder { Id = v.Substring(0, b), Name = Layout.CleanName(v.Substring(b + 1)) });
                }
                else if (k == "floatY") double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out FloatY);
            }
            // An app whose folder is missing is simply shown on the pages.
            var placed = new HashSet<string>();
            foreach (var x in filed)
            {
                int b = x.IndexOf('|');
                var home = b < 0 ? null : Folders.FirstOrDefault(f => f.Id == x.Substring(0, b));
                if (home != null && placed.Add(x.Substring(b + 1))) home.Apps.Add(x.Substring(b + 1));
            }
            Folders.RemoveAll(f => f.Apps.Count == 0);
        }

        public void Save()
        {
            var l = new List<string>();
            l.Add("mode=" + Mode);
            l.Add("floatY=" + FloatY.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!WinKey) l.Add("winkey=off");
            if (!Bigger) l.Add("scale=off");
            if (!MacPad) l.Add("macpad=off");
            if (!FloatButton) l.Add("homebutton=off");
            l.AddRange(Dock.Select(x => "dock=" + x));
            if (Pins != null) l.Add("pins=" + string.Join("|", Pins));
            l.AddRange(Hidden.Select(x => "hide=" + x));
            l.AddRange(Shown.Select(x => "show=" + x));
            l.AddRange(Order.Select(x => "order=" + x));
            l.AddRange(Folders.Select(f => "folder=" + f.Id + "|" + f.Name));
            l.AddRange(Folders.SelectMany(f => f.Apps.Select(x => "infolder=" + f.Id + "|" + x)));
            // Write a full copy first, so an interrupted save cannot damage the real file.
            try
            {
                string tmp = path + ".tmp";
                using (var f = new FileStream(tmp, FileMode.Create))
                {
                    var w = new StreamWriter(f);
                    foreach (var x in l) w.WriteLine(x);
                    w.Flush();
                    f.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
            }
            catch { }
        }
    }

    class Folder
    {
        public string Id, Name;
        public readonly List<string> Apps = new List<string>();
        public string Key { get { return "folder:" + Id; } }
    }

    // Where things go on the home screen. An app is in one place only: the Dock, a folder or the pages.
    // "shown" is always the list of keys on the pages, in the order the user sees them.
    static class Layout
    {
        public const int DockLimit = 8;

        // Saved keys that are on show come first, in their order; the rest follow as given.
        public static List<string> Arrange(IEnumerable<string> saved, IEnumerable<string> present)
        {
            var all = present.ToList();
            var left = new HashSet<string>(all);
            var result = saved.Where(k => left.Remove(k)).ToList();
            result.AddRange(all.Where(k => left.Contains(k)));
            return result;
        }

        // Writes down the order on screen. Keys that are not on show keep their place.
        static void Remember(Settings s, IEnumerable<string> shown)
        {
            var known = new HashSet<string>(s.Order);
            s.Order.AddRange(shown.Where(k => known.Add(k)));
        }

        static void LeaveFolder(Settings s, string app)
        {
            foreach (var f in s.Folders.Where(x => x.Apps.Contains(app)).ToList())
            {
                f.Apps.Remove(app);
                if (f.Apps.Count == 0) { s.Folders.Remove(f); s.Order.Remove(f.Key); }
            }
        }

        // Takes an app off the pages and out of the Dock. Search still finds it.
        public static void Hide(Settings s, string app) { s.Shown.Remove(app); s.Hidden.Add(app); s.Dock.Remove(app); }

        // Puts an app or folder in front of another key, or last when "before" is null.
        public static void PutOnPages(Settings s, IEnumerable<string> shown, string key, string before)
        {
            if (key == before) return;
            Remember(s, shown);
            s.Order.Remove(key);
            int i = before == null ? -1 : s.Order.IndexOf(before);
            s.Order.Insert(i < 0 ? s.Order.Count : i, key);
            s.Dock.Remove(key);
            LeaveFolder(s, key); // last, because it may remove the folder that marks the place
        }

        // Adds an app to a folder, or makes a new folder in the place of the app it was dropped on.
        public static void PutTogether(Settings s, IEnumerable<string> shown, string target, string app)
        {
            if (target == app) return;
            var f = s.Folders.FirstOrDefault(x => x.Key == target);
            if (f != null && f.Apps.Contains(app)) return;
            Remember(s, shown);
            if (f == null)
            {
                f = new Folder { Id = Guid.NewGuid().ToString("N").Substring(0, 12), Name = CleanName("") };
                s.Folders.Add(f);
                int i = s.Order.IndexOf(target);
                if (i < 0) s.Order.Add(f.Key); else s.Order[i] = f.Key;
                LeaveFolder(s, target); s.Dock.Remove(target);
                f.Apps.Add(target);
            }
            LeaveFolder(s, app); s.Dock.Remove(app); s.Order.Remove(app);
            f.Apps.Add(app);
        }

        // How many open apps fit in the Dock beside those kept there. When not all fit, one place
        // goes to the button that shows the rest.
        public static int OpenRoom(double width, int kept, int open)
        {
            int places = Math.Max(1, (int)((width - 40 - 28 - 17) / 92) - kept);
            return open <= places ? open : places - 1;
        }

        // Uninstalled apps do not count towards the limit.
        public static bool DockHasRoom(Settings s, Func<string, bool> installed) { return s.Dock.Count(installed) < DockLimit; }

        public static bool PutInDock(Settings s, string app, string before, Func<string, bool> installed)
        {
            if (!s.Dock.Contains(app) && !DockHasRoom(s, installed)) return false;
            if (app == before) return true;
            s.Dock.Remove(app);
            int i = before == null ? -1 : s.Dock.IndexOf(before);
            s.Dock.Insert(i < 0 ? s.Dock.Count : i, app);
            LeaveFolder(s, app);
            return true;
        }

        // Pinning an app to the taskbar puts it in the Dock, unpinning takes it out. Only changes count,
        // so the Dock can differ otherwise. A pin that does not fit yet is tried again later.
        public static bool FollowPins(Settings s, List<string> pins, Func<string, bool> installed)
        {
            if (s.Pins == null) { s.Pins = pins.Distinct().ToList(); return true; }
            bool changed = false;
            foreach (var p in s.Pins.Except(pins).ToList()) { s.Pins.Remove(p); s.Dock.Remove(p); changed = true; }
            foreach (var p in pins.Except(s.Pins).ToList())
            {
                if (!installed(p) || (!s.Dock.Contains(p) && !PutInDock(s, p, null, installed))) continue;
                s.Pins.Add(p); changed = true;
            }
            return changed;
        }

        public static string CleanName(string name)
        {
            name = (name ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return name == "" ? "Folder" : name;
        }
    }

    // Makes Explorer icons open with one tap in tablet mode, then puts the old setting back.
    class SingleTap
    {
        const uint Mask = 0x80, DoubleClickBit = 0x20;
        readonly string marker;
        public SingleTap(string markerPath) { marker = markerPath; Request(false); }

        // The change is broadcast to every window and can block, so it runs off the UI thread.
        volatile bool wanted;
        public void Request(bool on)
        {
            wanted = on;
            ThreadPool.QueueUserWorkItem(delegate { Sync(); });
        }
        public void Finish() { wanted = false; Sync(); }
        void Sync() { lock (this) { if (wanted) Enable(); else Restore(); } }

        void Enable()
        {
            var s = new Native.SHELLSTATE();
            Native.SHGetSetSettings(ref s, Mask, false);
            if ((s.Flags1 & DoubleClickBit) == 0) return; // already single-click
            try { File.WriteAllText(marker, "double-click was on"); } catch { return; }
            Set(false);
        }
        void Restore()
        {
            if (!File.Exists(marker)) return;
            Set(true);
            try { File.Delete(marker); } catch { }
        }
        static void Set(bool doubleClick)
        {
            var s = new Native.SHELLSTATE();
            Native.SHGetSetSettings(ref s, Mask, false);
            if (doubleClick) s.Flags1 |= DoubleClickBit; else s.Flags1 &= ~DoubleClickBit;
            Native.SHGetSetSettings(ref s, Mask, true);
        }
    }

    // Makes everything on the built-in screen bigger in tablet mode. Windows has no official way to
    // do this, so when it refuses, the scale simply stays as it is.
    class DisplayScale
    {
        public const int Tablet = 225, Desktop = 200;
        static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
        readonly string marker; // exists while the tablet scale is on, also after a crash
        volatile bool wanted;

        public DisplayScale(string markerPath) { marker = markerPath; }

        // Every window gets to respond to the change, so it runs off the UI thread.
        public void Request(bool on) { wanted = on; ThreadPool.QueueUserWorkItem(delegate { Sync(); }); }
        public void Finish() { wanted = false; Sync(); }

        void Sync()
        {
            lock (this)
            {
                try
                {
                    if (wanted) { File.WriteAllText(marker, "display scale was raised"); if (!Set(Tablet)) File.Delete(marker); }
                    else if (File.Exists(marker) && Set(Desktop)) File.Delete(marker);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // Windows counts from the scale it recommends, which is "min" places from the start.
        // Null when this screen does not offer the scale.
        public static int? StepFor(int percent, int min, int max)
        {
            int at = Array.IndexOf(Steps, percent) + min;
            return at < min || at > max ? (int?)null : at;
        }

        // Shrinks the home screen by as much as Windows enlarges it, so its layout stays the same.
        public static double ZoomFor(double scale) { return scale * 100 > Desktop ? Desktop / (scale * 100) : 1; }

        static bool Set(int percent)
        {
            uint n, k;
            if (Native.GetDisplayConfigBufferSizes(2, out n, out k) != 0) return false; // 2: screens in use
            var paths = new Native.DISPLAYPATH[n]; var modes = new Native.DISPLAYMODE[k];
            if (Native.QueryDisplayConfig(2, ref n, paths, ref k, modes, IntPtr.Zero) != 0) return false;
            for (int i = 0; i < n; i++)
            {
                uint t = paths[i].technology;
                if (t != 0x80000000 && t != 11 && t != 13 && t != 6) continue; // built-in screens only
                var g = new Native.SCALEGET { type = -3, size = (uint)Marshal.SizeOf(typeof(Native.SCALEGET)), adapter = paths[i].source, id = paths[i].sourceId };
                if (Native.DisplayConfigGetDeviceInfo(ref g) != 0) return false;
                int? step = StepFor(percent, g.min, g.max);
                if (step == null) return false;
                if (step.Value == g.current) return true;
                var s = new Native.SCALESET { type = -4, size = (uint)Marshal.SizeOf(typeof(Native.SCALESET)), adapter = g.adapter, id = g.id, step = step.Value };
                return Native.DisplayConfigSetDeviceInfo(ref s) == 0;
            }
            return false;
        }
    }

    // The on-screen keyboard. Windows only brings it up by itself when a text box is tapped.
    static class TouchKeyboard
    {
        [ComImport, Guid("75CF2C57-9195-4931-8332-F0B409E916AF"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface IInputPaneInterop { [PreserveSig] int GetForWindow(IntPtr window, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object pane); }
        [ComImport, Guid("8A6B3F26-7090-4793-944C-C3F2CDE26276"), InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
        interface IInputPane2 { [PreserveSig] int TryShow([MarshalAs(UnmanagedType.I1)] out bool done); [PreserveSig] int TryHide([MarshalAs(UnmanagedType.I1)] out bool done); }
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr text);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr text);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

        public static void Show(IntPtr window, bool on)
        {
            const string name = "Windows.UI.ViewManagement.InputPane";
            IntPtr text;
            if (WindowsCreateString(name, name.Length, out text) != 0) return;
            try
            {
                object factory, pane; bool done;
                Guid a = typeof(IInputPaneInterop).GUID, b = typeof(IInputPane2).GUID;
                if (RoGetActivationFactory(text, ref a, out factory) != 0 || ((IInputPaneInterop)factory).GetForWindow(window, ref b, out pane) != 0) return;
                if (on) ((IInputPane2)pane).TryShow(out done); else ((IInputPane2)pane).TryHide(out done);
            }
            catch (InvalidCastException) { }
            finally { WindowsDeleteString(text); }
        }
    }

    // Takes the taskbar away in tablet mode. Hiding its window is not enough, because Windows shows
    // it again, for example when the Windows key is pressed. So it gets an empty shape instead:
    // Windows can still bring it up, but there is nothing to see or touch, and it can still be read.
    class TaskbarHider
    {
        const int Empty = 1; // the shape has no area
        readonly string marker; // exists while the taskbar hides itself only because of this app
        volatile bool wanted;

        public TaskbarHider(string markerPath) { marker = markerPath; }

        // Waits for the taskbar to answer, so it runs off the UI thread.
        public void Request(bool on) { wanted = on; ThreadPool.QueueUserWorkItem(delegate { Sync(); }); }
        public void Finish() { wanted = false; Sync(); }

        // A restarted taskbar, or one on a new screen, has its normal shape.
        public void Check() { if (wanted && Bars().Any(h => !IsCut(h))) Request(true); }

        static List<IntPtr> Bars()
        {
            var l = new List<IntPtr>();
            foreach (string c in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
                for (IntPtr h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, c, null)) != IntPtr.Zero; ) l.Add(h);
            return l;
        }

        // Windows gives the taskbar its shape back when it slides up, so it is made clear as well.
        const int Clear = 0x80000 | 0x20; // can be see-through, lets touches pass
        static bool IsCut(IntPtr h) { Native.RECT r; return Native.GetWindowRgnBox(h, out r) == Empty && (Native.GetWindowLong(h, -20) & Clear) == Clear; }
        static bool IsWhole(IntPtr h) { Native.RECT r; return Native.GetWindowRgnBox(h, out r) != Empty && (Native.GetWindowLong(h, -20) & Clear) == 0; }

        static void Cut(IntPtr h, bool cut)
        {
            int style = Native.GetWindowLong(h, -20);
            if (cut) Native.SetWindowLong(h, -20, style | Clear);
            Native.SetLayeredWindowAttributes(h, 0, (byte)(cut ? 0 : 255), 2);
            if (!cut) Native.SetWindowLong(h, -20, style & ~Clear);
            Native.SetWindowRgn(h, cut ? Native.CreateRectRgn(0, 0, 0, 0) : IntPtr.Zero, true);
        }

        void Sync()
        {
            lock (this)
            {
                bool cut = wanted;
                var bars = Bars();
                if (bars.Count == 0) return; // Windows would report "always shown"; Check tries again
                foreach (var h in bars)
                    if (cut ? !IsCut(h) : !IsWhole(h)) Cut(h, cut);
                // One that does not hide itself would leave an empty strip below the apps.
                try
                {
                    var d = new Native.APPBARDATA { size = Marshal.SizeOf(typeof(Native.APPBARDATA)) };
                    long state = (long)Native.SHAppBarMessage(4, ref d);
                    if (cut && (state & 1) == 0) { File.WriteAllText(marker, "the taskbar was always shown"); SetState(state | 1); }
                    else if (!cut && File.Exists(marker)) { SetState(state & ~1L); File.Delete(marker); }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static void SetState(long state)
        {
            var d = new Native.APPBARDATA { size = Marshal.SizeOf(typeof(Native.APPBARDATA)), window = Native.FindWindow("Shell_TrayWnd", null), state = new IntPtr(state) };
            Native.SHAppBarMessage(10, ref d);
        }

        // A second copy of this program waits here and brings the taskbar back should the app crash.
        public static void Guard(string pid, string markerPath)
        {
            try { using (var p = System.Diagnostics.Process.GetProcessById(int.Parse(pid))) p.WaitForExit(); } catch { } // gone already
            Mutex m;
            if (Mutex.TryOpenExisting(Program.InstanceName, out m)) { m.Dispose(); return; } // started again, so that one decides
            new TaskbarHider(markerPath).Finish();
            StartHider.Set(false);
            IconDrop.ShowWhole();
            new PadSetting(PadOwner.SmallApp).Finish();
        }

        public static void StartGuard()
        {
            try
            {
                using (var own = System.Diagnostics.Process.GetCurrentProcess())
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "/guard " + own.Id) { UseShellExecute = false }).Dispose();
            }
            catch { }
        }
    }

    // Keeps Start out of sight in tablet mode. A swipe up from the bottom edge opens it before this
    // app can step in, so it gets an empty shape beforehand. Windows takes that back each time.
    class StartHider
    {
        volatile bool wanted;
        int asked; // requests since the worker last had nothing to do

        // Waits for Start to answer, so it runs off the UI thread. One worker at a time, which goes
        // on until it has done what was asked last.
        public void Request(bool on)
        {
            wanted = on;
            if (Interlocked.Increment(ref asked) > 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int n;
                do { n = Thread.VolatileRead(ref asked); Sync(); } while (Interlocked.CompareExchange(ref asked, 0, n) != n);
            });
        }

        public void Finish() { wanted = false; Sync(); }

        void Sync() { lock (this) { try { Set(wanted); } catch { } } } // no list of processes right now

        public static void Set(bool hide)
        {
            var ids = new HashSet<uint>();
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("StartMenuExperienceHost")) using (p) ids.Add((uint)p.Id);
            for (IntPtr h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero; )
            {
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                Native.RECT r;
                if (ids.Contains(pid) && (Native.GetWindowRgnBox(h, out r) == 1) != hide)
                    Native.SetWindowRgn(h, hide ? Native.CreateRectRgn(0, 0, 0, 0) : IntPtr.Zero, true);
            }
        }
    }

    // Opens ordinary app windows maximized while in tablet mode, and restores them afterwards.
    class Maximizer
    {
        readonly HashSet<IntPtr> handled = new HashSet<IntPtr>();
        readonly HashSet<IntPtr> changed = new HashSet<IntPtr>();
        public event Action<IntPtr> NewWindow;

        public static bool IsAppWindow(IntPtr h)
        {
            if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return false;
            int style = Native.GetWindowLong(h, -16), ex = Native.GetWindowLong(h, -20);
            const int need = 0x00010000 | 0x00040000; // maximize box + resizable
            if ((style & need) != need || (style & 0x40000000) != 0 || (ex & 0x80) != 0) return false;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            return pid != (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        public void Consider(IntPtr h)
        {
            if (handled.Contains(h) || !IsAppWindow(h) || Native.IsIconic(h)) return;
            handled.Add(h);
            if (!Native.IsZoomed(h)) { changed.Add(h); Native.ShowWindowAsync(h, 3); }
            if (NewWindow != null) NewWindow(h);
        }

        public bool Knows(IntPtr h) { return handled.Contains(h); }
        public void Forget(IntPtr h) { handled.Remove(h); }

        public void Enter()
        {
            handled.Clear(); changed.Clear();
            Native.EnumWindows(delegate(IntPtr h, IntPtr l) { Consider(h); return true; }, IntPtr.Zero);
        }

        public void Leave()
        {
            foreach (var h in changed)
            {
                if (!Native.IsWindow(h)) continue;
                if (Native.IsIconic(h))
                {
                    // Stay minimized, but come back at the original size instead of maximized.
                    var wp = new Native.WINDOWPLACEMENT();
                    wp.length = Marshal.SizeOf(wp);
                    if (Native.GetWindowPlacement(h, ref wp) && (wp.flags & 2) != 0)
                    {
                        wp.flags = (wp.flags & ~2) | 4; // drop restore-to-maximized; apply asynchronously
                        wp.showCmd = 7;                 // minimized, not activated
                        Native.SetWindowPlacement(h, ref wp);
                    }
                }
                else if (Native.IsZoomed(h)) Native.ShowWindowAsync(h, 4);
            }
            handled.Clear(); changed.Clear();
        }
    }

    // Tells a Win key pressed on its own from one used in a shortcut.
    class WinTap
    {
        bool down, alone;

        // "fresh" is false while a held key repeats; "others" means Ctrl, Alt or Shift is held.
        // True when the Win key is released and nothing else was pressed.
        public bool Feed(bool win, bool up, bool fresh, bool others)
        {
            if (!win) { if (!up) alone = false; return false; }
            if (!up) { if (fresh || !down) { down = true; alone = !others; } return false; }
            bool tap = down && alone;
            down = alone = false;
            return tap;
        }
    }

    // Watches the Win key. It has its own thread, because Windows waits for the answer on every
    // key press and the home screen may be busy.
    class WinKeyWatcher
    {
        readonly Action pressed;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly WinTap tap = new WinTap();
        Native.KeyProc proc; IntPtr hook; Dispatcher own;
        long startAskedFor; // when Ctrl+Esc was pressed, the way to the normal Start menu

        public WinKeyWatcher(Action onPressed) { pressed = onPressed; }

        public bool StartWanted { get { return DateTime.UtcNow.Ticks - Interlocked.Read(ref startAskedFor) < TimeSpan.TicksPerSecond * 2; } }

        public void Set(bool on)
        {
            if (on == (own != null)) return;
            if (!on) { own.BeginInvokeShutdown(DispatcherPriority.Send); own = null; return; }
            var ready = new ManualResetEvent(false);
            var th = new Thread(delegate()
            {
                own = Dispatcher.CurrentDispatcher;
                proc = OnKey;
                hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
                ready.Set();
                Dispatcher.Run();
                if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            });
            th.IsBackground = true; th.Priority = ThreadPriority.AboveNormal; th.Start();
            ready.WaitOne();
        }

        IntPtr OnKey(int code, IntPtr msg, ref Native.KEYINFO k)
        {
            if (code == 0 && k.extra != Native.OwnKey)
            {
                bool win = k.vk == 0x5B || k.vk == 0x5C, up = (k.flags & 0x80) != 0;
                if (k.vk == 0x1B && !up && Native.IsDown(0x11)) Interlocked.Exchange(ref startAskedFor, DateTime.UtcNow.Ticks);
                bool fresh = win && !up && !Native.IsDown((int)k.vk);
                bool others = win && (Native.IsDown(0x10) || Native.IsDown(0x11) || Native.IsDown(0x12));
                if (tap.Feed(win, up, fresh, others))
                {
                    Native.ReleaseWinQuietly((byte)k.vk);
                    ui.BeginInvoke(pressed);
                    return new IntPtr(1); // replaced by the quiet release
                }
            }
            return Native.CallNextHookEx(hook, code, msg, ref k);
        }
    }

    // Tells a finger that moved and then stays still from one that swipes past. Distances are parts
    // of the height of the touch screen, times are in milliseconds.
    class HoldWatch
    {
        const double Far = 0.08, Near = 0.025; const int Wait = 200; // a finger creeps on while it "rests"
        bool moved, done; double startX, startY, restX, restY; long restSince, seen;
        public bool Down { get; private set; }
        public long Since { get; private set; } // when the finger came down

        public void Feed(int fingers, double x, double y, long now)
        {
            seen = now;
            if (fingers == 0) { Down = false; return; }
            if (fingers > 1) { done = true; return; } // some other gesture
            if (!Down) { Down = true; moved = done = false; startX = restX = x; startY = restY = y; Since = restSince = now; }
            if (Distance(x - startX, y - startY) >= Far) moved = true;
            if (Distance(x - restX, y - restY) > Near) { restX = x; restY = y; restSince = now; }
        }

        static double Distance(double x, double y) { return Math.Sqrt(x * x + y * y); }

        // A finger on the screen is reported all the time, also when it does not move.
        public bool Held(long now) { return Down && moved && !done && now - restSince >= Wait && now - seen < 300; }
        public void Done() { done = true; }
    }

    enum EdgeMove { None, Short, Far, Side }

    // A finger that comes in over the bottom edge, like on an iPad: a short way up, far up, or along
    // the edge. Distances are parts of the screen; "wide" is its width in heights.
    class EdgeSwipe
    {
        const double Edge = 0.98, Start = 0.02, FarUp = 0.18;
        bool touching, busy; double x0, y0, lastX;
        readonly Queue<KeyValuePair<long, double>> trail = new Queue<KeyValuePair<long, double>>();

        public EdgeMove Move { get; private set; }
        public bool Busy { get { return busy; } }  // the finger is still on the screen
        public event Action Began, WentFar, SideBegan;
        public event Action<double> Slid;          // how far to the right since the last time
        public event Action<double> SideEnded;     // speed to the right, in screen widths a second
        public event Action<EdgeMove> Lifted;

        public void Feed(int fingers, double x, double y, double wide, long now)
        {
            if (fingers == 0) { touching = false; if (busy) End(now, true); return; }
            if (fingers > 1) { touching = true; if (busy) { if (Move != EdgeMove.Side) Move = EdgeMove.None; End(now, false); } return; } // some other gesture
            if (!touching)
            {
                touching = true;
                if (y < Edge) return;
                busy = true; Move = EdgeMove.None; x0 = x; y0 = y;
                Began();
                return;
            }
            if (!busy) return;
            double side = Math.Abs(x - x0) * wide, up = y0 - y;
            if (Move == EdgeMove.None && Math.Max(side, up) >= Start)
            {
                if (side > up * 1.5) { Move = EdgeMove.Side; lastX = x; trail.Clear(); SideBegan(); }
                else Move = EdgeMove.Short;
            }
            if (Move == EdgeMove.Short && up >= FarUp) { Move = EdgeMove.Far; WentFar(); }
            if (Move != EdgeMove.Side) return;
            trail.Enqueue(new KeyValuePair<long, double>(now, x));
            while (now - trail.Peek().Key > 80) trail.Dequeue();
            Slid(x - lastX); lastX = x;
        }

        void End(long now, bool lifted)
        {
            busy = false;
            if (Move == EdgeMove.Side)
            {
                var first = trail.Peek(); double s = (now - first.Key) / 1000.0;
                SideEnded(lifted && s > 0.005 ? (lastX - first.Value) / s : 0);
            }
            Lifted(Move);
        }

        // The swipe was used for something else.
        public void Drop() { busy = false; Move = EdgeMove.None; }
    }

    // A finger that comes in over the top edge and goes down. Distances are parts of the screen.
    class TopPull
    {
        bool touching, busy; double x0, y0;
        public event Action<double> Pulled; // where it began, from 0 at the left to 1

        public void Feed(int fingers, double x, double y, double wide)
        {
            if (fingers == 0) { touching = busy = false; return; }
            if (fingers > 1) { touching = true; busy = false; return; }
            if (!touching) { touching = true; busy = y <= 0.015; x0 = x; y0 = y; return; }
            if (!busy || y - y0 < 0.05) return;
            busy = false;
            if ((y - y0) * 2 > Math.Abs(x - x0) * wide) Pulled(x0); // slanting is fine, along the edge is not
        }
    }

    // Follows the finger by reading the touch screen itself. During a swipe from the bottom edge
    // Windows keeps the touch to itself, so no window hears about it in the normal way.
    class TouchReader : ContactReader
    {
        public readonly EdgeSwipe Edge = new EdgeSwipe();
        public readonly TopPull Top = new TopPull();
        public event Action<Point> Touched; // a finger came down here, in pixels
        readonly HoldWatch watch = new HoldWatch();
        bool down, readable, turned;
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };

        // "held" gets the moment the finger came down, and answers whether the hold was used.
        public TouchReader(Func<long, bool> held) : base(4)
        {
            timer.Tick += delegate
            {
                if (!watch.Down) { timer.Stop(); return; }
                if (watch.Held(Now) && held(watch.Since)) watch.Done();
            };
        }

        public void Set(bool on, IntPtr target)
        {
            Listen(on, target);
            if (!on) { watch.Feed(0, 0, 0, Now); timer.Stop(); down = false; Edge.Feed(0, 0, 0, 1, Now); Top.Feed(0, 0, 0, 1); }
        }

        // Only a finger from the bottom edge that is not moving along it. On an upright screen that is not known.
        public bool MayHold { get { return !readable || (Edge.Busy && Edge.Move != EdgeMove.Side); } }

        // Where on the screen, from 0 to 1. Each device has a range of its own, a Surface hundredths of a millimetre.
        public static Point Part(Point p, double wide, double high, bool turned)
        {
            double x = p.X / wide, y = p.Y / high;
            return turned ? new Point(1 - x, 1 - y) : new Point(x, y);
        }

        // The touch screen does not turn with the picture. Upside down is easy; for an upright screen
        // the edges are left to Windows.
        void Follow(Device d, List<Point> p)
        {
            var s = WF.Screen.PrimaryScreen.Bounds;
            bool first = !down; down = p.Count > 0;
            if (first && down)
            {
                var o = WF.SystemInformation.ScreenOrientation;
                turned = o == WF.ScreenOrientation.Angle180; readable = turned || o == WF.ScreenOrientation.Angle0;
            }
            if (!down) { Edge.Feed(0, 0, 0, 1, Now); Top.Feed(0, 0, 0, 1); return; }
            if (!readable) return;
            Point at = Part(p[0], d.Wide, d.High, turned);
            if (first) Touched(new Point(s.Left + at.X * s.Width, s.Top + at.Y * s.Height));
            Edge.Feed(p.Count, at.X, at.Y, (double)s.Width / s.Height, Now);
            Top.Feed(p.Count, at.X, at.Y, (double)s.Width / s.Height);
        }

        protected override void Report(Device d, int announced, List<Point?> slots)
        {
            double high = d.High;
            var at = slots.Where(p => p != null).Select(p => p.Value).ToList();
            watch.Feed(at.Count, at.Count == 0 ? 0 : at[0].X / high, at.Count == 0 ? 0 : at[0].Y / high, Now);
            Follow(d, at);
            if (watch.Down && !timer.IsEnabled) timer.Start();
        }
    }

    // Two fingers sideways on the trackpad. Distances are parts of its width.
    class PageSwipe
    {
        const double Start = 0.015;
        bool done; int fingers; double x0, y0, lastX;
        readonly Queue<KeyValuePair<long, double>> trail = new Queue<KeyValuePair<long, double>>();

        public bool Sliding { get; private set; }
        public bool Idle { get { return !done && fingers == 0; } }
        public event Action Began;
        public event Action<double> Slid;      // how far to the right since the last time
        public event Action<double> Released;  // speed to the right, in trackpad widths a second

        public void Feed(IList<Point> p, long now)
        {
            if (Sliding && p.Count != 2) Release(now, p.Count < 2); // a third finger means the apps, not the pages
            if (p.Count == 0) { done = false; fingers = 0; return; }
            if (p.Count > 2 || (fingers == 2 && p.Count < 2)) done = true; // another gesture, or this one is over
            fingers = done ? p.Count : fingers;
            if (done) return;
            if (p.Count < 2) { fingers = p.Count; return; }
            double x = (p[0].X + p[1].X) / 2, y = (p[0].Y + p[1].Y) / 2;
            if (fingers != 2) { fingers = 2; x0 = x; y0 = y; return; }
            if (!Sliding)
            {
                double dx = Math.Abs(x - x0), dy = Math.Abs(y - y0);
                if (dx > Start && dx > dy * 1.3) { Sliding = true; trail.Clear(); lastX = x; Began(); }
                else if (dy > Start * 2) { done = true; return; } // up or down
                else return;
            }
            trail.Enqueue(new KeyValuePair<long, double>(now, x));
            while (now - trail.Peek().Key > 80) trail.Dequeue();
            Slid(x - lastX); lastX = x;
        }

        void Release(long now, bool lifted)
        {
            Sliding = false; done = true;
            var first = trail.Peek(); double s = (now - first.Key) / 1000.0;
            Released(lifted && s > 0.005 ? (lastX - first.Value) / s : 0);
        }

        public void Stop(long now) { if (Sliding) Release(now, false); done = false; fingers = 0; }
    }

    // Two fingers on the trackpad, for the pages of the home screen. Read from the trackpad itself,
    // because Windows goes on scrolling after they are lifted, and does not tell it from a mouse wheel.
    class PagePad : ContactReader
    {
        public readonly PageSwipe Swipe = new PageSwipe();
        readonly PadFrame frame = new PadFrame();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
        long seen, two;

        public PagePad() : base(5)
        {
            // Without reports in the middle of a swipe, the trackpad was taken away.
            timer.Tick += delegate { if (Swipe.Sliding && Now - seen > 700) Swipe.Stop(Now); if (!Swipe.Sliding) timer.Stop(); };
        }

        public void Set(bool on, IntPtr target) { Listen(on, target); if (!on) { Swipe.Stop(Now); timer.Stop(); } }

        // Whether a turn of the wheel comes from two fingers, also shortly after they were lifted.
        public bool Scrolls { get { return Now - two < 150; } }

        protected override bool Wanted(int announced)
        {
            if (announced > 1) two = Now;
            if (!Swipe.Idle || announced != 1) return true;
            frame.Skip();
            return false;
        }

        protected override void Report(Device d, int announced, List<Point?> slots)
        {
            seen = Now;
            var all = frame.Take(announced, slots.Select(p => p == null ? p : new Point(p.Value.X / d.Wide, p.Value.Y / d.Wide)).ToList());
            if (all != null) Swipe.Feed(all, Now);
            if (Swipe.Sliding && !timer.IsEnabled) timer.Start();
        }
    }

    // The open windows as cards, on top of the home screen. Tap a card to open it, swipe it up or
    // tap its cross to close it, swipe sideways for more, tap beside the cards for the home screen.
    class Switcher : Grid
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct THUMBNAIL { public int flags; public Native.RECT to, from; public byte opacity; public int visible, clientOnly; }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMBNAIL p);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out Native.POINT size);

        class Card
        {
            public IntPtr Window, Picture; public AppEntry App;
            public StackPanel View; public Border Frame; public TextBlock Name; public FrameworkElement Cross;
            public readonly TranslateTransform Lift = new TranslateTransform();
            public DateTime? Asked; // when it was told to close
        }

        readonly Controller ctl; readonly HomeWindow home;
        readonly List<Card> cards = new List<Card>();
        readonly Canvas strip = new Canvas { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly TranslateTransform shift = new TranslateTransform();
        readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 26), Height = 10 };
        readonly StackPanel none = new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }, slide = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        int page, pages = 1; DateTime? leaving; string only;
        bool down, dragging, vertical; Point start; double startShift; Card held; bool onCross;

        public bool IsOpen { get { return Visibility == Visibility.Visible; } }

        public Switcher(Controller c, HomeWindow h)
        {
            ctl = c; home = h;
            Visibility = Visibility.Collapsed;
            Background = new SolidColorBrush(Color.FromArgb(243, 10, 22, 28)); ClipToBounds = true;
            strip.RenderTransform = shift;
            none.Children.Add(new TextBlock { Text = "No open apps", FontSize = 34, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center });
            none.Children.Add(new TextBlock { Text = "Tap anywhere to go home", FontSize = 19, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) });
            Children.Add(strip); Children.Add(dots); Children.Add(none);
            SizeChanged += delegate { if (IsOpen) Arrange(); };
            watch.Tick += delegate { Refresh(); };
            slide.Tick += delegate
            {
                double left = -page * ActualWidth - shift.X;
                if (Math.Abs(left) < 1) { shift.X += left; slide.Stop(); } else shift.X += left * 0.28;
                PlacePictures();
            };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Press(e); };
            MouseMove += delegate(object s, MouseEventArgs e) { if (down) Drag(e.GetPosition(this)); };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (down) Release(e.GetPosition(this)); };
            LostMouseCapture += delegate { if (down) Cancel(); };
            MouseWheel += delegate(object s, MouseWheelEventArgs e) { e.Handled = true; if (!down) GoTo(page + (e.Delta < 0 ? 1 : -1)); };
        }

        // All windows, or those of one app.
        public void Open(string app)
        {
            Close();
            only = app;
            Visibility = Visibility.Visible;
            page = 0; shift.X = 0;
            Refresh();
            if (cards.Count == 0) Arrange();
            watch.Start();
        }

        public void Close()
        {
            if (!IsOpen) return;
            Visibility = Visibility.Collapsed; // first, so losing the pointer does nothing more
            watch.Stop(); slide.Stop(); leaving = null;
            down = false; ReleaseMouseCapture();
            foreach (var c in cards) DropPicture(c);
            cards.Clear(); strip.Children.Clear();
        }

        static void DropPicture(Card c) { if (c.Picture != IntPtr.Zero) DwmUnregisterThumbnail(c.Picture); c.Picture = IntPtr.Zero; }

        // Keeps the cards in their places while windows come and go.
        void Refresh()
        {
            if (leaving != null && (DateTime.UtcNow - leaving.Value).TotalMilliseconds > 600) { Close(); return; }
            if (down || leaving != null) return;
            // Still there a while after it was told to close: it probably asks something, such as to save.
            var asks = cards.FirstOrDefault(c => c.Asked != null && (DateTime.UtcNow - c.Asked.Value).TotalMilliseconds > 1500);
            var open = ctl.OpenWindows();
            if (only != null) open = open.Where(w => ctl.AppOf(w).Id == only).ToList();
            if (asks != null && open.Contains(asks.Window)) { asks.Asked = null; Leave(asks); return; }
            bool changed = false;
            foreach (var c in cards.ToList())
            {
                if (open.Contains(c.Window)) continue;
                DropPicture(c); changed = true;
                cards.Remove(c); strip.Children.Remove(c.View);
            }
            foreach (var w in open.Where(w => !cards.Any(c => c.Window == w)))
            {
                cards.Add(Make(w)); changed = true;
            }
            if (changed) Arrange();
        }

        static Brush Solid(byte r, byte g, byte b) { var s = new SolidColorBrush(Color.FromRgb(r, g, b)); s.Freeze(); return s; }

        Card Make(IntPtr w)
        {
            var c = new Card { Window = w, App = ctl.AppOf(w) };
            var head = new DockPanel { Height = 44, Margin = new Thickness(0, 0, 0, 6) };
            var cross = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = Solid(53, 82, 90) };
            cross.Child = new TextBlock { Text = "\uE711", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            c.Cross = cross;
            DockPanel.SetDock(cross, Dock.Right); head.Children.Add(cross);
            var icon = HomeWindow.Plate(c.App, 34); icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Left); head.Children.Add(icon);
            c.Name = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            head.Children.Add(c.Name);
            c.Frame = new Border { Background = Solid(32, 48, 55) };
            c.View = new StackPanel { Background = Brushes.Transparent, Tag = c, RenderTransform = c.Lift };
            c.View.Children.Add(head); c.View.Children.Add(c.Frame);
            strip.Children.Add(c.View);
            if (DwmRegisterThumbnail(home.Handle, w, out c.Picture) != 0) c.Picture = IntPtr.Zero;
            Native.POINT size;
            if (c.Picture == IntPtr.Zero || DwmQueryThumbnailSourceSize(c.Picture, out size) != 0 || size.x < 1)
            {
                var instead = HomeWindow.Plate(c.App, 96); instead.VerticalAlignment = VerticalAlignment.Center;
                c.Frame.Child = instead;
            }
            return c;
        }

        void Arrange()
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) { UpdateLayout(); w = ActualWidth; h = ActualHeight; }
            if (w < 1 || h < 1) return;
            int cols = w > h ? 3 : 2, rows = w > h ? 2 : 3, per = cols * rows;
            const double side = 72, gapX = 36, gapY = 30, head = 50, edge = 48;
            double cw = (w - 2 * side - gapX * (cols - 1)) / cols, ch = Math.Min(cw * h / w, (h - 2 * edge - gapY * (rows - 1)) / rows - head);
            double top = (h - rows * (ch + head) - gapY * (rows - 1)) / 2;
            pages = Math.Max(1, (cards.Count + per - 1) / per);
            page = Math.Min(page, pages - 1);
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i]; int k = i % per;
                c.View.Width = cw; c.Frame.Height = ch;
                Canvas.SetLeft(c.View, (i / per) * w + side + (k % cols) * (cw + gapX)); Canvas.SetTop(c.View, top + (k / cols) * (ch + head + gapY));
                string title = cards.Count(o => o.App.Id == c.App.Id) > 1 ? Native.TitleOf(c.Window) : "";
                c.Name.Text = title == "" ? c.App.Name : title;
                System.Windows.Automation.AutomationProperties.SetName(c.View, c.Name.Text);
                System.Windows.Automation.AutomationProperties.SetName(c.Cross, "Close " + c.Name.Text);
            }
            none.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!slide.IsEnabled) shift.X = -page * w;
            ShowDots();
            UpdateLayout();
            PlacePictures();
        }

        void ShowDots()
        {
            dots.Children.Clear();
            for (int i = 0; pages > 1 && i < pages; i++) dots.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(5, 0, 5, 0), Fill = Brushes.White, Opacity = i == page ? 1 : 0.4 });
        }

        void GoTo(int p) { page = Math.Max(0, Math.Min(pages - 1, p)); ShowDots(); slide.Start(); }

        // Windows draws the pictures over this window, so they have to be told where the cards are.
        void PlacePictures()
        {
            var source = HwndSource.FromHwnd(home.Handle);
            if (source == null) return;
            var m = source.CompositionTarget.TransformToDevice;
            foreach (var c in cards.Where(x => x.Picture != IntPtr.Zero))
            {
                var r = c.Frame.TransformToAncestor(home).TransformBounds(new Rect(0, 0, c.Frame.ActualWidth, c.Frame.ActualHeight));
                r.Transform(m);
                Native.POINT size; double w = r.Width, h = r.Height;
                if (DwmQueryThumbnailSourceSize(c.Picture, out size) == 0 && size.x > 0 && size.y > 0)
                {
                    double z = Math.Min(w / size.x, h / size.y);
                    w = size.x * z; h = size.y * z;
                }
                double x = r.X + (r.Width - w) / 2, y = r.Y + (r.Height - h) / 2;
                var p = new THUMBNAIL { flags = 1 | 4 | 8, visible = 1, opacity = (byte)(c.Asked != null ? 90 : Math.Max(60, 255 + c.Lift.Y)) };
                p.to = new Native.RECT { left = (int)Math.Round(x), top = (int)Math.Round(y), right = (int)Math.Round(x + w), bottom = (int)Math.Round(y + h) };
                DwmUpdateThumbnailProperties(c.Picture, ref p);
            }
        }

        void Press(MouseButtonEventArgs e)
        {
            if (leaving != null) return;
            held = null; onCross = false;
            for (var d = e.OriginalSource as DependencyObject; d != null && d != this; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                var f = d as FrameworkElement;
                if (f == null) continue;
                if (f.Tag is Card) { held = (Card)f.Tag; break; }
                if (cards.Any(c => c.Cross == f)) onCross = true;
            }
            down = true; dragging = vertical = false;
            start = e.GetPosition(this); startShift = shift.X; slide.Stop();
            CaptureMouse();
        }

        void Drag(Point p)
        {
            double dx = p.X - start.X, dy = p.Y - start.Y;
            if (!dragging)
            {
                if (Math.Abs(dx) + Math.Abs(dy) < 14) return;
                dragging = true; vertical = held != null && held.Asked == null && -dy > Math.Abs(dx);
            }
            if (vertical) held.Lift.Y = Math.Min(0, dy);
            else shift.X = startShift + (startShift + dx > 0 || startShift + dx < -(pages - 1) * ActualWidth ? dx / 3 : dx);
            PlacePictures();
        }

        void Release(Point p)
        {
            down = false; ReleaseMouseCapture();
            double dx = p.X - start.X, dy = p.Y - start.Y;
            if (dragging && vertical)
            {
                if (-dy > 90) Ask(held);
                held.Lift.Y = 0; PlacePictures();
            }
            else if (dragging) GoTo(dx < -60 ? page + 1 : dx > 60 ? page - 1 : page);
            else if (held == null) Close();
            else if (onCross) { Ask(held); PlacePictures(); }
            else Leave(held);
        }

        void Cancel() { down = false; if (held != null) held.Lift.Y = 0; GoTo(page); }

        void Ask(Card c) { if (c.Asked == null) { c.Asked = DateTime.UtcNow; ctl.CloseWindow(c.Window); } }

        // The cards stay until the app is in front, so the home screen does not flash in between.
        void Leave(Card c) { leaving = DateTime.UtcNow; ctl.SwitchTo(c.Window); }
    }

    enum Zone { None, Reorder, Folder, Dock, PageBack, PageForward }

    class HomeWindow : Window
    {
        readonly Controller ctl;
        readonly Grid root = new Grid();
        readonly Canvas strip = new Canvas();
        readonly Grid pageArea = new Grid();
        readonly TranslateTransform shift = new TranslateTransform();
        readonly StackPanel dots = new StackPanel();
        readonly StackPanel dockPanel = new StackPanel();
        readonly TextBlock clock = new TextBlock(), date = new TextBlock(), battery = new TextBlock(), charging = Glyph("\uE945", 15);
        readonly TextBlock weather = new TextBlock(), language = new TextBlock();
        readonly Ellipse trayDot = new Ellipse { Width = 9, Height = 9, Fill = Brushes.Orange, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0), Visibility = Visibility.Collapsed };
        Border trayButton, languageButton;
        readonly TextBox search = new TextBox();
        readonly Grid overlay = new Grid();
        readonly Switcher switcher;
        readonly DispatcherTimer hold = new DispatcherTimer(DispatcherPriority.Normal); // lower ones wait while a finger is on the screen
        double zoom = 1;
        int page, pages = 1;
        int cols = 1, rows = 1; double stepX = 1, stepY = 1;

        // The press in progress.
        bool pressed, dragging, lifted, vertical, rebuildLater;
        Point start, last; double startShift, startScroll;
        FrameworkElement pressArea, pressedTile;

        // The icon being carried, the icons around it, and the open place kept for it (-1: none).
        readonly Border dock = new Border();
        readonly Canvas dragLayer = new Canvas { IsHitTestVisible = false };
        readonly DispatcherTimer dwell = new DispatcherTimer(DispatcherPriority.Normal);
        object carried; FrameworkElement ghost;
        List<FrameworkElement> others = new List<FrameworkElement>();
        int gap = -1, startGap = -1, zoneIndex = -1;
        Zone zone; bool zoneReady;

        // Edit mode: icons move without being held first and have a badge that takes them away.
        bool editing, onBadge;
        FrameworkElement topButtons, editBar;
        static readonly object Badge = new object();
        readonly Random random = new Random();

        // The folder that is open, if any.
        Folder openFolder; Border folderPanel; TextBox folderName; WrapPanel folderTiles; ScrollViewer folderScroll;

        public IntPtr Handle { get { return new WindowInteropHelper(this).Handle; } }

        public HomeWindow(Controller c)
        {
            ctl = c;
            switcher = new Switcher(c, this);
            Title = "Tablet Home";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
            Foreground = Brushes.White; Background = Brushes.Black;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            Stylus.SetIsTapFeedbackEnabled(this, false);
            Content = root;
            root.Focusable = true; root.FocusVisualStyle = null; // keeps the keyboard here, for typing to search
            PreviewTextInput += TypeToSearch;
            Build();
            TrackRoot();
            SizeChanged += delegate { if (pressed) CancelPress(); Rebuild(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = !ctl.Exiting; };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && !ctl.ClosingStart) { switcher.Close(); EndEdit(); search.Text = ""; overlay.Visibility = Visibility.Collapsed; } };
            SourceInitialized += delegate { Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) | 0x80); };
        }

        static Brush Tint(byte a, byte v) { var b = new SolidColorBrush(Color.FromArgb(a, v, v, v)); b.Freeze(); return b; }

        // Typing anywhere on the home screen searches, like in the Start menu.
        void TypeToSearch(object s, TextCompositionEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox || pressed || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
            e.Handled = true;
            switcher.Close();
            overlay.Visibility = Visibility.Collapsed;
            search.Focus();
            search.Text += e.Text;
            search.CaretIndex = search.Text.Length;
        }

        bool keyboardShown;
        void StartSearch()
        {
            search.Focus();
            search.CaretIndex = search.Text.Length;
            if (Controller.IsDetached()) { keyboardShown = true; TouchKeyboard.Show(Handle, true); }
        }

        void Build()
        {
            RefreshWallpaper();
            root.Children.Add(new Border { Background = Tint(95, 0) });

            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition());
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(g);

            // Header: clock on the left, search in the middle, battery and buttons on the right.
            var head = new Grid { Margin = new Thickness(40, 24, 40, 8) };
            // The right column keeps room for its buttons when the screen is upright.
            for (int i = 0; i < 3; i++) head.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 1 ? new GridLength(1.3, GridUnitType.Star) : new GridLength(1, GridUnitType.Star), MinWidth = i == 2 ? 450 : 0 });
            g.Children.Add(head);
            var time = new StackPanel { Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 48 };
            OnTap(time, "Notifications and calendar", delegate { ctl.Shortcut(Controller.KeyNotifications); });
            clock.FontSize = 46; clock.FontWeight = FontWeights.SemiBold;
            date.FontSize = 17; date.Opacity = 0.9;
            time.Children.Add(clock);
            var under = new DockPanel();
            under.Children.Add(date);
            weather.FontSize = 17; weather.Opacity = 0.9; weather.Padding = new Thickness(8, 0, 8, 6); weather.Background = Brushes.Transparent; weather.TextTrimming = TextTrimming.CharacterEllipsis;
            OnTap(weather, "Weather and alerts", delegate { ctl.Shortcut(Controller.KeyWidgets); });
            under.Children.Add(weather);
            time.Children.Add(under);
            head.Children.Add(time);

            var box = new Border { CornerRadius = new CornerRadius(24), Height = 48, Background = Tint(70, 255), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
            var inner = new Grid();
            var hint = new TextBlock { Text = "Search apps", FontSize = 18, Opacity = 0.8, Margin = new Thickness(22, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            search.Background = Brushes.Transparent; search.BorderThickness = new Thickness(0); search.Foreground = Brushes.White; search.CaretBrush = Brushes.White;
            search.FontSize = 18; search.Padding = new Thickness(18, 0, 18, 0); search.VerticalContentAlignment = VerticalAlignment.Center;
            search.TextChanged += delegate { hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed; page = 0; Rebuild(); };
            search.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter && search.Text.Trim() != "") { var a = Found(search.Text.Trim()).FirstOrDefault(); if (a != null) Open(a); } };
            // For files, settings and the web. Shows while searching; only its symbol when there is little room.
            var more = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var moreText = new TextBlock { Text = "Search Windows", FontSize = 15, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            more.Children.Add(Glyph("\uE721", 16)); more.Children.Add(moreText);
            var windowsSearch = new Border { Height = 36, CornerRadius = new CornerRadius(18), Background = Tint(80, 255), Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 6, 0), Child = more, Visibility = Visibility.Collapsed };
            OnTap(windowsSearch, "Search Windows", delegate { string q = search.Text.Trim(); search.Text = ""; root.Focus(); ctl.SearchWindows(q); });
            Action offer = delegate { windowsSearch.Visibility = search.IsKeyboardFocused || search.Text != "" ? Visibility.Visible : Visibility.Collapsed; };
            search.TextChanged += delegate { offer(); };
            search.GotKeyboardFocus += delegate { EndEdit(); offer(); };
            search.LostKeyboardFocus += delegate { offer(); if (keyboardShown) { keyboardShown = false; TouchKeyboard.Show(Handle, false); } };
            box.SizeChanged += delegate { moreText.Visibility = box.ActualWidth > 360 ? Visibility.Visible : Visibility.Collapsed; };
            inner.ColumnDefinitions.Add(new ColumnDefinition()); inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(windowsSearch, 1);
            inner.Children.Add(search); inner.Children.Add(hint); inner.Children.Add(windowsSearch); box.Child = inner;
            Grid.SetColumn(box, 1); head.Children.Add(box);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            // Always shows its symbol, so it can be tapped even without a battery reading.
            var status = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            status.Children.Add(Glyph("\uE9E9", 20));
            battery.FontSize = 17; battery.VerticalAlignment = VerticalAlignment.Center; battery.Margin = new Thickness(8, 0, 0, 0);
            status.Children.Add(battery);
            charging.Visibility = Visibility.Collapsed;
            status.Children.Add(charging);
            var quick = new Border { Height = 48, CornerRadius = new CornerRadius(24), Background = Tint(70, 255), Padding = new Thickness(14, 0, 14, 0), Child = status };
            OnTap(quick, "Quick Settings", delegate { ctl.Shortcut(Controller.KeyQuickSettings); });
            right.Children.Add(quick);
            languageButton = (Border)RoundButton("", "Switch keyboard language", delegate { ctl.Shortcut(Controller.KeyLanguage); });
            language.FontSize = 14; language.FontWeight = FontWeights.SemiBold; language.HorizontalAlignment = HorizontalAlignment.Center; language.VerticalAlignment = VerticalAlignment.Center;
            languageButton.Child = language;
            right.Children.Add(languageButton);
            trayButton = (Border)RoundButton("\uE70D", "Taskbar icons", ShowTrayIcons);
            var arrow = trayButton.Child; trayButton.Child = null;
            var both = new Grid(); both.Children.Add(arrow); both.Children.Add(trayDot); trayButton.Child = both;
            trayButton.Visibility = Visibility.Collapsed;
            right.Children.Add(trayButton);
            InputLanguageManager.Current.InputLanguageChanged += delegate { ShowLanguage(); };
            right.Children.Add(RoundButton("\uE71D", "Widgets", delegate { ctl.Shortcut(Controller.KeyWidgets); }));
            right.Children.Add(RoundButton("\uE7C4", "Open apps", ctl.ShowSwitcher));
            right.Children.Add(RoundButton("\uE7F4", "Windows desktop", delegate { ctl.ShowDesktop(); }));
            right.Children.Add(RoundButton("\uE7E8", "Power", ShowPowerMenu));
            Grid.SetColumn(right, 2); head.Children.Add(right);
            topButtons = right;
            var edit = new DockPanel { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            var done = new Border { Height = 48, CornerRadius = new CornerRadius(24), Background = Brushes.White, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(16, 0, 0, 0) };
            done.Child = new TextBlock { Text = "Done", FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center };
            OnTap(done, "Done", EndEdit);
            DockPanel.SetDock(done, Dock.Right); edit.Children.Add(done);
            var hintText = new TextBlock { Text = "Drag to move. Hidden apps stay in Search.", FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            edit.Children.Add(new Border { Height = 48, CornerRadius = new CornerRadius(24), Background = Tint(130, 0), Padding = new Thickness(18, 0, 18, 0), HorizontalAlignment = HorizontalAlignment.Right, Child = hintText });
            Grid.SetColumn(edit, 2); head.Children.Add(edit);
            editBar = edit;

            // Swipeable pages.
            pageArea.Background = Brushes.Transparent; pageArea.ClipToBounds = true;
            strip.RenderTransform = shift; strip.HorizontalAlignment = HorizontalAlignment.Left; strip.VerticalAlignment = VerticalAlignment.Top;
            pageArea.Children.Add(strip);
            pageArea.SizeChanged += delegate { Rebuild(); };
            Grid.SetRow(pageArea, 1); g.Children.Add(pageArea);
            Track(pageArea);

            dots.Orientation = Orientation.Horizontal; dots.HorizontalAlignment = HorizontalAlignment.Center; dots.Margin = new Thickness(0, 6, 0, 12); dots.Height = 10;
            Grid.SetRow(dots, 2); g.Children.Add(dots);

            dock.CornerRadius = new CornerRadius(30); dock.Background = Tint(80, 255); dock.HorizontalAlignment = HorizontalAlignment.Center; dock.Margin = new Thickness(0, 0, 0, 26); dock.Padding = new Thickness(14, 12, 14, 12); dock.MinHeight = 104; dock.MinWidth = 120;
            dockPanel.Orientation = Orientation.Horizontal; dock.Child = dockPanel;
            Grid.SetRow(dock, 3); g.Children.Add(dock);
            Track(dock);

            overlay.Background = Tint(150, 0); overlay.Visibility = Visibility.Collapsed;
            bool overlayDown = false;
            overlay.IsVisibleChanged += delegate { overlayDown = false; if (overlay.Visibility != Visibility.Visible) LeaveFolder(); };
            overlay.MouseLeftButtonDown += delegate { overlayDown = true; };
            overlay.MouseLeftButtonUp += delegate { if (overlayDown) overlay.Visibility = Visibility.Collapsed; };
            root.Children.Add(overlay);
            root.Children.Add(dragLayer);
            root.Children.Add(switcher);
        }

        DateTime wallpaperStamp = DateTime.MaxValue;

        public void RefreshWallpaper()
        {
            // A missing file reports a fixed old date, so this is safe without an existence check.
            var stamp = File.GetLastWriteTimeUtc(WallpaperPath);
            if (stamp == wallpaperStamp) return;
            wallpaperStamp = stamp;
            root.Background = Wallpaper();
        }

        static readonly string WallpaperPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");

        static Brush Wallpaper()
        {
            try
            {
                var b = new BitmapImage();
                // IgnoreImageCache: the path stays the same when the picture changes.
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 1920; b.UriSource = new Uri(WallpaperPath); b.EndInit(); b.Freeze();
                return new ImageBrush(b) { Stretch = Stretch.UniformToFill };
            }
            catch { return new LinearGradientBrush(Color.FromRgb(38, 70, 140), Color.FromRgb(110, 60, 130), 60); }
        }

        FrameworkElement RoundButton(string glyph, string tip, Action act)
        {
            var b = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = Tint(70, 255), Margin = new Thickness(8, 0, 0, 0), ToolTip = tip };
            b.Child = Glyph(glyph, 20);
            OnTap(b, tip, act);
            return b;
        }

        static TextBlock Glyph(string glyph, double size)
        {
            return new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }

        static void OnTap(FrameworkElement f, string name, Action act)
        {
            System.Windows.Automation.AutomationProperties.SetName(f, name);
            f.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; act(); };
        }

        // One gesture handler covers tap, hold, dragging icons, page swipe and pull down to search,
        // for touch, pen and mouse. The root element takes the pointer, because the panel a drag
        // started in may close while the finger is still down.
        void Track(FrameworkElement area) { area.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { Press(area, e); }; }

        void TrackRoot()
        {
            root.MouseMove += delegate(object s, MouseEventArgs e) { if (pressed) PointerMoved(e.GetPosition(root)); };
            root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (pressed) Release(e.GetPosition(root)); };
            // A right click opens the menu at once, where a finger has to hold.
            root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                var tile = pressed || editing ? null : FindTile(e.OriginalSource as DependencyObject);
                if (tile != null && tile.Tag is AppEntry) { e.Handled = true; ShowMenu((AppEntry)tile.Tag); }
            };
            root.LostMouseCapture += delegate(object s, MouseEventArgs e) { if (pressed && e.OriginalSource == root) CancelPress(); };
            IsVisibleChanged += delegate { if (pressed) CancelPress(); if (!IsVisible) MovedOn(); };
            pageArea.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                // Two fingers up or down on the trackpad do nothing here; a mouse wheel turns the pages.
                if (ctl.PadScrolls || ContactReader.Now - padScrolled < 250) { padScrolled = ContactReader.Now; return; }
                if (pressed) return;
                int n = Math.Max(0, Math.Min(pages - 1, page + (e.Delta < 0 ? 1 : -1)));
                if (n != page) { page = n; GoToPage(true); }
            };
            hold.Interval = TimeSpan.FromMilliseconds(550);
            hold.Tick += delegate
            {
                hold.Stop();
                if (!pressed || dragging) return;
                if (pressedTile == null) { EndPress(); root.ReleaseMouseCapture(); StartEdit(); return; }
                lifted = true; pressedTile.Opacity = 1; Grow(pressedTile, 1.12);
            };
            dwell.Tick += delegate { dwell.Stop(); Dwelled(); };
        }

        static void Grow(FrameworkElement f, double scale)
        {
            f.RenderTransformOrigin = new Point(0.5, 0.4);
            f.RenderTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        }

        void Press(FrameworkElement area, MouseButtonEventArgs e)
        {
            if (pressed) EndPress();
            var tile = FindTile(e.OriginalSource as DependencyObject);
            onBadge = IsBadge(e.OriginalSource as DependencyObject);
            root.Focus();
            pressed = true; dragging = lifted = vertical = false;
            pressArea = area;
            start = last = e.GetPosition(root);
            startShift = shift.X;
            startScroll = folderScroll != null ? folderScroll.VerticalOffset : 0;
            pressedTile = tile;
            if (tile != null) tile.Opacity = 0.6;
            if (!editing && (tile != null || (area == pageArea && search.Text == ""))) hold.Start();
            root.CaptureMouse();
        }

        void PointerMoved(Point p)
        {
            last = p;
            if (carried != null) { Carry(p); return; }
            double dx = p.X - start.X, dy = p.Y - start.Y;
            if (lifted)
            {
                // Search results have an order of their own, so they cannot be rearranged.
                var a = pressedTile.Tag as AppEntry;
                if (Math.Abs(dx) + Math.Abs(dy) > 12 && search.Text == "" && (a == null || ctl.IsInstalled(a.Id))) { PickUp(); Carry(p); }
                return;
            }
            if (!dragging && editing && pressedTile != null && Math.Abs(dx) + Math.Abs(dy) > 14 && CanArrange(pressedTile.Tag)) { PickUp(); Carry(p); return; }
            if (!dragging && Math.Abs(dx) + Math.Abs(dy) > 14) { dragging = true; vertical = dy > Math.Abs(dx); hold.Stop(); if (pressedTile != null) pressedTile.Opacity = 1; }
            if (!dragging) return;
            if (pressArea == folderPanel) folderScroll.ScrollToVerticalOffset(startScroll - dy);
            if (pressArea != pageArea) return;
            if (Math.Abs(dx) >= dy) vertical = false; // a sideways swipe may start with a small dip
            if (vertical) return;
            if ((page == 0 && dx > 0) || (page == pages - 1 && dx < 0)) dx *= 0.3;
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            shift.X = startShift + dx;
        }

        void Release(Point p)
        {
            var tag = pressedTile == null ? null : pressedTile.Tag;
            bool wasDrag = dragging, wasLifted = lifted;
            var area = pressArea;
            double dx = p.X - start.X, dy = p.Y - start.Y;
            if (carried != null) { Carry(p); DropAt(p); EndPress(); root.ReleaseMouseCapture(); return; }
            EndPress(); root.ReleaseMouseCapture();
            if (wasDrag)
            {
                if (area != pageArea) return;
                if (vertical && dy > Math.Abs(dx)) { if (dy >= 90) StartSearch(); return; }
                if (dx < -70 && page < pages - 1) page++;
                else if (dx > 70 && page > 0) page--;
                GoToPage(true);
            }
            else if (editing && onBadge && tag is AppEntry) TakeAway((AppEntry)tag, area == dock);
            else if (tag is Folder) OpenFolder((Folder)tag);
            else if (editing) { if (tag == null && area == pageArea) EndEdit(); }
            else if (tag != null && wasLifted) ShowMenu((AppEntry)tag);
            else if (tag != null) { overlay.Visibility = Visibility.Collapsed; Open((AppEntry)tag); }
        }

        void CancelPress() { EndPress(); root.ReleaseMouseCapture(); GoToPage(true); }

        void EndPress()
        {
            hold.Stop(); dwell.Stop();
            pressed = dragging = lifted = false;
            if (pressedTile != null) { pressedTile.Opacity = 1; Grow(pressedTile, 1); }
            pressedTile = null;
            if (carried != null)
            {
                carried = null; zone = Zone.None; zoneIndex = -1; zoneReady = false;
                dragLayer.Children.Clear();
                dock.Background = Tint(80, 255);
                rebuildLater = true; // also puts back everything that moved aside
            }
            if (rebuildLater) { rebuildLater = false; Rebuild(); }
        }

        void StartEdit() { if (!editing) SetEdit(true); }
        void EndEdit() { if (editing) SetEdit(false); }
        void SetEdit(bool on)
        {
            editing = on;
            editBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            topButtons.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            Rebuild();
        }

        bool CanArrange(object item) { var a = item as AppEntry; return a == null || ctl.IsInstalled(a.Id); }

        // Asks what a badge should do. From the Dock an app goes back to the pages, from the pages or
        // a folder it is hidden. Uninstalling is left to Windows.
        void TakeAway(AppEntry a, bool fromDock)
        {
            var folder = openFolder;
            LeaveFolder();
            overlay.Children.Clear();
            var panel = new StackPanel { Width = 320 };
            panel.Children.Add(new TextBlock { Text = a.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(20, 18, 20, 12), TextTrimming = TextTrimming.CharacterEllipsis });
            panel.Children.Add(MenuRow(fromDock ? "Remove from Dock" : "Hide from home screen", delegate
            {
                if (fromDock) ctl.Set.Dock.Remove(a.Id); else Layout.Hide(ctl.Set, a.Id);
                if (folder != null && FolderApps(folder).Count > 0) OpenFolder(folder);
            }));
            panel.Children.Add(MenuRow("Uninstall in Windows Settings", delegate { ctl.OpenUninstall(); }));
            ShowPanel(panel);
        }

        static bool IsBadge(DependencyObject d)
        {
            for (; d is Visual; d = VisualTreeHelper.GetParent(d)) { var f = d as FrameworkElement; if (f != null && f.Tag == Badge) return true; }
            return false;
        }

        // The icon of a tile in edit mode: it wiggles, and an app that has a place here gets a badge.
        FrameworkElement Editable(FrameworkElement icon, AppEntry app, bool inDock)
        {
            var g = new Grid { Width = 80, Height = 80, HorizontalAlignment = HorizontalAlignment.Center };
            g.Children.Add(icon);
            if (app != null && (!inDock || ctl.Set.Dock.Contains(app.Id)))
            {
                var dot = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Tint(255, 232), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                dot.Child = new Border { Width = 13, Height = 2.5, Background = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                // Larger than it looks, so a finger finds it.
                var badge = new Border { Width = 48, Height = 48, Margin = new Thickness(-22, -22, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Tag = Badge, Child = dot };
                System.Windows.Automation.AutomationProperties.SetName(badge, "Hide or uninstall " + app.Name);
                g.Children.Add(badge);
            }
            if (!SystemParameters.ClientAreaAnimation) return g; // animations are turned off in Windows
            var turn = new RotateTransform(); g.RenderTransform = turn; g.RenderTransformOrigin = new Point(0.5, 0.5);
            double way = random.Next(2) == 0 ? 1.6 : -1.6;
            var wiggle = new DoubleAnimation(-way, way, TimeSpan.FromMilliseconds(130 + random.Next(40))) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(random.Next(150)) };
            Timeline.SetDesiredFrameRate(wiggle, 30);
            turn.BeginAnimation(RotateTransform.AngleProperty, wiggle);
            return g;
        }

        void PickUp()
        {
            carried = pressedTile.Tag;
            others = strip.Children.OfType<FrameworkElement>().Where(t => t.Tag != carried).ToList();
            // An open app in the Dock can have its place on the pages as well.
            gap = startGap = strip.Children.OfType<FrameworkElement>().ToList().FindIndex(t => t.Tag == carried);
            if (startGap >= 0) strip.Children[startGap].Opacity = 0;
            Grow(pressedTile, 1);
            pressedTile.Opacity = pressArea == pageArea ? 0 : 0.25;
            ghost = Tile(carried, false);
            ghost.Opacity = 0.9;
            Grow(ghost, 1.12);
            dragLayer.Children.Add(ghost);
            zone = Zone.None; zoneIndex = -1; zoneReady = false;
        }

        // Follows the finger and works out what a drop here would do. Nothing moves until the
        // finger rests for a moment, so icons do not run away from an app on its way to a folder.
        void Carry(Point p)
        {
            Canvas.SetLeft(ghost, p.X - ghost.Width / 2); Canvas.SetTop(ghost, p.Y - 44);
            Zone z = Zone.None; int i = -1;
            if (InFolderPanel(p)) { }
            else
            {
                if (overlay.Visibility == Visibility.Visible) overlay.Visibility = Visibility.Collapsed; // dragged out of a folder
                Locate(p, out z, out i);
            }
            if (z == zone && i == zoneIndex) return;
            if (zoneReady && zone == Zone.Folder) Grow(others[zoneIndex], 1);
            zone = z; zoneIndex = i; zoneReady = false;
            dock.Background = Tint((byte)(z == Zone.Dock ? 130 : 80), 255);
            dwell.Stop();
            if (z == Zone.None || z == Zone.Dock) return;
            dwell.Interval = TimeSpan.FromMilliseconds(z == Zone.Reorder ? 220 : z == Zone.Folder ? 400 : 600);
            dwell.Start();
        }

        bool InFolderPanel(Point p) { return overlay.Visibility == Visibility.Visible && folderPanel != null && Inside(folderPanel, p, 0); }

        bool Inside(FrameworkElement f, Point p, double extra)
        {
            Point q = root.TranslatePoint(p, f);
            return q.X >= -extra && q.Y >= -extra && q.X <= f.ActualWidth + extra && q.Y <= f.ActualHeight + extra;
        }

        void Locate(Point p, out Zone z, out int i)
        {
            z = Zone.None; i = -1;
            if (Inside(dock, p, 16)) { if (carried is AppEntry) z = Zone.Dock; return; }
            Point q = root.TranslatePoint(p, pageArea);
            if (q.Y < 0 || q.Y > pageArea.ActualHeight) return;
            if (q.X < 36 && page > 0) { z = Zone.PageBack; i = page; return; }
            if (q.X > pageArea.ActualWidth - 36 && page < pages - 1) { z = Zone.PageForward; i = page; return; }
            double x = q.X - 40, y = q.Y - 14;
            int c = Math.Max(0, Math.Min(cols - 1, (int)(x / stepX))), r = Math.Max(0, Math.Min(rows - 1, (int)(y / stepY)));
            int slot = page * cols * rows + r * cols + c;
            if (slot == gap) return;
            int o = gap >= 0 && slot > gap ? slot - 1 : slot; // the icon now showing in that slot
            if (o >= others.Count) { if (gap != others.Count) { z = Zone.Reorder; i = others.Count; } return; }
            double cx = x - (c + 0.5) * stepX, cy = y - r * stepY - 40;
            if (carried is AppEntry && Math.Abs(cx) < 40 && Math.Abs(cy) < 44) { z = Zone.Folder; i = o; return; }
            i = cx < 0 ? o : o + 1;
            if (i == gap) i = -1; else z = Zone.Reorder;
        }

        void Dwelled()
        {
            if (carried == null) return;
            if (zone == Zone.Folder) { zoneReady = true; Grow(others[zoneIndex], 1.22); return; }
            if (zone == Zone.Reorder)
            {
                gap = zoneIndex;
                int per = cols * rows;
                pages = Math.Max(1, (others.Count + per) / per);
                for (int k = 0; k < others.Count; k++) Put(others[k], k < gap ? k : k + 1, true);
                GoToPage(true);
            }
            else if (zone == Zone.PageBack && page > 0) { page--; GoToPage(true); }
            else if (zone == Zone.PageForward && page < pages - 1) { page++; GoToPage(true); }
            zone = Zone.None; zoneIndex = -1;
            Carry(last); // the finger may still be resting on something
        }

        void DropAt(Point p)
        {
            if (InFolderPanel(p)) return; // let go inside its own folder
            string key = KeyOf(carried);
            var shown = HomeItems().Select(KeyOf).ToList();
            var app = carried as AppEntry;
            if (zone == Zone.Dock)
            {
                string before = null;
                foreach (FrameworkElement t in dockPanel.Children)
                    if (t.Tag is AppEntry && t.Tag != carried && t.TranslatePoint(new Point(t.ActualWidth / 2, 0), root).X > p.X) { before = KeyOf(t.Tag); break; }
                if (!Layout.PutInDock(ctl.Set, key, before, ctl.IsInstalled)) return;
            }
            else if (zone == Zone.Folder && zoneReady) { Unhide(app); Layout.PutTogether(ctl.Set, shown, KeyOf(others[zoneIndex].Tag), key); }
            else
            {
                int at = zone == Zone.Reorder ? zoneIndex : gap;
                if (at < 0 || at == startGap) return;
                Unhide(app);
                Layout.PutOnPages(ctl.Set, shown, key, at < others.Count ? KeyOf(others[at].Tag) : null);
            }
            ctl.Set.Save();
        }

        // The Dock can hold apps that are kept off the pages. Dragged out, they should stay visible.
        void Unhide(AppEntry a) { if (a != null && !ctl.OnHome(a)) { ctl.Set.Hidden.Remove(a.Id); ctl.Set.Shown.Add(a.Id); } }

        static FrameworkElement FindTile(DependencyObject d)
        {
            while (d != null)
            {
                var f = d as FrameworkElement;
                if (f != null && (f.Tag is AppEntry || f.Tag is Folder)) return f;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        static string KeyOf(object item) { var a = item as AppEntry; return a != null ? a.Id : ((Folder)item).Key; }
        static string NameOf(object item) { var a = item as AppEntry; return a != null ? a.Name : ((Folder)item).Name; }

        void Open(AppEntry a) { ctl.Launch(a); if (search.Text != "") search.Text = ""; }

        static readonly Brush PaleIconPlate = new LinearGradientBrush(Color.FromRgb(58, 134, 230), Color.FromRgb(30, 86, 176), 90);

        public static Border Plate(AppEntry a, double size)
        {
            var plate = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Background = a.IsPale ? PaleIconPlate : Tint(235, 250), HorizontalAlignment = HorizontalAlignment.Center };
            if (a.Icon != null)
            {
                var img = new Image { Source = a.Icon, Width = size * 0.675, Height = size * 0.675 };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                plate.Child = img;
            }
            else plate.Child = new TextBlock { Text = a.Name.Substring(0, 1), FontSize = size * 0.45, Foreground = Brushes.DimGray, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            return plate;
        }

        FrameworkElement Tile(object item, bool label)
        {
            var p = new StackPanel { Width = label ? 132 : 92, Tag = item, Background = Brushes.Transparent };
            System.Windows.Automation.AutomationProperties.SetName(p, NameOf(item));
            var folder = item as Folder;
            FrameworkElement icon;
            if (folder == null) icon = Plate((AppEntry)item, 80);
            else
            {
                var mini = new WrapPanel { Width = 66, Height = 66, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                foreach (var a in FolderApps(folder).Take(9)) { var m = Plate(a, 18); m.Margin = new Thickness(2); mini.Children.Add(m); }
                icon = new Border { Width = 80, Height = 80, CornerRadius = new CornerRadius(20), Background = Tint(110, 255), HorizontalAlignment = HorizontalAlignment.Center, Child = mini };
            }
            p.Children.Add(editing && CanArrange(item) ? Editable(icon, item as AppEntry, !label) : icon);
            if (label) p.Children.Add(new TextBlock
            {
                Text = NameOf(item), FontSize = 14, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 8, 4, 0)
            });
            return p;
        }

        IEnumerable<AppEntry> Found(string q)
        {
            return ctl.Apps.Where(a => a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                .OrderBy(a => a.Name.StartsWith(q, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1);
        }

        List<AppEntry> FolderApps(Folder f)
        {
            return f.Apps.Select(id => ctl.Apps.FirstOrDefault(a => a.Id == id))
                .Where(a => a != null && ctl.OnHome(a) && !ctl.Set.Dock.Contains(a.Id)).ToList();
        }

        // Apps and folders on the pages, in the saved order. Anything without a place goes last.
        List<object> HomeItems()
        {
            var filed = new HashSet<string>(ctl.Set.Folders.SelectMany(f => f.Apps));
            var items = ctl.Apps.Where(a => ctl.OnHome(a) && !ctl.Set.Dock.Contains(a.Id) && !filed.Contains(a.Id)).Cast<object>()
                .Concat(ctl.Set.Folders.Where(f => FolderApps(f).Count > 0))
                .OrderBy(NameOf, StringComparer.CurrentCultureIgnoreCase).ToDictionary(KeyOf);
            return Layout.Arrange(ctl.Set.Order, items.Keys).Select(k => items[k]).ToList();
        }

        public void Rebuild()
        {
            if (pressed) { rebuildLater = true; return; } // would replace the icon being held
            double w = pageArea.ActualWidth, h = pageArea.ActualHeight;
            if (w < 200 || h < 100) return;
            const double cw = 150, ch = 138;
            cols = Math.Max(3, Math.Min(8, (int)((w - 80) / cw))); rows = Math.Max(1, (int)((h - 10) / ch));
            stepX = (w - 80) / cols; stepY = Math.Min(170, (h - 10) / rows);
            string q = search.Text.Trim();
            var list = q != "" ? Found(q).Cast<object>().ToList() : HomeItems();
            int per = cols * rows;
            pages = Math.Max(1, (list.Count + per - 1) / per);
            page = Math.Min(page, pages - 1);
            strip.Children.Clear();
            for (int i = 0; i < list.Count; i++)
            {
                var t = Tile(list[i], true);
                Put(t, i, false);
                strip.Children.Add(t);
            }
            FillDock();
            if (openFolder != null) FillFolder();
            GoToPage(false);
        }

        // Apps that are kept in the Dock, then the other open ones. A dot marks what is open.
        void FillDock()
        {
            dockPanel.Children.Clear();
            var kept = ctl.KeptApps();
            var open = ctl.OpenApps();
            foreach (var a in kept) dockPanel.Children.Add(DockTile(a, ctl.IsRunning(a.Id)));
            if (open.Count == 0) return;
            if (kept.Count > 0) dockPanel.Children.Add(new Border { Width = 1, Height = 60, Margin = new Thickness(8, 0, 8, 0), Background = Tint(120, 255), IsHitTestVisible = false });
            int room = Layout.OpenRoom(pageArea.ActualWidth, kept.Count, open.Count);
            foreach (var a in open.Take(room)) dockPanel.Children.Add(DockTile(a, true));
            if (room == open.Count) return;
            var more = new Border { Width = 80, Height = 80, Margin = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(20), Background = Tint(110, 255), VerticalAlignment = VerticalAlignment.Top };
            more.Child = new TextBlock { Text = "+" + (open.Count - room), FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            OnTap(more, "More open apps", delegate { if (pressed) CancelPress(); ctl.ShowSwitcher(); });
            more.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            dockPanel.Children.Add(more);
        }

        FrameworkElement DockTile(AppEntry a, bool open)
        {
            var t = (StackPanel)Tile(a, false);
            // Always there, so nothing moves when an app opens. It sits in the Dock's lower edge.
            t.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(0, 3, 0, -8), Fill = Brushes.White, Opacity = open ? 1 : 0 });
            if (open) System.Windows.Automation.AutomationProperties.SetName(t, a.Name + ", open");
            return t;
        }

        public void TaskbarChanged()
        {
            if (pressed) rebuildLater = true; else FillDock();
            var s = ctl.Taskbar;
            weather.Text = s.Widgets == "" ? "" : "\u00B7  " + s.Widgets;
            trayButton.Visibility = s.AllIcons.Count > 0 || s.Hidden != null ? Visibility.Visible : Visibility.Collapsed;
            trayDot.Visibility = s.Icons.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // All icons in the taskbar's corner, also those Windows hides, side by side below the button.
        void ShowTrayIcons()
        {
            var s = ctl.Taskbar;
            if (s.AllIcons.Count == 0) { if (s.Hidden != null) ShowHiddenIcons(); return; }
            LeaveFolder();
            overlay.Children.Clear();
            var row = new WrapPanel { Margin = new Thickness(10, 4, 10, 4) };
            var stored = TrayPictures.Read();
            foreach (var i in s.AllIcons)
            {
                var e = i.Value; string name = i.Key == "" ? "Icon" : i.Key;
                var picture = ctl.TrayPicture(name, stored);
                FrameworkElement look;
                if (picture == null) look = Plate(new AppEntry { Name = name }, 44);
                else { look = new Image { Source = picture, Width = 44, Height = 44 }; RenderOptions.SetBitmapScalingMode(look, BitmapScalingMode.HighQuality); }
                row.Children.Add(TrayCell(look, name, delegate(Point below, bool menu) { ctl.PressIcon(e, name, below, menu); }));
            }
            if (s.Hidden != null && s.HiddenIcons.Count == 0) row.Children.Add(TrayCell(Glyph("\uE712", 26), "Hidden icons", delegate { overlay.Visibility = Visibility.Collapsed; ShowHiddenIcons(); })); // Windows has not made its panel yet
            int across = Math.Max(1, Math.Min(row.Children.Count, (int)((root.ActualWidth - 40) / TraySize)));
            var panel = new StackPanel { Width = across * TraySize + 20 };
            panel.Children.Add(row); trayRow = panel;
            DropBelow(trayButton, panel);
        }

        // Works like the icon on the taskbar: a click, or a right click for its own menu, where a finger holds.
        // "act" gets the place below it on the screen, and whether the menu is wanted.
        const double TraySize = 76;
        FrameworkElement trayRow;
        FrameworkElement TrayCell(FrameworkElement look, string name, Action<Point, bool> act)
        {
            var b = new Border { Width = TraySize, Height = TraySize, CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Child = look, ToolTip = name };
            var at = new Point();
            look.HorizontalAlignment = HorizontalAlignment.Center; look.VerticalAlignment = VerticalAlignment.Center;
            b.MouseEnter += delegate { b.Background = Tint(40, 255); };
            bool held = false, finger = false;
            var wait = new DispatcherTimer(DispatcherPriority.Normal) { Interval = hold.Interval };
            wait.Tick += delegate { wait.Stop(); held = true; b.Background = Tint(90, 255); };
            Action<bool> press = delegate(bool menu)
            {
                // The row stays behind a menu, and goes away for whatever a click opens.
                if (!menu) overlay.Visibility = Visibility.Collapsed;
                act(at, menu);
            };
            Action begin = delegate { held = false; wait.Stop(); wait.Start(); at = b.PointToScreen(new Point(TraySize / 2, TraySize)); };
            // In a list that can scroll, a finger only counts as the mouse button once it is lifted, and the list
            // takes the touch right away. These events tell how long the finger is really down.
            b.StylusDown += delegate { begin(); finger = true; };
            b.StylusUp += delegate { wait.Stop(); finger = false; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.StylusDevice == null) begin(); };
            // Also comes while a finger is down, when the pointer was here before. "held" lasts until the next press.
            b.MouseLeave += delegate { if (finger) return; wait.Stop(); b.Background = Brushes.Transparent; };
            b.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; at = b.PointToScreen(new Point(TraySize / 2, TraySize)); press(true); };
            OnTap(b, name, delegate { bool menu = held; wait.Stop(); held = false; b.Background = Brushes.Transparent; press(menu); });
            return b;
        }

        // Rolls a list down from below a button. A tap beside it closes it, like every panel.
        void DropBelow(FrameworkElement button, StackPanel panel)
        {
            Point p = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight + 8), root);
            var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly, MaxHeight = Math.Max(120, root.ActualHeight - p.Y - 24) };
            var move = new TranslateTransform();
            var box = new Border { Child = scroll, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)), Padding = new Thickness(0, 6, 0, 6), RenderTransform = move };
            var hole = new Grid { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(IconDrop.LeftBelow((int)p.X, (int)panel.Width, 0, (int)root.ActualWidth), p.Y, 0, 0) };
            hole.Children.Add(box); overlay.Children.Add(hole);
            overlay.Visibility = Visibility.Visible; overlay.UpdateLayout();
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-box.ActualHeight, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        void ShowHiddenIcons() { ctl.ShowHiddenIcons(trayButton.PointToScreen(new Point(trayButton.ActualWidth / 2, trayButton.ActualHeight + 8))); }

        void Put(FrameworkElement t, int slot, bool animate)
        {
            int per = cols * rows, k = slot % per;
            double x = (slot / per) * pageArea.ActualWidth + 40 + (k % cols) * stepX + (stepX - 132) / 2, y = 14 + (k / cols) * stepY;
            if (!animate) { Canvas.SetLeft(t, x); Canvas.SetTop(t, y); return; }
            t.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, TimeSpan.FromMilliseconds(180)));
            t.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(180)));
        }

        public void FirstPage() { if (pressed || editing || switcher.IsOpen || page == 0) return; page = 0; GoToPage(true); }

        // Two fingers on the trackpad pull the page along, one page for each swipe.
        long padScrolled; bool pulling; double pulled;
        public void PullBegin()
        {
            pulling = IsVisible && !pressed && !switcher.IsOpen && overlay.Visibility != Visibility.Visible && pageArea.ActualWidth > 0;
            if (!pulling) return;
            pulled = -shift.X / pageArea.ActualWidth; // also when the last swipe has not come to rest yet
            shift.BeginAnimation(TranslateTransform.XProperty, null); shift.X = -pulled * pageArea.ActualWidth;
        }
        public void Pull(double dx)
        {
            if (!pulling) return;
            if (pressed) { pulling = false; GoToPage(true); return; } // a tap would leave it halfway
            double by = -dx * 2.4, to = pulled + by; // as far as three fingers move the apps
            if (to < 0 || to > pages - 1) by *= 0.3;
            pulled = Math.Max(page - 1, Math.Min(page + 1, pulled + by));
            shift.X = -pulled * pageArea.ActualWidth;
        }
        public void PullEnd(double speed)
        {
            if (!pulling) return;
            pulling = false;
            page = SpaceSlider.Target(page, pulled, -speed, pages);
            GoToPage(true);
        }

        void GoToPage(bool animate)
        {
            double to = -page * pageArea.ActualWidth;
            if (animate) shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { shift.BeginAnimation(TranslateTransform.XProperty, null); shift.X = to; }
            dots.Children.Clear();
            if (pages > 1) for (int i = 0; i < pages; i++)
                dots.Children.Add(new Ellipse { Width = 8, Height = 8, Margin = new Thickness(5, 0, 5, 0), Fill = Brushes.White, Opacity = i == page ? 1 : 0.4 });
        }

        void OpenFolder(Folder f)
        {
            overlay.Children.Clear();
            folderName = new TextBox
            {
                Text = f.Name, MaxLength = 40, FontSize = 26, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Foreground = Brushes.White, CaretBrush = Brushes.White,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), MinHeight = 48, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 10)
            };
            System.Windows.Automation.AutomationProperties.SetName(folderName, "Folder name");
            folderName.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; root.Focus(); } };
            folderName.LostKeyboardFocus += delegate { SaveFolderName(); };
            folderTiles = new WrapPanel { Width = 132 * Math.Max(3, Math.Min(4, FolderApps(f).Count)) };
            // Panning is done in PointerMoved: built-in touch panning would swallow the hold gesture.
            folderScroll = new ScrollViewer { Content = folderTiles, MaxHeight = 3 * 138, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            var stack = new StackPanel();
            stack.Children.Add(folderName); stack.Children.Add(folderScroll);
            folderPanel = new Border { Child = stack, CornerRadius = new CornerRadius(34), Background = new SolidColorBrush(Color.FromArgb(235, 62, 66, 78)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(24, 18, 24, 18) };
            var panel = folderPanel;
            panel.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { Press(panel, e); e.Handled = true; };
            openFolder = f;
            overlay.Children.Add(panel);
            overlay.Visibility = Visibility.Visible;
            FillFolder();
        }

        void FillFolder()
        {
            folderTiles.Children.Clear();
            folderTiles.Margin = new Thickness(0, editing ? 14 : 0, 0, 0); // room for the badges
            foreach (var a in FolderApps(openFolder)) { var t = Tile(a, true); t.Height = 138; folderTiles.Children.Add(t); }
            if (folderTiles.Children.Count == 0) overlay.Visibility = Visibility.Collapsed;
        }

        void SaveFolderName()
        {
            if (openFolder == null) return;
            string n = Layout.CleanName(folderName.Text);
            folderName.Text = n;
            if (n == openFolder.Name) return;
            openFolder.Name = n;
            ctl.Set.Save();
            Rebuild();
        }

        // Runs whenever the overlay closes or shows something else.
        void LeaveFolder() { SaveFolderName(); openFolder = null; folderPanel = null; }

        void ShowMenu(AppEntry a)
        {
            var items = ctl.MenuFor(a, delegate { Open(a); }); // first, because asking Windows takes a moment
            LeaveFolder();
            overlay.Children.Clear();
            var panel = new StackPanel { Width = 320 };
            panel.Children.Add(new TextBlock { Text = a.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(20, 18, 20, 12), TextTrimming = TextTrimming.CharacterEllipsis });
            foreach (var row in items) panel.Children.Add(MenuRow(row.Key, row.Value));
            ShowPanel(panel);
        }

        void ShowPanel(StackPanel panel)
        {
            var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly, MaxHeight = Math.Max(120, root.ActualHeight - 60) };
            overlay.Children.Add(new Border { Child = scroll, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 0, 0, 10) });
            overlay.Visibility = Visibility.Visible;
        }

        void ShowPowerMenu()
        {
            LeaveFolder();
            overlay.Children.Clear();
            var panel = new StackPanel { Width = 320 };
            panel.Children.Add(new TextBlock { Text = "Power", FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(20, 18, 20, 12) });
            panel.Children.Add(MenuRow("Sleep", ctl.Sleep));
            panel.Children.Add(MenuRow("Restart", delegate { Controller.PowerOff("/r /t 0"); }));
            panel.Children.Add(MenuRow("Shut down", delegate { Controller.PowerOff("/s /hybrid /t 0"); }));
            ShowPanel(panel);
        }

        FrameworkElement MenuRow(string text, Action act)
        {
            var b = new Border { Height = 54, Background = Brushes.Transparent, BorderBrush = Tint(40, 255), BorderThickness = new Thickness(0, 1, 0, 0) };
            b.Child = new TextBlock { Text = text, FontSize = 17, Margin = new Thickness(20, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; overlay.Visibility = Visibility.Collapsed; act(); ctl.Set.Save(); Rebuild(); };
            return b;
        }

        void ShowLanguage()
        {
            var m = InputLanguageManager.Current;
            var all = m.AvailableInputLanguages;
            languageButton.Visibility = all != null && all.Cast<object>().Count() > 1 ? Visibility.Visible : Visibility.Collapsed;
            language.Text = m.CurrentInputLanguage == null ? "" : m.CurrentInputLanguage.ThreeLetterISOLanguageName.ToUpperInvariant();
        }

        public void Tick()
        {
            ShowLanguage();
            clock.Text = DateTime.Now.ToShortTimeString();
            date.Text = DateTime.Now.ToString("dddd, MMMM d");
            var ps = WF.SystemInformation.PowerStatus;
            if (ps.BatteryLifePercent <= 1) battery.Text = (int)Math.Round(ps.BatteryLifePercent * 100) + "%";
            charging.Visibility = battery.Text != "" && ps.PowerLineStatus == WF.PowerLineStatus.Online ? Visibility.Visible : Visibility.Collapsed;
        }

        // Lays everything out ahead of time so the first switch to tablet mode is quick.
        public void Prepare()
        {
            FitToScreen();
            root.Measure(new Size(Width, Height));
            root.Arrange(new Rect(0, 0, Width, Height));
        }
        public void Present()
        {
            Tick();
            MovedOn();
            overlay.Visibility = Visibility.Collapsed;
            if (search.Text != "") search.Text = "";
            ComeForward();
        }

        public Brush Picture { get { return root.Background; } }

        // Below the apps, so that there is a picture of it.
        public void ShowBehind()
        {
            ShowActivated = false; Show(); ShowActivated = true;
            FitToScreen();
            Native.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x13);
        }

        // Brings the home screen to the front as it is.
        public void ComeForward()
        {
            if (!IsVisible) Show();
            WindowState = WindowState.Normal;
            FitToScreen();
            // Brief topmost brings it to the front even when Windows refuses a focus change.
            Topmost = true; Topmost = false;
            Native.BringForward(Handle);
            Activate();
            root.Focus();
        }

        public bool SwitcherOpen { get { return switcher.IsOpen; } }
        public bool Editing { get { return editing; } }
        public void MovedOn()
        {
            switcher.Close(); EndEdit();
            if (trayRow == null) return;
            if (trayRow.IsVisible) overlay.Visibility = Visibility.Collapsed; // its menu opened an app
            trayRow = null;
        }
        public void OpenSwitcher(string app)
        {
            if (pressed) CancelPress();
            EndEdit();
            overlay.Visibility = Visibility.Collapsed;
            if (search.Text != "") search.Text = "";
            root.Focus();
            switcher.Open(app);
        }

        public void FitToScreen()
        {
            var r = Native.ScreenFor(this);
            double z = ctl.Set.Bigger ? DisplayScale.ZoomFor(HwndSource.FromHwnd(Handle).CompositionTarget.TransformToDevice.M11) : 1;
            if (z != zoom) { zoom = z; root.LayoutTransform = z == 1 ? Transform.Identity : new ScaleTransform(z, z); }
            Left = r.Left; Top = r.Top; Width = r.Width; Height = r.Height;
        }
    }

    // Round Home button that floats over apps without taking focus. Drag to move, hold for open apps.
    class FloatButton : Window
    {
        readonly Controller ctl;
        readonly DispatcherTimer hold = new DispatcherTimer(DispatcherPriority.Normal); // lower ones wait while a finger is on the screen
        bool down, moved, held; Point grab;

        public FloatButton(Controller c)
        {
            ctl = c;
            Title = "Home button";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Width = 60; Height = 60;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            var g = new Grid { Opacity = 0.75 };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(35, 37, 44)), Stroke = Brushes.White, StrokeThickness = 1.5, Margin = new Thickness(3) });
            g.Children.Add(new TextBlock { Text = "\uE80F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            System.Windows.Automation.AutomationProperties.SetName(this, "Home");
            Content = g;
            hold.Interval = TimeSpan.FromMilliseconds(550);
            hold.Tick += delegate { hold.Stop(); if (down && !moved) { held = true; ctl.ShowSwitcher(); } };
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);
                HwndSource.FromHwnd(h).AddHook(delegate(IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                {
                    if (msg == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { down = true; moved = held = false; grab = e.GetPosition(this); hold.Start(); CaptureMouse(); };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!down || held) return;
                var p = e.GetPosition(this);
                if (!moved && Math.Abs(p.X - grab.X) + Math.Abs(p.Y - grab.Y) < 12) return;
                moved = true; hold.Stop();
                Left += p.X - grab.X; Top += p.Y - grab.Y;
            };
            MouseLeftButtonUp += delegate
            {
                if (!down) return;
                bool tap = !moved && !held, drag = moved;
                down = false; hold.Stop(); ReleaseMouseCapture();
                if (drag) { ctl.Set.FloatY = Math.Max(0.05, Math.Min(0.9, Top / Native.ScreenFor(this).Height)); ctl.Set.Save(); Place(); }
                else if (tap) ctl.GoHome();
            };
            LostMouseCapture += delegate { down = false; hold.Stop(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = !ctl.Exiting; };
        }

        public void Place()
        {
            var r = Native.ScreenFor(this);
            Left = r.Width - Width - 8;
            Top = r.Height * ctl.Set.FloatY;
        }

        // A change of the display scale while the button is being made can leave it with the wrong
        // size and place, although it reports the right ones.
        public void Settle()
        {
            if (down || !IsVisible) return;
            IntPtr h = new WindowInteropHelper(this).Handle;
            var m = HwndSource.FromHwnd(h).CompositionTarget.TransformToDevice; Native.RECT r;
            if (!Native.GetWindowRect(h, out r)) return;
            int x = (int)Math.Round(Left * m.M11), y = (int)Math.Round(Top * m.M22), w = (int)Math.Round(Width * m.M11), t = (int)Math.Round(Height * m.M22);
            if (Math.Abs(r.left - x) + Math.Abs(r.top - y) + Math.Abs(r.right - r.left - w) + Math.Abs(r.bottom - r.top - t) > 6)
                Native.SetWindowPos(h, IntPtr.Zero, x, y, w, t, 0x14); // no reorder or activation
        }
    }

    // When the Dock comes up over an app. The pointer has to rest at the bottom edge for a moment, and
    // the Dock stays while the pointer is there or on it. Times are in milliseconds.
    class DockEdge
    {
        const int Rest = 250, Away = 350;
        bool waiting = true; long since, left; // "waiting": the pointer has been elsewhere since the last time
        public bool Open { get; private set; }

        public bool Feed(bool atEdge, bool onDock, long now)
        {
            if (!Open)
            {
                if (!atEdge) { waiting = true; since = 0; return false; }
                if (!waiting) return false;
                if (since == 0) since = now;
                if (now - since < Rest) return false;
                Open = true; left = 0;
                return true;
            }
            if (onDock || atEdge) left = 0;
            else { if (left == 0) left = now; if (now - left >= Away) Close(); }
            return Open;
        }

        public void Close() { Open = false; waiting = false; since = 0; }
        public void Show() { Open = true; left = 0; } // asked for by a finger
    }

    // The Dock over an app, like on a Mac: kept apps and open ones. It does not take the focus.
    class SlideDock : Window
    {
        const double SlideMs = 200, Below = 14;
        readonly Controller ctl;
        readonly DockEdge edge = new DockEdge();
        readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        readonly Border panel = new Border { CornerRadius = new CornerRadius(30), Background = new SolidColorBrush(Color.FromArgb(235, 52, 57, 68)), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1), Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(8, 8, 8, Below) };
        readonly StackPanel icons = new StackPanel { Orientation = Orientation.Horizontal };
        readonly TranslateTransform shift = new TranslateTransform();
        readonly System.Windows.Controls.Primitives.Popup menu = new System.Windows.Controls.Primitives.Popup { AllowsTransparency = true, StaysOpen = true, Placement = System.Windows.Controls.Primitives.PlacementMode.Custom };

        public SlideDock(Controller c)
        {
            ctl = c;
            Title = "Dock over apps"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); Foreground = Brushes.White;
            panel.Child = icons; panel.RenderTransform = shift;
            Content = panel;
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);
                HwndSource.FromHwnd(h).AddHook(delegate(IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                {
                    if (msg == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            menu.CustomPopupPlacementCallback = delegate(Size m, Size icon, Point offset)
            {
                return new[] { new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point((icon.Width - m.Width) / 2, -m.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal) };
            };
            SizeChanged += delegate { Place(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = !ctl.Exiting; };
            watch.Tick += delegate { Look(); };
        }

        public void Set(bool on) { if (on) watch.Start(); else { watch.Stop(); edge.Close(); menu.IsOpen = false; Hide(); } }
        public void Refresh() { if (edge.Open && !menu.IsOpen) Fill(); } // the menu hangs on an icon

        // A finger does not rest on the Dock like a pointer, so then it stays until a touch or click elsewhere.
        bool byTouch; long shown;
        public bool IsUp { get { return edge.Open; } }
        public void ShowForTouch() { byTouch = true; shown = ContactReader.Now; Native.WasPressed(1); Native.WasPressed(2); if (edge.Open) return; edge.Show(); Rise(); }
        public void Touched(Point at)
        {
            if (!edge.Open) return;
            var p = new Native.POINT { x = (int)at.X, y = (int)at.Y };
            if (Over(panel, p) || (menu.IsOpen && Over((FrameworkElement)menu.Child, p)) || AtEdge(p)) return;
            edge.Close(); Sink();
        }
        public void Leave() { if (!edge.Open) return; edge.Close(); Sink(); }
        // Where another swipe may begin, which goes on to the home screen.
        static bool AtEdge(Native.POINT p) { var s = WF.Screen.PrimaryScreen.Bounds; return p.y >= s.Top + s.Height * 0.97; }

        void Look()
        {
            Native.POINT p; bool mouse = Native.PointerShown(out p); // a finger hides the pointer
            var s = WF.Screen.PrimaryScreen.Bounds;
            bool was = edge.Open, onDock = false;
            if (was)
            {
                Native.RECT r; Native.GetWindowRect(new WindowInteropHelper(this).Handle, out r);
                onDock = mouse && p.x >= r.left && p.x < r.right && p.y >= r.top;
                // After a swipe Windows needs a moment to close Start and go back to the app.
                if (!ctl.DockMayShow && !(byTouch && ContactReader.Now - shown < 1500)) edge.Close();
                if (byTouch)
                {
                    onDock = true;
                    bool clicked = Native.WasPressed(1) | Native.WasPressed(2);
                    if (clicked && mouse && !menu.IsOpen && !Over(panel, p) && !AtEdge(p)) edge.Close();
                }
                // The menu keeps the Dock up until something is chosen or clicked elsewhere. It has no focus, so Esc is looked for as well.
                if (menu.IsOpen)
                {
                    onDock = true;
                    bool click = Native.WasPressed(1) | Native.WasPressed(2), esc = Native.WasPressed(0x1B);
                    if (esc || (click && !Over(panel, p) && !Over((FrameworkElement)menu.Child, p))) edge.Close();
                }
            }
            bool atEdge = mouse && p.y >= s.Bottom - 2 && p.x >= s.Left && p.x < s.Right && (was || (!Native.IsDown(1) && ctl.DockMayShow));
            bool now = edge.Feed(atEdge, onDock, ContactReader.Now);
            if (now && !was) { byTouch = false; Rise(); } else if (!now && was) Sink();
        }

        static bool Over(FrameworkElement f, Native.POINT p)
        {
            if (PresentationSource.FromVisual(f) == null) return false;
            var at = f.PointFromScreen(new Point(p.x, p.y));
            return at.X >= 0 && at.Y >= 0 && at.X < f.ActualWidth && at.Y < f.ActualHeight;
        }

        void ShowMenu(AppEntry a, FrameworkElement icon)
        {
            menu.IsOpen = false;
            var items = ctl.MenuFor(a, delegate { ctl.Launch(a); }); // first, because asking Windows takes a moment
            if (!edge.Open) return;
            var rows = new StackPanel { Width = 270 };
            rows.Children.Add(new TextBlock { Text = a.Name, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(16, 12, 16, 10), TextTrimming = TextTrimming.CharacterEllipsis });
            foreach (var r in items)
            {
                var act = r.Value;
                var row = new Border { Height = 42, CornerRadius = new CornerRadius(10), Margin = new Thickness(6, 0, 6, 0), Background = Brushes.Transparent };
                row.Child = new TextBlock { Text = r.Key, FontSize = 15, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                System.Windows.Automation.AutomationProperties.SetName(row, r.Key);
                row.MouseEnter += delegate { row.Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)); };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
                row.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; edge.Close(); Sink(); act(); ctl.MenuUsed(); };
                rows.Children.Add(row);
            }
            double zoom = panel.LayoutTransform.Value.M22, room = (Native.ScreenFor(this).Height - ActualHeight) / zoom - 40;
            var scroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, PanningMode = PanningMode.VerticalOnly, MaxHeight = Math.Max(120, room) };
            var box = new Border { Child = scroll, CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)), BorderBrush = panel.BorderBrush, BorderThickness = new Thickness(1), Padding = new Thickness(0, 0, 0, 6), Margin = new Thickness(0, 0, 0, 18), LayoutTransform = panel.LayoutTransform };
            System.Windows.Documents.TextElement.SetForeground(box, Foreground); System.Windows.Documents.TextElement.SetFontFamily(box, FontFamily);
            menu.Child = box; menu.PlacementTarget = icon;
            Native.WasPressed(1); Native.WasPressed(2); Native.WasPressed(0x1B); // forget the click that opened it
            menu.IsOpen = true;
        }

        void Rise()
        {
            double z = ctl.Set.Bigger ? DisplayScale.ZoomFor(HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).CompositionTarget.TransformToDevice.M11) : 1;
            panel.LayoutTransform = z == 1 ? Transform.Identity : new ScaleTransform(z, z);
            Fill();
            shift.BeginAnimation(TranslateTransform.YProperty, null); shift.Y = 400;
            Show(); UpdateLayout(); Place();
            Slide(ActualHeight, 0, EasingMode.EaseOut);
        }

        void Sink() { menu.IsOpen = false; Slide(shift.Y, ActualHeight, EasingMode.EaseIn).Completed += delegate { if (!edge.Open) Hide(); }; }

        // "Completed" has to be set before the animation starts, so it is started a moment later.
        DoubleAnimation Slide(double from, double to, EasingMode ease)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(SlideMs)) { EasingFunction = new CubicEase { EasingMode = ease } };
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { shift.BeginAnimation(TranslateTransform.YProperty, a); }));
            return a;
        }

        void Place()
        {
            var r = Native.ScreenFor(this);
            Left = r.Left + (r.Width - ActualWidth) / 2; Top = r.Top + r.Height - ActualHeight;
        }

        void Fill()
        {
            icons.Children.Clear();
            var kept = ctl.KeptApps(); var open = ctl.OpenApps();
            double wide = Native.ScreenFor(this).Width / (panel.LayoutTransform.Value.M11);
            foreach (var a in kept) icons.Children.Add(AppIcon(a, ctl.IsRunning(a.Id)));
            if (open.Count == 0) return;
            if (kept.Count > 0) icons.Children.Add(new Border { Width = 1, Height = 60, Margin = new Thickness(8, 0, 8, 0), Background = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)) });
            int room = Layout.OpenRoom(wide - 32, kept.Count, open.Count);
            foreach (var a in open.Take(room)) icons.Children.Add(AppIcon(a, true));
            if (room == open.Count) return;
            var more = new Border { Width = 80, Height = 80, Margin = new Thickness(6, 0, 6, 0), CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Top };
            more.Child = new TextBlock { Text = "+" + (open.Count - room), FontSize = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Tap(more, "More open apps", ctl.ShowSwitcher);
            icons.Children.Add(more);
        }

        FrameworkElement AppIcon(AppEntry a, bool open)
        {
            var p = new StackPanel { Width = 92, Background = Brushes.Transparent, ToolTip = a.Name };
            p.Children.Add(HomeWindow.Plate(a, 80));
            p.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(0, 3, 0, -8), Fill = Brushes.White, Opacity = open ? 1 : 0 });
            Tap(p, open ? a.Name + ", open" : a.Name, delegate { ctl.Launch(a); });
            p.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; if (edge.Open) ShowMenu(a, p); };
            return p;
        }

        void Tap(FrameworkElement f, string name, Action act)
        {
            System.Windows.Automation.AutomationProperties.SetName(f, name);
            f.MouseEnter += delegate { f.Opacity = 0.8; };
            f.MouseLeave += delegate { f.Opacity = 1; };
            f.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; edge.Close(); Sink(); act(); };
        }
    }

    // Invisible strip along the top edge in the right corner. Pulling down from it opens the
    // Windows control panel. A plain tap goes to whatever is underneath, such as a Close button.
    // Fingers land well below the edge, so the strip is taller than it looks necessary. In apps
    // it therefore steps aside for a real mouse, which needs the window buttons and tabs there.
    // A second one, along the rest of the top edge, opens the notifications. It is only as high as a
    // swipe from the edge needs, because the tabs and title bars of apps are there.
    class CornerStrip : Window
    {
        public const double Corner = 240; const double Low = 10;
        readonly bool rest;
        readonly Controller ctl;
        readonly DispatcherTimer back = new DispatcherTimer(), aside = new DispatcherTimer();
        bool down, overHome; Point start; TouchDevice finger;
        Native.POINT mouseAt; DateTime mouseMoved;

        public CornerStrip(Controller c, bool restOfEdge)
        {
            ctl = c; rest = restOfEdge;
            Title = rest ? "Notifications edge" : "Control panel corner";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // fully clear windows get no touches
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; Width = Corner; Height = rest ? Low : 32;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            Stylus.SetIsTapFeedbackEnabled(this, false);
            back.Interval = TimeSpan.FromMilliseconds(250);
            back.Tick += delegate { back.Stop(); Native.GetCursorPos(out mouseAt); ctl.UpdateButton(); };
            aside.Interval = TimeSpan.FromMilliseconds(200);
            aside.Tick += delegate
            {
                Native.POINT p; Native.GetCursorPos(out p);
                if (p.x != mouseAt.x || p.y != mouseAt.y) { mouseAt = p; mouseMoved = DateTime.Now; }
                if ((DateTime.Now - mouseMoved).TotalSeconds < 1) return;
                aside.Stop(); ctl.UpdateButton();
            };
            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);
                HwndSource.FromHwnd(h).AddHook(delegate(IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled)
                {
                    if (msg == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            // Fingers. Marking these handled stops WPF from repeating them as mouse events.
            TouchDown += delegate(object s, TouchEventArgs e)
            {
                e.Handled = true;
                if (down) return;
                finger = e.TouchDevice; CaptureTouch(finger);
                Begin(e.GetTouchPoint(this).Position);
            };
            TouchMove += delegate(object s, TouchEventArgs e) { e.Handled = true; if (e.TouchDevice == finger) Move(e.GetTouchPoint(this).Position); };
            TouchUp += delegate(object s, TouchEventArgs e) { e.Handled = true; if (e.TouchDevice == finger) { End(e.GetTouchPoint(this).Position); finger = null; } };
            LostTouchCapture += delegate(object s, TouchEventArgs e) { if (e.TouchDevice == finger) { down = false; finger = null; } };
            // Mouse and pen.
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (down) return; CaptureMouse(); Begin(e.GetPosition(this)); };
            MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (down) { if (finger == null) Move(e.GetPosition(this)); return; }
                if (overHome || e.StylusDevice != null) return;
                Native.POINT p; Native.GetCursorPos(out p);
                if (p.x == mouseAt.x && p.y == mouseAt.y) return; // the strip appeared under a resting mouse
                mouseAt = p; mouseMoved = DateTime.Now;
                aside.Start(); Hide();
            };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (finger == null) { End(e.GetPosition(this)); ReleaseMouseCapture(); } };
            LostMouseCapture += delegate { if (finger == null) down = false; };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = !ctl.Exiting; };
        }

        void Begin(Point p)
        {
            down = true; start = p;
        }

        void Move(Point p)
        {
            if (!down || !IsPull(p.X - start.X, p.Y - start.Y)) return;
            down = false;
            ctl.PullDown(rest);
        }

        void End(Point p)
        {
            Move(p); // a quick flick can end before any move is reported
            if (!down) return;
            down = false;
            double dx = p.X - start.X, dy = p.Y - start.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 12 || overHome) return;
            var at = PointToScreen(start);
            // Out of the way until the click has landed. Later, because this touch is not finished yet.
            Dispatcher.BeginInvoke(new Action(delegate { back.Start(); Hide(); Native.ClickAt((int)at.X, (int)at.Y); }));
        }

        // Straight down or slanting, because a pull from a corner often drifts sideways.
        public static bool IsPull(double dx, double dy) { return dy >= 24 && dy * 2 > Math.Abs(dx); }

        // The home screen has nothing above its buttons, so there the strip can be taller.
        public void Update(bool show, bool home)
        {
            if (down || back.IsEnabled) return;
            if (home) aside.Stop(); else if (aside.IsEnabled) return;
            overHome = home;
            double h = rest ? Low : home ? 40 : 32, wide = Native.ScreenFor(this).Width;
            if (Height != h) Height = h;
            if (rest) Width = Math.Max(1, wide - Corner + 30); // over the corner a little, because each can have a scale of its own
            Left = rest ? 0 : wide - Width; Top = 0;
            if (show && !IsVisible) Show(); else if (!show && IsVisible) Hide();
        }
    }

    // What the taskbar shows that the home screen repeats.
    class TaskbarState
    {
        public readonly List<string> Ids = new List<string>();                                   // every app button, in order
        public readonly List<KeyValuePair<string, string>> Open = new List<KeyValuePair<string, string>>(); // id and name
        public string Widgets = "";                                                              // weather or an alert
        public readonly List<KeyValuePair<string, System.Windows.Automation.AutomationElement>> Icons = new List<KeyValuePair<string, System.Windows.Automation.AutomationElement>>();
        public readonly List<KeyValuePair<string, System.Windows.Automation.AutomationElement>> HiddenIcons = new List<KeyValuePair<string, System.Windows.Automation.AutomationElement>>();
        public System.Windows.Automation.AutomationElement Hidden;                               // opens the hidden icons

        // Those Windows keeps in view, then the hidden ones.
        public List<KeyValuePair<string, System.Windows.Automation.AutomationElement>> AllIcons { get { return Icons.Concat(HiddenIcons).ToList(); } }

        public string Signature { get { return string.Join("\n", Ids) + "\t" + string.Join("\n", Open.Select(o => o.Key + "=" + o.Value)) + "\t" + Widgets + "\t" + string.Join("\n", Icons.Select(i => i.Key)) + "\t" + string.Join("\n", HiddenIcons.Select(i => i.Key)) + "\t" + (Hidden != null); } }

        // Buttons are called "Paint - 2 running windows" or, when nothing is open, "Paint pinned".
        public void AddApp(string automationId, string name)
        {
            const string mark = "Appid: ";
            if (!automationId.StartsWith(mark)) return;
            string id = automationId.Substring(mark.Length);
            if (!Ids.Contains(id)) Ids.Add(id);
            var m = Regex.Match(name, @"^(.*) - \d+ ", RegexOptions.Singleline);
            if (m.Success && !Open.Any(o => o.Key == id)) Open.Add(new KeyValuePair<string, string>(id, m.Groups[1].Value));
        }

        public static string OneLine(string s) { return Regex.Replace(s ?? "", @"\s+", " ").Trim(); }
    }

    // Windows tells only the names of the icons in the taskbar's corner, but it keeps a picture of each in the registry.
    static class TrayPictures
    {
        public class Stored { public string Program = "", Tip = "", Guid = ""; public byte[] Picture; }

        // Windows' own icons, whose names have nothing to do with a program.
        static readonly KeyValuePair<string, string>[] Own =
        {
            new KeyValuePair<string, string>("^Bluetooth", "{6DA68F06-00F1-4E6E-8158-7F1FFD4F9DB9}"),
            new KeyValuePair<string, string>("^Safely Remove", "{7820AE78-23E3-4229-82C1-E41CB67D5B9C}"),
            new KeyValuePair<string, string>("updat|restart", "{7820AE81-23E3-4229-82C1-E41CB67D5B9C}"),
        };

        public static List<Stored> Read()
        {
            var all = new List<Stored>();
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                    if (key != null) foreach (string n in key.GetSubKeyNames())
                        using (var k = key.OpenSubKey(n))
                        {
                            var picture = k == null ? null : k.GetValue("IconSnapshot") as byte[];
                            if (picture == null || picture.Length == 0) continue;
                            string exe = k.GetValue("ExecutablePath") as string ?? "";
                            all.Add(new Stored { Program = System.IO.Path.GetFileNameWithoutExtension(exe), Tip = k.GetValue("InitialTooltip") as string ?? "", Guid = k.GetValue("IconGuid") as string ?? "", Picture = picture });
                        }
            }
            catch { } // a letter is shown instead
            return all;
        }

        static string Letters(string s) { return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

        // Icons are called "Windows Security - No actions needed" or "Tablet Home: tablet mode", so the program is at the start.
        public static bool StartsWith(string name, string program)
        {
            return program != "" && name.StartsWith(program, StringComparison.CurrentCultureIgnoreCase) && (name.Length == program.Length || !char.IsLetterOrDigit(name[program.Length]));
        }

        public static Stored Find(string name, List<Stored> all)
        {
            string n = Letters(name);
            var s = all.FirstOrDefault(x => StartsWith(name, x.Tip)) ?? all.FirstOrDefault(x => Letters(x.Program).Length > 2 && n.StartsWith(Letters(x.Program)));
            if (s != null) return s;
            foreach (var o in Own) if (Regex.IsMatch(name, o.Key, RegexOptions.IgnoreCase)) return all.FirstOrDefault(x => string.Equals(x.Guid, o.Value, StringComparison.OrdinalIgnoreCase));
            return null;
        }

        public static ImageSource Load(byte[] png)
        {
            try
            {
                var f = BitmapFrame.Create(new System.IO.MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                f.Freeze(); return f;
            }
            catch { return null; }
        }
    }

    // Reads the taskbar: which apps are open and what its corner shows.
    // Asking the taskbar can be slow, so that happens on a separate thread.
    class TaskbarReader
    {
        readonly Action<TaskbarState> read;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        volatile bool on; volatile int wait;

        public TaskbarReader(Action<TaskbarState> onRead)
        {
            read = onRead;
            var th = new Thread(Loop) { IsBackground = true };
            th.SetApartmentState(ApartmentState.MTA); th.Start();
        }

        public bool On { get { return on; } set { on = value; } }
        public void Soon() { wait = 0; }

        // The window inside the taskbar that holds its buttons. While the taskbar hides itself, this
        // one is invisible and has to be asked directly.
        static IntPtr BarWindow()
        {
            IntPtr bar = Native.FindWindow("Shell_TrayWnd", null), inner = Inside(bar);
            return inner == IntPtr.Zero ? bar : inner;
        }
        static IntPtr Inside(IntPtr h) { return h == IntPtr.Zero ? h : Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null); }

        // Windows keeps the hidden icons in a panel that can be read, and pressed, while it is closed.
        static void ReadHidden(TaskbarState s)
        {
            IntPtr panel = Inside(Native.FindWindow(IconDrop.ClassName, null));
            if (panel == IntPtr.Zero) return; // not made yet
            try
            {
                foreach (System.Windows.Automation.AutomationElement e in Buttons(System.Windows.Automation.AutomationElement.FromHandle(panel)))
                    if (e.Cached.AutomationId == "NotifyItemIcon") s.HiddenIcons.Add(new KeyValuePair<string, System.Windows.Automation.AutomationElement>(TaskbarState.OneLine(e.Cached.Name), e));
            }
            catch (System.Windows.Automation.ElementNotAvailableException) { } // closed just now
            catch (COMException) { }
        }

        static System.Windows.Automation.AutomationElement Bar()
        {
            IntPtr bar = BarWindow();
            return bar == IntPtr.Zero ? null : System.Windows.Automation.AutomationElement.FromHandle(bar);
        }

        void Loop()
        {
            string before = null;
            while (true)
            {
                Thread.Sleep(on ? 200 : 100);
                if (!on) { before = null; wait = 0; continue; }
                if (wait > 0) { wait--; continue; }
                wait = 4; // about once a second
                TaskbarState s = null;
                try { s = Read(); } catch { }
                if (s == null || s.Signature == before) continue;
                before = s.Signature;
                ui.BeginInvoke(new Action(delegate { read(s); }));
            }
        }

        static System.Windows.Automation.AutomationElementCollection Buttons(System.Windows.Automation.AutomationElement of)
        {
            var want = new System.Windows.Automation.CacheRequest();
            want.Add(System.Windows.Automation.AutomationElement.NameProperty);
            want.Add(System.Windows.Automation.AutomationElement.AutomationIdProperty);
            using (want.Activate())
                return of.FindAll(System.Windows.Automation.TreeScope.Descendants, new System.Windows.Automation.PropertyCondition(
                    System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button));
        }

        static TaskbarState Read()
        {
            var bar = Bar();
            if (bar == null) return null;
            var s = new TaskbarState();
            foreach (System.Windows.Automation.AutomationElement e in Buttons(bar))
            {
                string id = e.Cached.AutomationId ?? "", name = e.Cached.Name ?? "";
                s.AddApp(id, name);
                if (id == "WidgetsButton") { string t = TaskbarState.OneLine(name); s.Widgets = t.StartsWith("Widgets") ? t.Substring(7).Trim() : t; }
                else if (id == "NotifyItemIcon") s.Icons.Add(new KeyValuePair<string, System.Windows.Automation.AutomationElement>(TaskbarState.OneLine(name), e));
                else if (id == "SystemTrayIcon" && name.StartsWith("Show Hidden")) s.Hidden = e;
            }
            if (s.Ids.Count == 0 && s.Hidden == null && s.Widgets == "") return null; // still starting
            ReadHidden(s);
            return s;
        }

        // Presses one of the taskbar's own buttons, which works while the taskbar is hidden.
        public static void Press(System.Windows.Automation.AutomationElement e)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { ((System.Windows.Automation.InvokePattern)e.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke(); } catch { } // gone by now
            });
        }

        // The same for a right click.
        public static void PressRight(System.Windows.Automation.AutomationElement e)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { IconMenu.Show(e.GetRuntimeId(), new[] { Inside(Native.FindWindow(IconDrop.ClassName, null)), BarWindow() }); } catch { } // gone by now
            });
        }
    }

    // Opens the menu of an icon in the taskbar's corner, as a right click on it does, also while Windows hides
    // the icon. The part of .NET for this is older than the function, so it is called by its place in the interface.
    static class IconMenu
    {
        delegate int FromHandle(IntPtr me, IntPtr window, out IntPtr element);
        delegate int Everything(IntPtr me, out IntPtr condition);
        delegate int Find(IntPtr me, int scope, IntPtr condition, out IntPtr list);
        delegate int Length(IntPtr me, out int n);
        delegate int Item(IntPtr me, int i, out IntPtr element);
        delegate int RuntimeId(IntPtr me, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_I4)] out int[] id);
        delegate int Menu(IntPtr me);

        static object Call(IntPtr o, int place, Type t) { return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), place * IntPtr.Size), t); }
        static void Free(params IntPtr[] all) { foreach (var p in all) if (p != IntPtr.Zero) Marshal.Release(p); }

        // "windows" are those that can hold the icon.
        public static bool Show(int[] id, IEnumerable<IntPtr> windows)
        {
            Guid automation = new Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), element3 = new Guid("8471DF34-AEE0-4A01-A7DE-7DB9AF12C296");
            object o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("e22ad333-b25f-460c-83d0-0581107395c9")));
            IntPtr any = Marshal.GetIUnknownForObject(o), a = IntPtr.Zero, all = IntPtr.Zero;
            try
            {
                if (Marshal.QueryInterface(any, ref automation, out a) != 0 || ((Everything)Call(a, 21, typeof(Everything)))(a, out all) != 0) return false;
                foreach (var h in windows)
                {
                    IntPtr top = IntPtr.Zero, list = IntPtr.Zero;
                    try
                    {
                        int n;
                        if (h == IntPtr.Zero || ((FromHandle)Call(a, 6, typeof(FromHandle)))(a, h, out top) != 0 || top == IntPtr.Zero) continue;
                        if (((Find)Call(top, 6, typeof(Find)))(top, 4, all, out list) != 0 || list == IntPtr.Zero || ((Length)Call(list, 3, typeof(Length)))(list, out n) != 0) continue;
                        for (int i = 0; i < n; i++)
                        {
                            IntPtr e = IntPtr.Zero, e3 = IntPtr.Zero;
                            try
                            {
                                int[] its;
                                if (((Item)Call(list, 4, typeof(Item)))(list, i, out e) != 0 || e == IntPtr.Zero) continue;
                                if (((RuntimeId)Call(e, 4, typeof(RuntimeId)))(e, out its) != 0 || its == null || !its.SequenceEqual(id)) continue;
                                return Marshal.QueryInterface(e, ref element3, out e3) == 0 && ((Menu)Call(e3, 91, typeof(Menu)))(e3) == 0;
                            }
                            finally { Free(e3, e); }
                        }
                    }
                    finally { Free(list, top); }
                }
                return false;
            }
            finally { Free(all, a, any); }
        }
    }

    // Many icons open their menu where the taskbar would be, at the bottom. This puts it below the icon that was pressed.
    class MenuDrop
    {
        const string ClassName = "#32768";
        readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
        readonly System.Diagnostics.Stopwatch asked = new System.Diagnostics.Stopwatch();
        HashSet<IntPtr> before; Point below;

        public MenuDrop() { t.Tick += delegate { Step(); }; }

        static List<IntPtr> Open()
        {
            var l = new List<IntPtr>();
            for (IntPtr h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, ClassName, null)) != IntPtr.Zero; ) if (Native.IsWindowVisible(h)) l.Add(h);
            return l;
        }

        public void Expect(Point p) { below = p; before = new HashSet<IntPtr>(Open()); asked.Restart(); t.Start(); }
        public void Stop() { t.Stop(); }

        void Step()
        {
            // Another press is about something else, and so is the menu that it opens.
            if (asked.ElapsedMilliseconds > 2000 || Native.IsDown(1) || Native.IsDown(2)) { Stop(); return; }
            IntPtr h = Open().FirstOrDefault(x => !before.Contains(x)); Native.RECT r;
            if (h == IntPtr.Zero || !Native.GetWindowRect(h, out r) || r.right - r.left < 8) return;
            Stop();
            var s = WF.Screen.FromPoint(new System.Drawing.Point((int)below.X, (int)below.Y)).Bounds;
            int y = Math.Max(s.Top, Math.Min((int)below.Y, s.Bottom - 8 - (r.bottom - r.top)));
            Native.SetWindowPos(h, IntPtr.Zero, IconDrop.LeftBelow((int)below.X, r.right - r.left, s.Left, s.Right), y, 0, 0, 0x15); // no resize, reorder or activation
        }
    }

    // Keeps Windows' control panel at the top of the screen while it is open, but only when this
    // app opened it. From the taskbar or the keyboard it stays at the bottom, where Windows puts it.
    // It slides down from above the screen, which also hides the way Windows slides it up. Windows always opens
    // it at the bottom of a tall window and cuts away the empty part above, so moving that window
    // up by the empty part puts the panel at the top. If Windows changes this, nothing moves.
    class PanelToTop
    {
        public const string ClassName = "ControlCenterWindow";
        readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Render);
        const double SlideMs = 300;
        IntPtr panel; DateTime opened, asked;
        readonly System.Diagnostics.Stopwatch slide = new System.Diagnostics.Stopwatch(); // runs from the moment the panel shows

        public PanelToTop()
        {
            t.Interval = TimeSpan.FromMilliseconds(8);
            t.Tick += delegate { Step(); };
        }

        public void Expect() { asked = DateTime.Now; }
        public void Follow(IntPtr h)
        {
            if (!t.IsEnabled && (DateTime.Now - asked).TotalSeconds > 1.5) return;
            if (asked != DateTime.MinValue) slide.Reset(); // opened anew, not another report about the same panel
            asked = DateTime.MinValue; panel = h; opened = DateTime.Now; t.Start(); Step();
        }
        public void Stop() { t.Stop(); }

        // How much of the panel is still above the screen: all of it at 0, nothing from 1 on.
        public static double Above(double time) { return time >= 1 ? 0 : Math.Pow(1 - Math.Max(0, time), 3); }

        void Step()
        {
            if (!Native.IsWindowVisible(panel))
            {
                if (!Native.IsWindow(panel) || (DateTime.Now - opened).TotalSeconds > 1) t.Stop();
                return;
            }
            Native.RECT shape, r;
            if (Native.GetWindowRgnBox(panel, out shape) == 0 || !Native.GetWindowRect(panel, out r)) return;
            slide.Start();
            int top = WF.Screen.PrimaryScreen.Bounds.Top - shape.top - (int)((shape.bottom - shape.top) * Above(slide.ElapsedMilliseconds / SlideMs));
            if (r.top != top && !Native.SetWindowPos(panel, IntPtr.Zero, r.left, top, 0, 0, 0x15)) t.Stop(); // no resize, reorder or activation
        }
    }

    // Notices that an app was installed or removed: programs put a shortcut in one of the Start menu
    // folders, Store apps get a folder of their own. Windows needs a moment to list a new app, so the
    // list is due shortly after the last change and once more later.
    class AppWatch
    {
        static readonly int[] Wait = { 3000, 15000 };
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        readonly object guard = new object();
        readonly List<long> due = new List<long>();

        public void Start()
        {
            Watch(Environment.GetFolderPath(Environment.SpecialFolder.Programs), true);
            Watch(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), true);
            Watch(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages"), false);
        }

        void Watch(string folder, bool files)
        {
            try
            {
                var f = new FileSystemWatcher(folder) { IncludeSubdirectories = files, NotifyFilter = files ? NotifyFilters.FileName | NotifyFilters.DirectoryName : NotifyFilters.DirectoryName };
                f.Created += delegate { Changed(ContactReader.Now); };
                f.Deleted += delegate { Changed(ContactReader.Now); };
                f.Renamed += delegate { Changed(ContactReader.Now); };
                f.Error += delegate { Changed(ContactReader.Now); }; // too much at once
                f.EnableRaisingEvents = true;
                watchers.Add(f);
            }
            catch (ArgumentException) { } // no such folder
            catch (IOException) { }
        }

        public void Changed(long now) { lock (guard) { due.Clear(); due.AddRange(Wait.Select(w => now + w)); } }

        // True when it is time to read the list again.
        public bool Take(long now) { lock (guard) return due.RemoveAll(t => t <= now) > 0; }
    }

    // Lets Windows' panel of hidden taskbar icons roll down from the button that was tapped. Windows
    // opens it at the taskbar, so it gets an empty shape until it is in place.
    class IconDrop
    {
        public const string ClassName = "TopLevelWindowForOverflowXamlIsland";
        const double WaitMs = 90, RollMs = 240; // Windows slides the icons up inside the panel; this outlasts it
        readonly DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(8) };
        readonly System.Diagnostics.Stopwatch asked = new System.Diagnostics.Stopwatch(), roll = new System.Diagnostics.Stopwatch();
        Point below; bool closing; // the panel in view is an earlier one on its way out

        public IconDrop() { t.Tick += delegate { Step(); }; }

        static IntPtr Panel { get { return Native.FindWindow(ClassName, null); } }
        public static void ShowWhole() { IntPtr h = Panel; if (h != IntPtr.Zero) Native.SetWindowRgn(h, IntPtr.Zero, true); }

        public void Expect(Point p)
        {
            below = p; roll.Reset(); asked.Restart();
            IntPtr h = Panel;
            closing = h != IntPtr.Zero && Native.IsWindowVisible(h);
            if (!closing) Clip(h);
            t.Start();
        }

        static void Clip(IntPtr h) { if (h != IntPtr.Zero) Native.SetWindowRgn(h, Native.CreateRectRgn(0, 0, 0, 0), true); }

        // Always leaves the panel whole, because it also opens from the normal taskbar.
        public void Stop() { if (t.IsEnabled) { t.Stop(); ShowWhole(); } }

        void Step()
        {
            IntPtr h = Panel; Native.RECT r;
            if (asked.ElapsedMilliseconds > 3000) { Stop(); return; }
            if (h == IntPtr.Zero || !Native.IsWindowVisible(h))
            {
                if (closing || roll.IsRunning) { closing = false; roll.Reset(); Clip(h); } // gone; the new one may still come
                return;
            }
            if (closing || !Native.GetWindowRect(h, out r)) return;
            roll.Start();
            if (roll.ElapsedMilliseconds < WaitMs) return;
            double left = Math.Max(0, 1 - (roll.ElapsedMilliseconds - WaitMs) / RollMs);
            int width = r.right - r.left, height = r.bottom - r.top, above = (int)(height * left * left);
            var s = WF.Screen.FromPoint(new System.Drawing.Point((int)below.X, (int)below.Y)).Bounds;
            // What is still above the line below the button is cut off.
            Native.SetWindowRgn(h, Native.CreateRectRgn(0, above, width, height), true);
            Native.SetWindowPos(h, IntPtr.Zero, LeftBelow((int)below.X, width, s.Left, s.Right), (int)below.Y - above, 0, 0, 0x15); // no resize, reorder or activation
            if (above == 0) Stop();
        }

        // Centered on x, but inside the screen.
        public static int LeftBelow(int x, int width, int left, int right) { return Math.Max(left + 8, Math.Min(right - 8 - width, x - width / 2)); }
    }

    // What Windows itself offers for an app when it is right-clicked.
    static class ShellMenu
    {
        public const string Uninstall = "Uninstall";
        // "Open" is in the menu already, and the Dock and the home screen take the place of the pins.
        static readonly string[] Known = { "Open new window", "Run as administrator", "Open file location", "Map network drive", "Disconnect network drive", "Manage", "Properties", "Create shortcut", Uninstall };

        public static List<string> Pick(IEnumerable<string> names)
        {
            var all = new HashSet<string>(names.Select(Plain));
            return Known.Where(all.Contains).ToList();
        }
        static string Plain(string name) { return (name ?? "").Replace("&", ""); } // marks the letter for the keyboard

        static dynamic Verbs(string id)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic item = shell.NameSpace("shell:AppsFolder").ParseName(id);
            return item == null ? null : item.Verbs();
        }

        // Windows can take long, for example for a shortcut to a drive that is not there. Then the menu goes without.
        public static List<string> For(string id)
        {
            var names = new List<string>();
            var th = new Thread(delegate()
            {
                try { dynamic all = Verbs(id); if (all != null) foreach (dynamic v in all) names.Add((string)v.Name); } catch { }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start();
            return th.Join(1200) ? Pick(names) : new List<string>();
        }

        // On a thread of its own, because Windows can stop to ask something, such as for an administrator.
        public static void Run(string id, string name)
        {
            Native.AllowSetForegroundWindow(-1);
            var th = new Thread(delegate()
            {
                try { foreach (dynamic v in Verbs(id)) if (Plain((string)v.Name) == name) { v.DoIt(); break; } } catch { } // gone by now, or the user said no
                Thread.CurrentThread.Join(5000); // part of the work can still be going on
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA); th.Start();
        }
    }

    class Release { public Version Number; public string Url, Hash; }

    // Finds the newest release on GitHub and puts it in the place of this program.
    static class Updater
    {
        const string Repo = "ahmadashwah/tablet-home", Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string Files = "https://github.com/" + Repo + "/releases/download/";

        class Web : System.Net.WebClient
        {
            protected override System.Net.WebRequest GetWebRequest(Uri a)
            {
                var r = (System.Net.HttpWebRequest)base.GetWebRequest(a);
                r.UserAgent = "TabletHome"; r.Timeout = r.ReadWriteTimeout = 20000; // GitHub wants a name
                return r;
            }
        }

        static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        public static Version Current { get { return Short(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version); } }

        // What GitHub says about a release, or null when it has no program to install.
        public static Release Parse(string json)
        {
            var o = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 10000000 }.DeserializeObject(json) as Dictionary<string, object>;
            object tag, assets, name, url, hash; Version v;
            if (o == null || !o.TryGetValue("tag_name", out tag) || !Version.TryParse(((tag as string) ?? "").TrimStart('v'), out v) || !o.TryGetValue("assets", out assets) || !(assets is object[])) return null;
            foreach (var a in ((object[])assets).OfType<Dictionary<string, object>>())
            {
                if (!a.TryGetValue("name", out name) || (name as string) != "TabletHome.exe") continue;
                if (!a.TryGetValue("browser_download_url", out url) || !a.TryGetValue("digest", out hash)) return null;
                string at = (url as string) ?? "", sum = (hash as string) ?? "";
                if (!at.StartsWith(Files, StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(sum, "^sha256:[0-9a-fA-F]{64}$")) return null;
                return new Release { Number = Short(v), Url = at, Hash = sum.Substring(7) };
            }
            return null;
        }

        // Null when nothing has been released yet. Both of these wait for the internet.
        public static Release Find()
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            try { using (var web = new Web()) return Parse(web.DownloadString(Latest)); }
            catch (System.Net.WebException e)
            {
                var r = e.Response as System.Net.HttpWebResponse;
                if (r != null && r.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                throw;
            }
        }

        // Windows lets a running program be renamed, though not replaced. The old one stays as a spare.
        public static void Install(Release r, string exe)
        {
            string dir = System.IO.Path.GetDirectoryName(exe), fresh = System.IO.Path.Combine(dir, "TabletHome.new.exe"), old = System.IO.Path.Combine(dir, "TabletHome.old.exe");
            try
            {
                using (var web = new Web()) web.DownloadFile(r.Url, fresh);
                using (var f = File.OpenRead(fresh)) using (var sha = System.Security.Cryptography.SHA256.Create())
                    if (!BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(r.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download was damaged.");
                var n = System.Reflection.AssemblyName.GetAssemblyName(fresh);
                if (n.Name != "TabletHome" || Short(n.Version) != r.Number) throw new InvalidDataException("The release holds a different version than it says.");
                File.Delete(old);
                File.Move(exe, old);
                try { File.Move(fresh, exe); } catch { File.Move(old, exe); throw; }
            }
            catch { try { File.Delete(fresh); } catch { } throw; }
        }
    }

    // A small window that goes through an update, in tablet and in desktop mode.
    class UpdateWindow : Window
    {
        readonly TextBlock text = new TextBlock { FontSize = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 22) };
        readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        readonly Controller ctl; bool installing;

        public UpdateWindow(Controller c)
        {
            ctl = c;
            Title = "Tablet Home update"; Width = 440; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); Foreground = Brushes.White;
            var p = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
            p.Children.Add(new TextBlock { Text = "Tablet Home update", FontSize = 22, FontWeight = FontWeights.SemiBold });
            p.Children.Add(text); p.Children.Add(buttons);
            Content = new Border { Child = p, CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromRgb(44, 46, 54)) };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape && !installing) Close(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { e.Cancel = installing && !ctl.Exiting; };
            Check();
        }

        void Say(string what, params UIElement[] choices)
        {
            text.Text = what; buttons.Children.Clear();
            foreach (var b in choices) buttons.Children.Add(b);
        }

        UIElement Choice(string name, bool main, Action act)
        {
            var b = new Border { MinWidth = 110, Height = 48, CornerRadius = new CornerRadius(24), Padding = new Thickness(22, 0, 22, 0), Margin = new Thickness(10, 0, 0, 0), Background = main ? Brushes.White : new SolidColorBrush(Color.FromRgb(74, 77, 88)) };
            b.Child = new TextBlock { Text = name, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = main ? Brushes.Black : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            b.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; act(); };
            return b;
        }

        // Runs "work" away from the screen, then "done" with what went wrong, if anything.
        void Later(Action work, Action<Exception> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception wrong = null;
                try { work(); } catch (Exception e) { wrong = e; }
                Dispatcher.BeginInvoke(new Action(delegate { done(wrong); }));
            });
        }

        void Check()
        {
            Say("Asking GitHub for the newest version\u2026", Choice("Cancel", false, Close));
            Release r = null;
            Later(delegate { r = Updater.Find(); }, delegate(Exception wrong)
            {
                string mine = "You have version " + Updater.Current + ".";
                if (wrong != null) Say("Could not reach GitHub. Check the internet connection and try again.\n\n" + wrong.Message, Choice("Close", false, Close), Choice("Try again", true, Check));
                else if (r == null) Say("There is no release to install yet. " + mine, Choice("Close", false, Close));
                else if (r.Number <= Updater.Current) Say("Tablet Home is up to date. " + mine, Choice("Close", false, Close));
                else Say("Version " + r.Number + " is available. " + mine + "\n\nTablet Home restarts after the update. Your layout and settings stay.", Choice("Not now", false, Close), Choice("Update", true, delegate { Install(r); }));
            });
        }

        void Install(Release r)
        {
            installing = true;
            Say("Installing version " + r.Number + "\u2026");
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            Later(delegate { Updater.Install(r, exe); }, delegate(Exception wrong)
            {
                if (wrong != null) { installing = false; Say("The update was not installed; this version keeps working.\n\n" + wrong.Message, Choice("Close", false, Close), Choice("Try again", true, delegate { Install(r); })); return; }
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "/after " + System.Diagnostics.Process.GetCurrentProcess().Id) { UseShellExecute = false }); }
                catch (Exception e) { installing = false; Say("The update is installed. Start Tablet Home again to use it.\n\n" + e.Message, Choice("Close", false, Close)); return; }
                ctl.Exit();
            });
        }
    }

    class Controller
    {
        // Admin tools stay off the home screen by default. Search still finds them.
        static readonly Regex Clutter = new Regex(@"Administrative|\.msc$|AutoGenerated|odbcad32|PowerShell|cmd\.exe|regedit|msconfig|msinfo32|MdSched|RecoveryDrive|dfrgui|cleanmgr|iscsicpl|charmap|psr\.exe|osk\.exe|magnify|narrator|voiceaccess|LiveCaptions|RunDialog|DATABASECOMPARE|SPREADSHEETCOMPARE|SETLANG|msoev|MediaPlayer32|WebExperienceHost|WindowsBackup|XboxGamingOverlay|GetHelp|RealtekAudio|PCHealthCheck|ClickToDo|uninstall", RegexOptions.IgnoreCase);
        static readonly string[] DefaultDock = { "MSEdge", "Microsoft.Windows.Explorer", "Microsoft.Office.OUTLOOK.EXE.15", "Microsoft.Office.WINWORD.EXE.15", "Microsoft.Windows.Photos_8wekyb3d8bbwe!App", "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel" };

        public readonly Settings Set;
        readonly string iconDir;
        public List<AppEntry> Apps = new List<AppEntry>();
        public bool Exiting;
        readonly HomeWindow home;
        readonly FloatButton button;
        readonly CornerStrip corner, topEdge;
        readonly SlideDock slideDock;
        readonly AppWatch appWatch = new AppWatch();
        readonly WinKeyWatcher winKey;
        readonly TaskbarReader taskbarReader;
        readonly TaskbarHider taskbarHider; bool guarded;
        readonly StartHider startHider = new StartHider();
        IntPtr shownStart; // the normal Start menu, opened with Ctrl+Esc
        IntPtr lastApp; // the app used most recently, to return to
        readonly PanelToTop panelToTop = new PanelToTop();
        readonly IconDrop iconDrop = new IconDrop();
        readonly SingleTap tap;
        readonly DisplayScale scale;
        readonly Maximizer max = new Maximizer();
        readonly Dictionary<string, IntPtr> running = new Dictionary<string, IntPtr>();
        readonly WF.NotifyIcon tray = new WF.NotifyIcon();
        readonly Native.WinEventProc proc;
        readonly List<IntPtr> hooks = new List<IntPtr>();
        readonly HwndSource messages;
        readonly TouchReader touch;
        readonly PagePad pagePad = new PagePad();
        public bool PadScrolls { get { return pagePad.Scrolls; } }
        readonly PadReader pad = new PadReader(); readonly PadSetting padSetting = new PadSetting(PadOwner.SmallApp); readonly SpaceSlider slider;
        readonly string startupLink = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "TabletHome.lnk");
        bool active, lastSlate, loading;
        int slateStable;
        // Launches still waiting for their window, with the time each one expires.
        readonly Dictionary<string, DateTime> pending = new Dictionary<string, DateTime>();

        public Controller(string dir)
        {
            Set = new Settings(System.IO.Path.Combine(dir, "settings.txt"));
            iconDir = System.IO.Path.Combine(dir, "icons");
            tap = new SingleTap(System.IO.Path.Combine(dir, "restore-double-click.flag"));
            scale = new DisplayScale(System.IO.Path.Combine(dir, "restore-display-scale.flag"));
            home = new HomeWindow(this);
            button = new FloatButton(this);
            corner = new CornerStrip(this, false); topEdge = new CornerStrip(this, true);
            slideDock = new SlideDock(this);
            slider = new SpaceSlider(Arrive);
            // Before any events come in: one that arrives while a window is being created would try to
            // create it again, which ends the program.
            foreach (var win in new Window[] { home, button, corner, topEdge, slider, slideDock }) new WindowInteropHelper(win).EnsureHandle();
            taskbarHider = new TaskbarHider(System.IO.Path.Combine(dir, Program.TaskbarMarker));
            taskbarReader = new TaskbarReader(delegate(TaskbarState s) { Taskbar = s; home.TaskbarChanged(); slideDock.Refresh(); });
            winKey = new WinKeyWatcher(delegate { if (active) HomeOrBack(); });
            max.NewWindow += delegate(IntPtr h)
            {
                // With several launches outstanding there is no telling whose window this is.
                foreach (var k in pending.Where(x => x.Value < DateTime.Now).Select(x => x.Key).ToList()) pending.Remove(k);
                if (pending.Count == 1) running[pending.Keys.First()] = h;
                pending.Clear();
            };

            var p = new HwndSourceParameters("TabletHomeMessages") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) };
            messages = new HwndSource(p);
            messages.AddHook(OnMessage);
            touch = new TouchReader(HeldFromEdge);
            touch.Top.Pulled += delegate(double x) { if (active) PullDown(x < 1 - CornerStrip.Corner / Native.ScreenFor(home).Width); };
            touch.Touched += slideDock.Touched;
            touch.Edge.Began += delegate
            {
                dockWasUp = slideDock.IsUp;
                if (quiet != null) return; // Start is still closing after the last swipe, over the same app
                swipeFrom = takeOver != null ? home.Handle : Native.GetForegroundWindow(); waitingStart = IntPtr.Zero;
            };
            touch.Edge.WentFar += delegate { if (waitingStart != IntPtr.Zero) TakeOver(waitingStart); else if (dockWasUp && Set.WinKey) GoHome(); };
            touch.Edge.SideBegan += delegate { sliding = swipeFrom != home.Handle && active && BeginSlide(false); };
            touch.Edge.Slid += delegate(double dx) { if (sliding) slider.Move(dx / 2.4); }; // the slider goes 2.4 times as far as fingers on the trackpad
            touch.Edge.SideEnded += delegate(double speed) { if (sliding) slider.Release(speed); };
            touch.Edge.Lifted += SwipeEnded;
            pagePad.Swipe.Began += delegate { if (active && Native.GetForegroundWindow() == home.Handle) home.PullBegin(); };
            pagePad.Swipe.Slid += home.Pull;
            pagePad.Swipe.Released += home.PullEnd;
            pad.Gesture.Moved += PadMoved;
            pad.Gesture.Slid += delegate(double dx) { slider.Move(dx); };
            pad.Gesture.Released += delegate(double speed) { slider.Release(speed); };

            proc = OnWinEvent;
            hooks.Add(Native.SetWinEventHook(3, 3, IntPtr.Zero, proc, 0, 0, 2));           // foreground
            hooks.Add(Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, proc, 0, 0, 2)); // shown
            hooks.Add(Native.SetWinEventHook(0x8018, 0x8018, IntPtr.Zero, proc, 0, 0, 2)); // uncloaked (Store apps)

            BuildTray();
            lastSlate = IsDetached();
            appWatch.Start();
            LoadApps();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += delegate { Poll(); };
            t.Start();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { home.Dispatcher.BeginInvoke(new Action(FitWindows)); };
            // Each window hears about a new scale separately, so fit them again after each one.
            home.DpiChanged += delegate { home.Dispatcher.BeginInvoke(new Action(FitWindows)); };
            button.DpiChanged += delegate { home.Dispatcher.BeginInvoke(new Action(FitWindows)); };
            corner.DpiChanged += delegate { home.Dispatcher.BeginInvoke(new Action(FitWindows)); };
            topEdge.DpiChanged += delegate { home.Dispatcher.BeginInvoke(new Action(FitWindows)); };
            home.Prepare();
            Apply();
            if (!active) { scale.Request(false); taskbarHider.Request(false); startHider.Request(false); padSetting.Request(false); } // left over from a crash
        }

        void FitWindows()
        {
            if (!active) return;
            if (home.IsVisible) home.FitToScreen();
            button.Place(); UpdateButton();
            slider.Ready(home.Picture, true);
        }

        void UsePad()
        {
            bool on = active && Set.MacPad;
            touch.Set(active, messages.Handle);
            pad.Set(on, messages.Handle);
            pagePad.Set(active, messages.Handle); // after "pad": both listen to the same trackpad, and off is off for both
            PadOwner.Claim(PadOwner.TabletHome, on);
            padSetting.Request(on);
            slider.Ready(home.Picture, active); // fingers on the screen use it as well
        }

        readonly List<IntPtr> row = new List<IntPtr>(); // the home screen, then the apps in the order they were opened

        void PadMoved(PadMove m)
        {
            if (!active) return;
            if (m != PadMove.Slide) slider.Land();
            IntPtr front = Native.GetForegroundWindow();
            bool atHome = home.IsVisible && front == home.Handle;
            if (m == PadMove.Pinch) { GoHome(); return; }
            if (m == PadMove.Up) { if (!home.SwitcherOpen) ShowSwitcher(); return; }
            if (m == PadMove.Down)
            {
                if (home.SwitcherOpen) home.MovedOn();
                else if (!atHome && OpenWindows().Contains(front)) ShowSwitcher(AppOf(front).Id);
                return;
            }
            if (atHome && home.SwitcherOpen) return;
            BeginSlide(atHome);
        }

        bool BeginSlide(bool atHome)
        {
            IntPtr front = Native.GetForegroundWindow();
            if (!slider.IsOpen)
            {
                var open = OpenWindows().Where(h => !Native.IsIconic(h)).ToList();
                row.RemoveAll(h => !open.Contains(h));
                for (int i = open.Count - 1; i >= 0; i--) if (!row.Contains(open[i])) row.Add(open[i]); // the newest is in front
            }
            var all = new List<IntPtr> { home.Handle }; all.AddRange(row);
            int now = atHome ? 0 : all.IndexOf(front);
            if (now < 0 && !slider.IsOpen) return false; // a menu or panel of Windows
            if (!home.IsVisible) home.ShowBehind();
            slider.Begin(all, now, WF.Screen.PrimaryScreen.Bounds);
            return true;
        }

        // The slide came to rest on this window.
        void Arrive(IntPtr h)
        {
            if (Native.GetForegroundWindow() == h) return;
            if (h == home.Handle) GoHome(); else if (Native.IsWindow(h)) SwitchTo(h); else GoHome();
        }

        // Windows reports 0 here when the keyboard is detached or folded behind the screen.
        public static bool IsDetached() { return Native.GetSystemMetrics(0x2003) == 0; }

        void Poll()
        {
            bool now = IsDetached();
            if (now != lastSlate) { if (++slateStable >= 2) { lastSlate = now; slateStable = 0; Apply(); } }
            else slateStable = 0;
            if (active) { if (home.IsVisible) home.Tick(); max.Consider(Native.GetForegroundWindow()); taskbarHider.Check(); HideStart(); UpdateButton(); FollowPins(); if (!loading && appWatch.Take(ContactReader.Now)) LoadApps(); }
        }

        public static Func<byte[]> PinSource = delegate { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband", "Favorites", null) as byte[]; };
        byte[] pinData; List<KeyValuePair<string, string>> pins;
        void FollowPins()
        {
            if (Apps.Count == 0) return;
            var data = PinSource();
            if (data == null) return;
            if (pinData == null || !data.SequenceEqual(pinData))
            {
                bool first = pinData == null;
                pinData = data;
                try { pins = Native.ReadPins(data); } catch { pins = null; }
                if (!first) LoadApps(); // it may have been installed just now
            }
            if (pins == null) return;
            var ids = new List<string>();
            foreach (var p in pins)
            {
                var a = Apps.FirstOrDefault(x => IsSameApp(x.Id, p.Key, p.Value));
                string id = a != null ? a.Id : p.Key != "" ? p.Key : p.Value;
                if (!ids.Contains(id)) ids.Add(id);
            }
            if (!Layout.FollowPins(Set, ids, IsInstalled)) return;
            Set.Save();
            home.Rebuild();
        }

        void Apply()
        {
            bool want = Set.Mode == Mode.Tablet || (Set.Mode == Mode.Auto && lastSlate);
            foreach (WF.ToolStripItem i in tray.ContextMenuStrip.Items)
                if (i.Tag is Mode) ((WF.ToolStripMenuItem)i).Checked = (Mode)i.Tag == Set.Mode;
            tray.Text = want ? "Tablet Home: tablet mode" : "Tablet Home: desktop mode";
            if (want == active) return;
            active = want;
            winKey.Set(active && Set.WinKey); taskbarReader.On = active; slideDock.Set(active);
            UsePad();
            if (want)
            {
                if (!guarded) { guarded = true; TaskbarHider.StartGuard(); }
                taskbarHider.Request(true); HideStart();
                scale.Request(Set.Bigger);
                tap.Request(true);
                max.Enter();
                button.Place();
                home.RefreshWallpaper();
                UsePad(); // with the wallpaper of now
                LoadApps();
                // Let the maximizing settle so the home screen ends up in front.
                var d = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                d.Tick += delegate { d.Stop(); if (active) GoHome(); };
                d.Start();
            }
            else
            {
                home.Hide(); button.Hide(); corner.Hide(); topEdge.Hide(); panelToTop.Stop(); iconDrop.Stop(); menuDrop.Stop();
                max.Leave();
                scale.Request(false);
                taskbarHider.Request(false); startHider.Request(false);
                tap.Request(false);
                running.Clear(); pending.Clear();
            }
        }

        public void SetMode(Mode m) { Set.Mode = m; Set.Save(); Apply(); }

        void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (!active || hwnd == IntPtr.Zero || obj != 0) return;
            // An existing window came forward, so the last launch is not going to create one.
            if (ev == 3 && max.Knows(hwnd) && Maximizer.IsAppWindow(hwnd)) pending.Clear();
            if (Native.ClassOf(hwnd) == PanelToTop.ClassName) panelToTop.Follow(hwnd);
            max.Consider(hwnd);
            if (ev == 3) NoteApp(hwnd);
            if (Set.WinKey && ev != 0x8002 && IsStartMenu(hwnd))
            {
                if (hwnd != shownStart && !winKey.StartWanted) { if (!WaitForSwipe(hwnd)) TakeOver(hwnd); return; }
                shownStart = hwnd; startHider.Request(false);
            }
            if (ev == 3) UpdateButton();
        }

        // Showing a window lets Windows report other changes before it is finished, which lead back
        // here. Those wait their turn: a window that is shown twice at once ends up broken.
        bool updating, updateAgain;
        public void UpdateButton()
        {
            if (updating) { updateAgain = true; return; }
            updating = true;
            try { UpdateWindows(); } finally { updating = false; }
            if (!updateAgain) return;
            updateAgain = false;
            home.Dispatcher.BeginInvoke(new Action(UpdateButton));
        }

        void UpdateWindows()
        {
            IntPtr front = Native.GetForegroundWindow();
            bool overHome = home.IsVisible && front == home.Handle;
            bool show = active && !overHome;
            if (takeOver == null && Maximizer.IsAppWindow(front)) home.MovedOn();
            corner.Update(active, overHome); topEdge.Update(active, overHome);
            if (panelOverHome)
            {
                if (!home.IsVisible || Maximizer.IsAppWindow(front)) panelOverHome = false; // moved on to an app
                else if (show && (front == IntPtr.Zero || !Native.IsWindowVisible(front) || WindowsPanels.Contains(Native.ClassOf(front)))) show = false; // menus belong to windows out of sight
            }
            if (!Set.NeedsButton) show = false;
            if (show && !button.IsVisible) button.Show();
            else if (!show && button.IsVisible) button.Hide();
            button.Settle();
        }

        IntPtr OnMessage(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == ContactReader.Message) { touch.Read(l); pad.Read(l); pagePad.Read(l); } // Windows tidies up afterwards, so not "handled"
            else if (msg == Program.CommandMessage)
            {
                int c = w.ToInt32();
                if (c == 9) home.Dispatcher.BeginInvoke(new Action(Exit)); else if (c >= 0 && c <= 2) SetMode((Mode)c);
                handled = true;
            }
            return IntPtr.Zero;
        }

        public bool IsInstalled(string id) { return Apps.Any(a => a.Id == id); }
        public bool OnHome(AppEntry a) { return Set.Shown.Contains(a.Id) || (!Set.Hidden.Contains(a.Id) && !Clutter.IsMatch(a.Id)); }

        void LoadApps()
        {
            if (loading) return;
            loading = true;
            var old = Apps.ToDictionary(a => a.Id, a => a.Icon);
            var th = new Thread(delegate()
            {
                var list = new List<AppEntry>();
                bool complete = false;
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    var seen = new HashSet<string>();
                    foreach (dynamic it in shell.NameSpace("shell:AppsFolder").Items())
                    {
                        string id, name;
                        try { id = it.Path; name = it.Name; } catch { continue; } // e.g. being uninstalled right now
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(id) || !seen.Add(id) || id.StartsWith("http")) continue;
                        ImageSource icon;
                        if (!old.TryGetValue(id, out icon) || icon == null) icon = CachedIcon(id);
                        list.Add(new AppEntry { Id = id, Name = name, Icon = icon });
                    }
                    complete = true;
                }
                catch { }
                list = list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (!complete || list.Count == 0)
                {
                    // Keep the previous list; the next switch to tablet mode tries again.
                    home.Dispatcher.BeginInvoke(new Action(delegate { loading = false; }));
                    return;
                }
                List<AppEntry> missing;
                try { missing = Publish(list); }
                catch
                {
                    home.Dispatcher.BeginInvoke(new Action(delegate { loading = false; }));
                    return;
                }
                // Fetch missing icons in small groups so tiles fill in as they arrive.
                int n = 0;
                foreach (var a in missing)
                {
                    try { a.Icon = Native.LoadIcon(a.Id, 128); } catch { continue; }
                    SaveIcon(a);
                    if (++n % 10 == 0) home.Dispatcher.BeginInvoke(new Action(home.Rebuild));
                }
                home.Dispatcher.BeginInvoke(new Action(delegate { loading = false; if (n > 0) home.Rebuild(); }));
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Priority = ThreadPriority.BelowNormal; th.Start();
        }

        // Shows the list and returns the apps still needing icons, most visible first.
        // Runs on the UI thread because the dock and hidden lists belong to it.
        List<AppEntry> Publish(List<AppEntry> list)
        {
            return (List<AppEntry>)home.Dispatcher.Invoke(new Func<List<AppEntry>>(delegate
            {
                bool same = Apps.Select(a => a.Id + "\n" + a.Name).SequenceEqual(list.Select(a => a.Id + "\n" + a.Name));
                Apps = list;
                if (Set.FirstRun) { Set.FirstRun = false; Set.Dock = DefaultDock.Where(d => list.Any(a => a.Id == d)).ToList(); Set.Save(); }
                if (!same) home.Rebuild(); // nothing moves on the screen for nothing
                return list.Where(x => x.Icon == null).OrderBy(x => Set.Dock.Contains(x.Id) ? 0 : OnHome(x) ? 1 : 2).ToList();
            }));
        }

        string IconPath(string id)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
                return System.IO.Path.Combine(iconDir, BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-", "") + ".png");
        }

        ImageSource CachedIcon(string id)
        {
            try
            {
                string p = IconPath(id);
                if (!File.Exists(p)) return null;
                var b = new BitmapImage();
                b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(p); b.EndInit(); b.Freeze();
                return b;
            }
            catch { return null; }
        }

        void SaveIcon(AppEntry a)
        {
            var src = a.Icon as BitmapSource;
            if (src == null) return;
            try
            {
                Directory.CreateDirectory(iconDir);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
                using (var f = File.Create(IconPath(a.Id))) enc.Save(f);
            }
            catch { }
        }

        public TaskbarState Taskbar = new TaskbarState();
        readonly Dictionary<string, AppEntry> extras = new Dictionary<string, AppEntry>(); // open programs that Windows does not list as apps

        public bool IsRunning(string id) { return Taskbar.Open.Any(o => o.Key == id); }

        // What the menu of an icon offers, on the home screen and in the Dock over apps. The settings are saved by the caller.
        public List<KeyValuePair<string, Action>> MenuFor(AppEntry a, Action open)
        {
            var m = new List<KeyValuePair<string, Action>>();
            Action<string, Action> add = (text, act) => m.Add(new KeyValuePair<string, Action>(text, act));
            var windows = WindowsOf(a.Id); bool uninstall = false;
            if (windows.Count < 2) add("Open", open);
            else foreach (var w in windows.Take(5)) { var h = w; string t = Native.TitleOf(h); add(t == "" ? a.Name : t, delegate { SwitchTo(h); }); }
            if (windows.Count > 0) add(windows.Count == 1 ? "Close" : "Close all " + windows.Count + " windows", delegate { Close(a.Id); });
            if (!IsInstalled(a.Id)) return m;
            foreach (var v in ShellMenu.For(a.Id)) { string name = v; if (name != ShellMenu.Uninstall) add(name, delegate { ShellMenu.Run(a.Id, name); }); else uninstall = true; }
            if (Set.Dock.Contains(a.Id)) add("Remove from Dock", delegate { Set.Dock.Remove(a.Id); });
            else if (Layout.DockHasRoom(Set, IsInstalled)) add("Add to Dock", delegate { Layout.PutInDock(Set, a.Id, null, IsInstalled); });
            if (OnHome(a)) add("Hide from home screen", delegate { Layout.Hide(Set, a.Id); });
            else add("Show on home screen", delegate { Set.Hidden.Remove(a.Id); Set.Shown.Add(a.Id); });
            if (uninstall) add("Uninstall in Windows Settings", OpenUninstall);
            return m;
        }
        public void MenuUsed() { Set.Save(); home.Rebuild(); }

        public List<AppEntry> KeptApps() { return Set.Dock.Select(id => Apps.FirstOrDefault(x => x.Id == id)).Where(a => a != null).ToList(); }

        // Not over the home screen, which has its own, or over Windows' panels.
        public bool DockMayShow
        {
            get
            {
                IntPtr front = Native.GetForegroundWindow();
                return active && !slider.IsOpen && front != IntPtr.Zero && front != home.Handle && !WindowsPanels.Contains(Native.ClassOf(front));
            }
        }

        // Open apps that are not kept in the Dock, in taskbar order.
        public List<AppEntry> OpenApps()
        {
            var list = new List<AppEntry>();
            foreach (var o in Taskbar.Open)
            {
                if (Set.Dock.Contains(o.Key) && IsInstalled(o.Key)) continue;
                var a = Apps.FirstOrDefault(x => x.Id == o.Key);
                if (a == null && !extras.TryGetValue(o.Key, out a))
                {
                    a = new AppEntry { Id = o.Key, Name = string.IsNullOrWhiteSpace(o.Value) ? "App" : o.Value, Icon = Native.LoadIcon(o.Key, 128) ?? ProgramIcon(o.Key) };
                    extras[o.Key] = a;
                }
                list.Add(a);
            }
            return list;
        }

        // The large icon of an installed app, or else what the taskbar shows.
        public ImageSource TrayPicture(string name, List<TrayPictures.Stored> stored)
        {
            var app = Apps.Where(a => a.Icon != null && TrayPictures.StartsWith(name, a.Name)).OrderByDescending(a => a.Name.Length).FirstOrDefault();
            if (app != null) return app.Icon;
            var s = TrayPictures.Find(name, stored);
            return s == null ? null : TrayPictures.Load(s.Picture);
        }

        ImageSource ProgramIcon(string id)
        {
            try
            {
                string exe = "";
                foreach (var h in WindowsOf(id)) { Native.AppIdOf(h, out exe); break; }
                return IconOf(exe);
            }
            catch { return null; }
        }

        static ImageSource IconOf(string exe)
        {
            if (exe == "") return null;
            try
            {
                using (var i = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
            catch { return null; }
        }

        // The windows of an app that the taskbar would show, the last used one first.
        public List<IntPtr> WindowsOf(string id)
        {
            var list = new List<IntPtr>();
            foreach (var h in TaskbarWindows()) { string exe; if (IsSameApp(id, Native.AppIdOf(h, out exe), exe)) list.Add(h); }
            return list;
        }

        // The windows of all apps that the taskbar would show, the last used one first.
        static List<IntPtr> TaskbarWindows()
        {
            var list = new List<IntPtr>();
            uint own = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero || (Native.GetWindowLong(h, -20) & 0x80) != 0) return true;
                int cloaked; uint pid;
                if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                string cls = Native.ClassOf(h);
                if (cls == "Progman" || cls == "WorkerW") return true; // the desktop, which File Explorer runs as well
                Native.GetWindowThreadProcessId(h, out pid);
                if (pid != own) list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // Without the odd invisible helpers that count as windows: no title, no size, or never active.
        public List<IntPtr> OpenWindows()
        {
            return TaskbarWindows().Where(delegate(IntPtr h)
            {
                int ex = Native.GetWindowLong(h, -20); Native.RECT r;
                if (Native.TitleOf(h) == "" || ((ex & 0x08000000) != 0 && (ex & 0x40000) == 0) || Native.ClassOf(h) == "Windows.UI.Core.CoreWindow") return false;
                return Native.IsIconic(h) || (Native.GetWindowRect(h, out r) && r.right > r.left && r.bottom > r.top);
            }).ToList();
        }

        // The app a window belongs to. A program that Windows does not list gets the name of its window.
        public AppEntry AppOf(IntPtr h)
        {
            string exe, id = Native.AppIdOf(h, out exe);
            var a = Apps.FirstOrDefault(x => IsSameApp(x.Id, id, exe));
            if (a != null) return a;
            string key = string.IsNullOrEmpty(id) ? exe : id;
            if (extras.TryGetValue(key, out a)) return a;
            var o = Taskbar.Open.FirstOrDefault(x => IsSameApp(x.Key, id, exe));
            return new AppEntry { Id = key, Name = string.IsNullOrWhiteSpace(o.Value) ? Native.TitleOf(h) : o.Value, Icon = (string.IsNullOrEmpty(id) ? null : Native.LoadIcon(id, 128)) ?? IconOf(exe) };
        }

        // Older programs do not tell their id. The taskbar then uses the path of the program, or an id
        // with the program's name in it, such as Microsoft.Windows.Explorer. Store apps, with a "!" in
        // their id, always tell it. A path can start with a code for a Windows folder, in braces.
        public static bool IsSameApp(string id, string windowId, string exe)
        {
            if (!string.IsNullOrEmpty(windowId)) return string.Equals(id, windowId, StringComparison.OrdinalIgnoreCase);
            string file = exe.Substring(exe.LastIndexOf('\\') + 1);
            if (file == "") return false;
            if (id.Contains("!")) return false;
            if (id.Contains("\\")) return exe.EndsWith(id.StartsWith("{") ? id.Substring(id.IndexOf('}') + 1) : id, StringComparison.OrdinalIgnoreCase);
            int dot = file.LastIndexOf('.');
            return id.Split('.', '_').Contains(dot > 0 ? file.Substring(0, dot) : file, StringComparer.OrdinalIgnoreCase);
        }

        public void SwitchTo(IntPtr h)
        {
            StopTakeOver(); // it would bring the home screen back
            if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9);
            Native.BringForward(h);
        }

        // Asks the windows to close, so an app can still offer to save.
        public void Close(string id) { foreach (var h in WindowsOf(id)) CloseWindow(h); }
        public void CloseWindow(IntPtr h) { Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); taskbarReader.Soon(); }

        // Windows opens its panel of hidden icons at the taskbar, each time anew. From the home screen
        // it belongs below the button that was tapped.
        public void ShowHiddenIcons(Point below)
        {
            if (Taskbar.Hidden == null) return;
            iconDrop.Expect(below);
            PressTaskbar(Taskbar.Hidden);
        }

        public void PressTaskbar(System.Windows.Automation.AutomationElement e)
        {
            panelOverHome = home.IsVisible && Native.GetForegroundWindow() == home.Handle;
            TaskbarReader.Press(e);
        }

        // An icon from the taskbar's corner, pressed on the home screen. "below" is the place for its menu.
        readonly MenuDrop menuDrop = new MenuDrop();
        public void PressIcon(System.Windows.Automation.AutomationElement e, string name, Point below, bool menu)
        {
            Native.AllowSetForegroundWindow(-1);
            menuDrop.Expect(below);
            if (!menu && name != TaskbarState.OneLine(tray.Text)) { PressTaskbar(e); return; } // a click on our own icon would do nothing
            panelOverHome = home.IsVisible && Native.GetForegroundWindow() == home.Handle;
            TaskbarReader.PressRight(e);
        }

        public void Launch(AppEntry a)
        {
            var open = WindowsOf(a.Id);
            if (open.Count > 0) { SwitchTo(open[0]); return; }
            int place = IsRunning(a.Id) ? Taskbar.Ids.IndexOf(a.Id) : -1;
            if (place >= 0 && place < 10) { Native.WinShortcut((byte)(place == 9 ? 0x30 : 0x31 + place)); return; } // Win+1 to Win+0
            IntPtr h;
            if (running.TryGetValue(a.Id, out h))
            {
                if (Maximizer.IsAppWindow(h)) // also rejects cloaked leftovers of closed Store apps
                {
                    if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9);
                    Native.SetForegroundWindow(h);
                    return;
                }
                running.Remove(a.Id);
                max.Forget(h);
            }
            pending[a.Id] = DateTime.Now.AddSeconds(10);
            Native.AllowSetForegroundWindow(-1);
            Run("shell:AppsFolder\\" + a.Id);
        }

        // Windows' list of installed apps, where they can be uninstalled.
        public void OpenUninstall()
        {
            try { System.Diagnostics.Process.Start("ms-settings:appsfeatures"); } catch { }
        }

        static void Run(string target)
        {
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + target + "\""); } catch { }
        }

        public void GoHome()
        {
            slideDock.Leave(); taskbarReader.Soon(); NoteApp(Native.GetForegroundWindow()); home.Present(); UpdateButton();
        }

        // Store apps can still be hidden when they come forward, so this is also asked later on.
        void NoteApp(IntPtr h) { if (Maximizer.IsAppWindow(h)) lastApp = h; }

        // The Win key opens the home screen, and goes back to the last app when it is open already.
        void HomeOrBack()
        {
            if (!home.IsVisible || Native.GetForegroundWindow() != home.Handle || home.SwitcherOpen || home.Editing) { GoHome(); return; }
            IntPtr to = IsOpen(lastApp) ? lastApp : IntPtr.Zero;
            if (to == IntPtr.Zero) Native.EnumWindows(delegate(IntPtr h, IntPtr l) { if (!IsOpen(h)) return true; to = h; return false; }, IntPtr.Zero); // front to back
            if (to != IntPtr.Zero) { Native.BringForward(to); return; }
            home.Hide(); // nothing to go back to but the desktop
            UpdateButton();
        }

        static bool IsOpen(IntPtr h) { return Maximizer.IsAppWindow(h) && !Native.IsIconic(h); }

        void HideStart()
        {
            if (shownStart != IntPtr.Zero && !winKey.StartWanted && !IsStartMenu(shownStart)) shownStart = IntPtr.Zero;
            startHider.Request(Set.WinKey && shownStart == IntPtr.Zero && !winKey.StartWanted);
        }

        // Start shows itself before it takes the keyboard, so one try is not enough: keep the home
        // screen in front until Start has closed.
        void TakeOver(IntPtr start)
        {
            StopQuiet(); waitingStart = IntPtr.Zero;
            if (takeOver != null) return;
            tookOver = TouchReader.Now;
            GoHome();
            int n = 0, escAt = 0, seen = 0;
            takeOver = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) };
            takeOver.Tick += delegate
            {
                bool front = Native.GetForegroundWindow() == home.Handle, open = IsStartMenu(start);
                n++; tookOver = TouchReader.Now;
                if (open) seen = n; // it stays for as long as the finger does
                if (active && n < 500 && n - seen < 50 && (open || !front))
                {
                    // While it closes, Start hands over to the app that was in front before.
                    if (!front && (!open || Maximizer.IsAppWindow(Native.GetForegroundWindow()))) home.ComeForward();
                    // Esc is what closes Start; coming forward does not. Only once Start has the keyboard.
                    else if (open && n >= escAt && Native.ClassOf(Native.GetForegroundWindow()) == "Windows.UI.Core.CoreWindow") { escAt = n + 8; Native.Press(0x1B); }
                    return;
                }
                StopTakeOver();
                UpdateButton();
            };
            takeOver.Start();
        }
        DispatcherTimer takeOver; long tookOver; // the last moment it was busy

        void StopTakeOver()
        {
            if (takeOver == null) return;
            takeOver.Stop(); takeOver = null;
            if (active) HideStart();
        }

        public bool ClosingStart { get { return takeOver != null; } }

        // Windows opens Start for every swipe up, long before the finger shows how far it goes. Over an
        // app Start waits, out of sight, until that is clear.
        IntPtr swipeFrom, waitingStart; bool sliding, dockWasUp;
        bool WaitForSwipe(IntPtr start)
        {
            if (takeOver != null || !(touch.Edge.Busy || quiet != null) || touch.Edge.Move == EdgeMove.Far || !Maximizer.IsAppWindow(swipeFrom)) return false;
            waitingStart = start; tookOver = TouchReader.Now;
            return true;
        }

        void SwipeEnded(EdgeMove m)
        {
            if (!active) return;
            if (m == EdgeMove.Short || m == EdgeMove.Far) slider.Land();
            bool app = Maximizer.IsAppWindow(swipeFrom);
            if (swipeFrom == home.Handle) { if (m == EdgeMove.Short || m == EdgeMove.Far) home.FirstPage(); }
            else if (m == EdgeMove.Short && app && Set.WinKey)
            {
                if (dockWasUp) { if (waitingStart != IntPtr.Zero) TakeOver(waitingStart); else GoHome(); return; } // the second swipe goes on
                slideDock.ShowForTouch(); CloseQuietly(true);
            }
            else if (m == EdgeMove.Side && waitingStart != IntPtr.Zero) CloseQuietly(!sliding);
            else if (m == EdgeMove.None && waitingStart != IntPtr.Zero) TakeOver(waitingStart);
        }

        // Closes Start and leaves the app where it is. Start can come up to a moment after the swipe.
        DispatcherTimer quiet;
        void CloseQuietly(bool back)
        {
            StopQuiet();
            int n = 0, escAt = 0;
            quiet = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(30) };
            quiet.Tick += delegate
            {
                n++; tookOver = TouchReader.Now;
                bool open = waitingStart != IntPtr.Zero && IsStartMenu(waitingStart);
                IntPtr front = Native.GetForegroundWindow();
                if (active && n < 100 && (open || (waitingStart == IntPtr.Zero && n < 25)))
                {
                    if (open && n >= escAt && Native.ClassOf(front) == "Windows.UI.Core.CoreWindow") { escAt = n + 8; Native.Press(0x1B); }
                    return;
                }
                StopQuiet(); waitingStart = IntPtr.Zero;
                if (!active) return;
                if (back && front != swipeFrom && !Maximizer.IsAppWindow(front) && front != home.Handle && IsOpen(swipeFrom)) Native.BringForward(swipeFrom);
                HideStart(); UpdateButton();
            };
            quiet.Start();
        }
        void StopQuiet() { if (quiet != null) { quiet.Stop(); quiet = null; } }

        // Start only opens during a touch when that touch is a swipe from the bottom edge. It does not
        // open again for a swipe that comes while it is still closing, so that one counts as well.
        bool HeldFromEdge(long since)
        {
            if (!active || tookOver < since || !touch.MayHold) return false;
            touch.Edge.Drop();
            if (waitingStart != IntPtr.Zero) TakeOver(waitingStart);
            ShowSwitcher();
            return true;
        }

        public void ShowSwitcher() { ShowSwitcher(null); }
        void ShowSwitcher(string app)
        {
            if (!active) return;
            if (!home.IsVisible || Native.GetForegroundWindow() != home.Handle) GoHome();
            home.OpenSwitcher(app);
        }

        // The Start button cannot be reassigned, so the home screen takes over once Start appears.
        // Its window always exists; it is only "cloaked" while closed. Titles depend on the language.
        static bool IsStartMenu(IntPtr h) { return IsOpenPanelOf(h, "StartMenuExperienceHost"); }

        static bool IsOpenPanelOf(IntPtr h, string program)
        {
            if (Native.ClassOf(h) != "Windows.UI.Core.CoreWindow") return false;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked != 0) return false;
            uint pid; Native.GetWindowThreadProcessId(h, out pid);
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) return p.ProcessName == program; } catch { return false; }
        }

        public void Sleep()
        {
            // After a moment, so letting go of the button does not wake the screen again.
            var d = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            d.Tick += delegate
            {
                d.Stop();
                if (Native.SleepsWithScreen()) Native.PostMessage(home.Handle, 0x112, new IntPtr(0xF170), new IntPtr(2)); // screen off
                else WF.Application.SetSuspendState(WF.PowerState.Suspend, false, false);
            };
            d.Start();
        }

        // Without /f, so apps can still ask about unsaved work.
        public static void PowerOff(string args)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", args) { UseShellExecute = false, CreateNoWindow = true }); } catch { }
        }

        // The shortcut would close the panel if it is open already.
        // From the top edge: the control panel in the right corner, notifications elsewhere. The edge
        // windows and the touch screen can both report the same pull, and a second one would close it.
        long pulledDown;
        public void PullDown(bool notifications)
        {
            if (ContactReader.Now - pulledDown < 700) return;
            pulledDown = ContactReader.Now;
            if (notifications) Shortcut(KeyNotifications); else OpenControlPanel();
        }
        public void OpenControlPanel() { if (Native.ClassOf(Native.GetForegroundWindow()) != PanelToTop.ClassName) Shortcut(KeyQuickSettings); }

        // Windows' own panels, opened with their Win shortcuts. The matching links and shell
        // commands open the wrong window or an error on this version of Windows.
        public const byte KeyQuickSettings = 0x41, KeyNotifications = 0x4E, KeySearch = 0x53, KeyWidgets = 0x57, KeyLanguage = 0x20;
        static readonly HashSet<string> WindowsPanels = new HashSet<string> { "ControlCenterWindow", "Windows.UI.Core.CoreWindow", "WindowsDashboard", "XamlExplorerHostIslandWindow", IconDrop.ClassName, "Shell_TrayWnd" };
        bool panelOverHome; // a panel was opened from the home screen, which is still behind it

        public void Shortcut(byte key)
        {
            panelOverHome = home.IsVisible && Native.GetForegroundWindow() == home.Handle;
            if (key == KeyQuickSettings) panelToTop.Expect();
            Native.WinShortcut(key);
        }

        // Opens Windows' own search and types what was searched for here, once it has the keyboard.
        public void SearchWindows(string text)
        {
            Shortcut(KeySearch);
            if (text == "") return;
            int n = 0, ready = 0;
            var d = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            d.Tick += delegate
            {
                ready = IsOpenPanelOf(Native.GetForegroundWindow(), "SearchHost") ? ready + 1 : 0;
                if (ready < 8 && ++n < 60) return; // it loses the first letters when they come too early
                d.Stop();
                if (ready >= 8) Native.Type(text);
            };
            d.Start();
        }

        public void ShowDesktop()
        {
            home.Hide();
            try { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); shell.MinimizeAll(); } catch { }
            UpdateButton();
        }

        void BuildTray()
        {
            var m = new WF.ContextMenuStrip();
            AddMode(m, "Automatic (follow the keyboard)", Mode.Auto);
            AddMode(m, "Always tablet", Mode.Tablet);
            AddMode(m, "Always desktop", Mode.Desktop);
            m.Items.Add(new WF.ToolStripSeparator());
            var start = new WF.ToolStripMenuItem("Start with Windows") { Checked = File.Exists(startupLink) };
            start.Click += delegate { ToggleStartup(); start.Checked = File.Exists(startupLink); };
            m.Items.Add(start);
            var key = new WF.ToolStripMenuItem("Windows key and Start open Tablet Home") { Checked = Set.WinKey };
            key.Click += delegate { Set.WinKey = key.Checked = !Set.WinKey; Set.Save(); winKey.Set(active && Set.WinKey); if (active) HideStart(); UpdateButton(); };
            m.Items.Add(key);
            var big = new WF.ToolStripMenuItem("Make everything bigger in tablet mode") { Checked = Set.Bigger };
            big.Click += delegate { Set.Bigger = big.Checked = !Set.Bigger; Set.Save(); if (active) { scale.Request(Set.Bigger); FitWindows(); } };
            m.Items.Add(big);
            var pad = new WF.ToolStripMenuItem("Mac-style trackpad gestures in tablet mode") { Checked = Set.MacPad };
            pad.Click += delegate { Set.MacPad = pad.Checked = !Set.MacPad; Set.Save(); UsePad(); };
            m.Items.Add(pad);
            var round = new WF.ToolStripMenuItem("Show floating Home button") { Checked = Set.FloatButton };
            round.Click += delegate { Set.FloatButton = round.Checked = !Set.FloatButton; Set.Save(); UpdateButton(); };
            m.Items.Add(round);
            m.Items.Add("Sort home screen A to Z", null, delegate { Set.Order.Clear(); Set.Save(); home.Rebuild(); });
            m.Items.Add("Check for updates", null, delegate { ShowUpdate(); });
            m.Items.Add("Exit", null, delegate { Exit(); });
            tray.ContextMenuStrip = m;
            tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray.Visible = true;
        }

        UpdateWindow update;
        void ShowUpdate()
        {
            if (update != null) { update.Activate(); return; }
            update = new UpdateWindow(this);
            update.Closed += delegate { update = null; };
            update.Show(); update.Activate();
        }

        void AddMode(WF.ContextMenuStrip m, string text, Mode mode)
        {
            var i = new WF.ToolStripMenuItem(text) { Tag = mode };
            i.Click += delegate { SetMode(mode); };
            m.Items.Add(i);
        }

        void ToggleStartup()
        {
            try
            {
                if (File.Exists(startupLink)) { File.Delete(startupLink); return; }
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic lnk = sh.CreateShortcut(startupLink);
                lnk.TargetPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                lnk.Save();
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Tablet Home"); }
        }

        public void Exit()
        {
            if (Exiting) return;
            if (active) { active = false; max.Leave(); }
            tap.Finish();
            scale.Finish();
            PadOwner.Claim(PadOwner.TabletHome, false);
            padSetting.Finish();
            taskbarHider.Finish();
            startHider.Finish();
            iconDrop.Stop();
            Exiting = slider.MayClose = true;
            winKey.Set(false);
            foreach (var h in hooks) Native.UnhookWinEvent(h);
            tray.Visible = false; tray.Dispose();
            Application.Current.Shutdown();
        }
    }

    static class Program
    {
        public static int CommandMessage;
        public const string InstanceName = "TabletHome.SingleInstance", TaskbarMarker = "restore-taskbar.flag";

        // Optional commands for a running copy: /auto /tablet /desktop /exit
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "/guard")
                TaskbarHider.Guard(args[1], System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), TaskbarMarker));
            else if (PadSetting.Handle(args)) return;
            else if (args.Length == 2 && args[0] == "/after")
            {
                // Started by an update: the old version puts everything back first.
                try { using (var p = System.Diagnostics.Process.GetProcessById(int.Parse(args[1]))) p.WaitForExit(20000); } catch { } // gone already
                Run(new string[0]);
            }
            else Run(args);
        }

        // Apart from Main, so the guard does not load what only the screens need.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run(string[] args)
        {
            CommandMessage = Native.RegisterWindowMessage("TabletHome.Command");
            bool first;
            using (new Mutex(true, InstanceName, out first))
            {
                string a = args.Length > 0 ? args[0].TrimStart('/', '-').ToLowerInvariant() : "";
                if (!first)
                {
                    int c = a == "auto" ? 0 : a == "tablet" ? 1 : a == "desktop" ? 2 : a == "exit" ? 9 : -1;
                    if (c >= 0) Native.PostMessage(new IntPtr(0xffff), CommandMessage, new IntPtr(c), IntPtr.Zero);
                    return;
                }
                if (a == "exit") return;
                string dir = System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Controller ctl = null;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    try { File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), DateTime.Now + " " + e.Exception + "\r\n"); } catch { }
                    e.Handled = true;
                };
                app.Startup += delegate
                {
                    try { ctl = new Controller(dir); }
                    catch (Exception e)
                    {
                        MessageBox.Show("Tablet Home could not start.\n\n" + e.Message, "Tablet Home");
                        Environment.Exit(1); // windows may be half built, so skip the normal shutdown
                    }
                };
                app.SessionEnding += delegate { if (ctl != null) ctl.Exit(); };
                app.Run();
            }
        }
    }
}
