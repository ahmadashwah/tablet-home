// Checks for the parts of Tablet Home that need no screen. Run with test.ps1.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TabletHome
{
    static class Tests
    {
        static int failed;

        static void Same(string what, IEnumerable<string> got, params string[] want)
        {
            string g = string.Join(",", got), w = string.Join(",", want);
            if (g == w) { Console.WriteLine("ok    " + what); return; }
            failed++;
            Console.WriteLine("FAIL  " + what + "\n      got  " + g + "\n      want " + w);
        }
        static void True(string what, bool ok) { Same(what, new[] { ok.ToString() }, "True"); }

        static string Temp() { return Path.Combine(Path.GetTempPath(), "tablethome-test-" + Guid.NewGuid().ToString("N") + ".txt"); }
        static Settings Fresh() { return new Settings(Temp()); }

        static Settings Reload(params string[] lines)
        {
            string p = Temp();
            try { File.WriteAllLines(p, lines); return new Settings(p); } finally { File.Delete(p); }
        }
        static Settings SaveAndLoad(Action<Settings> change)
        {
            string p = Temp();
            try { var s = new Settings(p); change(s); s.Save(); return new Settings(p); } finally { File.Delete(p); }
        }
        static bool All(string id) { return true; }

        static int Main()
        {
            var abc = new[] { "a", "b", "c", "d" };

            Same("no saved order keeps A to Z", Layout.Arrange(new string[0], abc), abc);
            Same("new apps go last, missing and repeated ones are skipped", Layout.Arrange(new[] { "c", "gone", "a", "c" }, abc), "c", "a", "b", "d");

            True("corner: a pull straight down counts", CornerStrip.IsPull(0, 40));
            True("corner: a slanting pull counts", CornerStrip.IsPull(-60, 40));
            True("corner: a tap does not", !CornerStrip.IsPull(3, 4));
            True("corner: a sideways swipe does not", !CornerStrip.IsPull(-200, 40));
            True("corner: a push up does not", !CornerStrip.IsPull(0, -40));

            var k = new WinTap(); k.Feed(true, false, true, false); True("Win key: a tap counts", k.Feed(true, true, false, false));
            k.Feed(true, false, true, false); k.Feed(true, false, false, false); True("Win key: holding it counts once", k.Feed(true, true, false, false) && !k.Feed(true, true, false, false));
            k.Feed(true, false, true, false); k.Feed(false, false, true, false); k.Feed(false, true, false, false); True("Win key: a shortcut does not", !k.Feed(true, true, false, false));
            k.Feed(true, false, true, true); True("Win key: with Ctrl held does not", !k.Feed(true, true, false, false));
            k.Feed(true, false, true, false); k.Feed(false, false, true, false); k.Feed(true, false, true, false); True("Win key: works after Win+L hid the release", k.Feed(true, true, false, false));
            True("Win key option: on unless switched off", Reload("mode=Tablet").WinKey && !Reload("winkey=off").WinKey && !SaveAndLoad(q => q.WinKey = false).WinKey);

            var s = Fresh(); Layout.PutOnPages(s, abc, "a", "d"); Same("move forward", s.Order, "b", "c", "a", "d");
            s = Fresh(); Layout.PutOnPages(s, abc, "d", "a"); Same("move back", s.Order, "d", "a", "b", "c");
            s = Fresh(); Layout.PutOnPages(s, abc, "b", null); Same("move to the end", s.Order, "a", "c", "d", "b");
            s = Fresh(); Layout.PutOnPages(s, abc, "b", "b"); Same("dropping on itself changes nothing", s.Order);
            s = Fresh(); s.Order.AddRange(new[] { "gone", "a", "b" }); Layout.PutOnPages(s, new[] { "a", "b", "new" }, "b", "a");
            Same("an uninstalled app keeps its place", s.Order, "gone", "b", "a", "new");

            s = Fresh(); s.Dock.AddRange(new[] { "x", "y" }); Layout.PutOnPages(s, abc, "x", "b");
            Same("Dock to pages: order", s.Order, "a", "x", "b", "c", "d"); Same("Dock to pages: Dock", s.Dock, "y");
            Layout.PutInDock(s, "c", "y", All); Same("pages to Dock", s.Dock, "c", "y");
            Layout.PutInDock(s, "c", null, All); Same("reorder in the Dock", s.Dock, "y", "c");
            s = Fresh(); s.Dock.AddRange(Enumerable.Range(1, 8).Select(i => "app" + i));
            True("a ninth Dock app is refused", !Layout.PutInDock(s, "a", null, All) && s.Dock.Count == 8);
            True("a full Dock can still be reordered", Layout.PutInDock(s, "app8", "app1", All) && s.Dock[0] == "app8" && s.Dock.Count == 8);
            True("uninstalled apps do not fill the Dock", Layout.PutInDock(s, "a", null, id => id != "app3") && s.Dock.Count == 9);

            s = Fresh(); Layout.PutTogether(s, abc, "b", "d");
            var f = s.Folders.Single();
            Same("a folder takes the target's place", s.Order, "a", f.Key, "c"); Same("a folder holds both apps", f.Apps, "b", "d"); Same("a new folder's name", new[] { f.Name }, "Folder");
            Layout.PutTogether(s, new[] { "a", f.Key, "c" }, f.Key, "a");
            Same("add to a folder", f.Apps, "b", "d", "a"); Same("an added app leaves the pages", s.Order, f.Key, "c");
            Layout.PutTogether(s, new[] { f.Key, "c" }, f.Key, "a"); Same("adding twice changes nothing", f.Apps, "b", "d", "a");
            Layout.PutOnPages(s, new[] { f.Key, "c" }, "a", "c"); Layout.PutOnPages(s, new[] { f.Key, "a", "c" }, "b", null);
            Same("take apps out", s.Order, f.Key, "a", "c", "b"); Same("one app left keeps the folder", f.Apps, "d");
            Layout.PutOnPages(s, new[] { f.Key, "a", "c", "b" }, "d", f.Key);
            True("the last app out removes the folder", s.Folders.Count == 0); Same("the last app lands where it was dropped", s.Order, "d", "a", "c", "b");

            s = Fresh(); Layout.PutTogether(s, abc, "a", "b"); Layout.PutTogether(s, new[] { s.Folders[0].Key, "c", "d" }, "c", "a");
            Same("move from one folder to a new one", s.Folders.Select(x => string.Join("+", x.Apps)), "b", "c+a");
            Layout.PutInDock(s, "b", null, All); Same("the Dock takes the last app and the folder goes", s.Folders.Select(x => string.Join("+", x.Apps)), "c+a");
            Same("no leftover folder in the order", s.Order, s.Folders[0].Key, "d");

            var r = SaveAndLoad(x => { x.Dock.Add("k"); Layout.PutTogether(x, new[] { "a=1!x", "b", "c" }, "b", "a=1!x"); x.Folders[0].Name = Layout.CleanName(" W|o=rk\r\nstuff "); });
            Same("saved folder name", r.Folders.Select(x => x.Name), "W|o=rk  stuff"); Same("saved folder apps", r.Folders[0].Apps, "b", "a=1!x");
            Same("saved order", r.Order, r.Folders[0].Key, "c"); Same("saved Dock", r.Dock, "k");
            Same("an empty name goes back to Folder", new[] { Layout.CleanName(" \r\n ") }, "Folder");

            r = Reload("mode=Tablet", "floatY=0.5", "dock=x");
            True("an older settings file still loads", r.Mode == Mode.Tablet && r.Dock.Count == 1 && r.Order.Count == 0 && r.Folders.Count == 0);
            r = Reload("folder=ab1|One", "folder=ab1|Again", "folder=|none", "folder=broken", "folder=e|Empty", "infolder=ab1|a", "infolder=ab1|a", "infolder=zz|lost", "infolder=ab1", "order=folder:ab1", "order=folder:e");
            Same("damaged folder lines are skipped", r.Folders.Select(x => x.Name + ":" + string.Join("+", x.Apps)), "One:a");
            r = Reload("infolder=q|b", "folder=p|P", "folder=q|Q", "infolder=p|a", "infolder=q|a");
            Same("an app listed in two folders stays in the first", r.Folders.Select(x => x.Name + ":" + string.Join("+", x.Apps)), "P:a", "Q:b");

            True("225% is one step above a recommended 200%", DisplayScale.StepFor(225, -4, 3) == 1 && DisplayScale.StepFor(200, -4, 3) == 0);
            True("steps count from another recommended scale too", DisplayScale.StepFor(225, -2, 4) == 3 && DisplayScale.StepFor(100, -2, 4) == -2);
            True("a scale the screen lacks is refused", DisplayScale.StepFor(225, -2, 2) == null && DisplayScale.StepFor(210, -4, 3) == null);
            True("the home screen keeps its size", Math.Abs(DisplayScale.ZoomFor(2.25) * 2.25 - 2) < 1e-9 && DisplayScale.ZoomFor(2) == 1 && DisplayScale.ZoomFor(1.5) == 1);
            True("bigger display is on unless turned off", Reload("mode=Auto").Bigger && !SaveAndLoad(x => x.Bigger = false).Bigger);
            var bar = new TaskbarState();
            bar.AddApp("Appid: MSEdge", "Microsoft Edge pinned"); bar.AddApp("Appid: X!App", "A - B - 2 running windows pinned"); bar.AddApp("Appid: C:\\p\\q.exe", "Q - 1 running window"); bar.AddApp("Appid: X!App", "A - 1 running window"); bar.AddApp("StartButton", "Start");
            Same("taskbar buttons in order", bar.Ids, "MSEdge", "X!App", "C:\\p\\q.exe");
            Same("only open apps, with their names", bar.Open.Select(o => o.Key + "=" + o.Value), "X!App=A - B", "C:\\p\\q.exe=Q");
            True("a window belongs to the app with its id", Controller.IsSameApp("MSEdge", "msedge", @"C:\e\msedge.exe") && !Controller.IsSameApp("MSEdge", "Other", @"C:\e\MSEdge"));
            True("without an id the program decides", Controller.IsSameApp(@"{6D809377}\Git\git-gui.exe", null, @"C:\Git\Git-Gui.exe") && !Controller.IsSameApp(@"{6D809377}\Git\git-gui.exe", null, @"C:\Git\gui.exe") && !Controller.IsSameApp("x", null, ""));
            True("a program does not pass for a Store app or for its namesake elsewhere", !Controller.IsSameApp("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", null, @"C:\x\app.exe") && !Controller.IsSameApp(@"{6D809377}\Git\setup.exe", null, @"C:\Other\setup.exe") && Controller.IsSameApp(@"C:\Tools\a.exe", null, @"c:\tools\A.exe"));
            True("or an id that names the program", Controller.IsSameApp("Microsoft.Windows.Explorer", null, @"C:\Windows\explorer.exe") && Controller.IsSameApp("Microsoft.Office.WINWORD.EXE.15", null, @"C:\o\WINWORD.EXE") && !Controller.IsSameApp("Microsoft.InternetExplorer.Default", null, @"C:\Windows\explorer.exe"));
            True("open apps fit, or leave a place for the rest", Layout.OpenRoom(1368, 4, 9) == 9 && Layout.OpenRoom(1368, 4, 10) == 8 && Layout.OpenRoom(1368, 4, 12) == 8 && Layout.OpenRoom(912, 8, 3) == 0);
            True("the control panel starts above the screen and ends in place", PanelToTop.Above(0) == 1 && PanelToTop.Above(-1) == 1 && PanelToTop.Above(0.5) < 0.2 && PanelToTop.Above(1) == 0 && PanelToTop.Above(9) == 0);

            Func<double, int, int, HoldWatch> swipe = delegate(double far, int rest, int fingers)
            {
                var h = new HoldWatch(); long t = 1000;
                for (int i = 0; i <= 10; i++) h.Feed(1, 0.7, 1 - far * i / 10, t += 15);
                for (int i = 0; i < rest / 15; i++) h.Feed(fingers, 0.7 + (i % 2) * 0.004, 1 - far, t += 15);
                return h;
            };
            True("hold: a swipe that stops counts", swipe(0.3, 600, 1).Held(1165 + 600));
            True("hold: a swipe that goes on does not", !swipe(0.3, 150, 1).Held(1165 + 150));
            True("hold: a finger that stays where it came down does not", !swipe(0.01, 900, 1).Held(1165 + 900));
            True("hold: two fingers do not", !swipe(0.3, 600, 2).Held(1165 + 600));
            var hw = swipe(0.3, 600, 1); True("hold: not once the reports stop", !hw.Held(1165 + 1200));
            hw.Done(); True("hold: only once for each touch", !hw.Held(1165 + 600));
            hw.Feed(0, 0, 0, 1800); True("hold: not after letting go", !hw.Down && !hw.Held(1800));

            var hs = SaveAndLoad(x => { x.Dock.Add("a"); x.Shown.Add("a"); x.Shown.Add("b"); Layout.Hide(x, "a"); Layout.Hide(x, "a"); });
            True("a hidden app leaves the pages and the Dock, others stay", hs.Hidden.Contains("a") && !hs.Shown.Contains("a") && !hs.Dock.Contains("a") && hs.Shown.Contains("b"));

            var ps = Fresh(); ps.Dock.Add("a"); ps.Dock.Add("own");
            Layout.FollowPins(ps, new List<string> { "a", "old" }, x => true);
            Same("pins from before are not added", ps.Dock, "a", "own");
            True("nothing to do while the pins stay the same", !Layout.FollowPins(ps, new List<string> { "old", "a" }, x => true));
            Layout.FollowPins(ps, new List<string> { "a", "old", "new" }, x => true);
            Same("a new pin goes to the end of the Dock", ps.Dock, "a", "own", "new");
            ps.Dock.Remove("new"); Layout.FollowPins(ps, new List<string> { "a", "old", "new" }, x => true);
            Same("taken out of the Dock it stays out", ps.Dock, "a", "own");
            Layout.FollowPins(ps, new List<string> { "old", "new" }, x => true);
            Same("an unpinned app leaves the Dock, others stay", ps.Dock, "own");
            True("a pin waits until its app is known", !Layout.FollowPins(ps, new List<string> { "old", "new", "late" }, x => x != "late") && Layout.FollowPins(ps, new List<string> { "old", "new", "late" }, x => true) && ps.Dock.Contains("late"));
            for (int i = 0; ps.Dock.Count < Layout.DockLimit; i++) ps.Dock.Add("x" + i);
            var more = new List<string> { "old", "new", "late", "full" };
            True("a pin waits while the Dock is full", !Layout.FollowPins(ps, more, x => true) && ps.Dock.Remove("own") && Layout.FollowPins(ps, more, x => true) && ps.Dock.Contains("full"));
            Same("pins survive a restart", SaveAndLoad(x => x.Pins = new List<string> { "a!b", @"C:\c d.exe" }).Pins, "a!b", @"C:\c d.exe");
            True("no look at the pins yet is remembered as such, and no pins as none", SaveAndLoad(x => { }).Pins == null && SaveAndLoad(x => x.Pins = new List<string>()).Pins.Count == 0);
            True("a damaged list of pins is not used", Native.ReadPins(new byte[] { 0, 9, 9, 9, 9 }) == null && Native.ReadPins(new byte[] { 7 }) == null && Native.ReadPins(new byte[0]) == null && Native.ReadPins(new byte[] { 0xFF }).Count == 0);
            var real = Controller.PinSource();
            if (real != null) { var list = Native.ReadPins(real); Console.WriteLine("      pinned here: " + (list == null ? "not readable" : string.Join(", ", list.Select(x => x.Key == "" ? x.Value : x.Key)))); }

            var kept = new List<TrayPictures.Stored> { new TrayPictures.Stored { Program = "TabletHome" }, new TrayPictures.Stored { Program = "Taskmgr", Tip = "Task Manager" }, new TrayPictures.Stored { Program = "explorer", Guid = "{6da68f06-00f1-4e6e-8158-7f1ffd4f9db9}" }, new TrayPictures.Stored { Program = "MoNotificationUx", Guid = "{7820AE81-23E3-4229-82C1-E41CB67D5B9C}" } };
            Same("the pictures of taskbar icons are found by name", new[] { "Tablet Home: tablet mode", "Task Manager", "Bluetooth Devices", "Your device needs to restart to install updates.", "Something else", "" }.Select(x => { var found = TrayPictures.Find(x, kept); return found == null ? "none" : found.Program; }), "TabletHome", "Taskmgr", "explorer", "MoNotificationUx", "none", "none");
            True("a name only counts as a whole word", TrayPictures.StartsWith("Windows Security - No actions", "Windows Security") && !TrayPictures.StartsWith("iCloudy", "iCloud") && !TrayPictures.StartsWith("x", ""));
            True("a damaged picture is no picture", TrayPictures.Load(new byte[] { 1, 2, 3 }) == null);

            Same("Windows' part of the menu, in our order and without pins", ShellMenu.Pick(new[] { "Open", "Open file location", "Run as administrator", "Uninstall", "Unpi&n from Start", "Create &shortcut", "", null }), "Run as administrator", "Open file location", "Create shortcut", "Uninstall");
            True("an app that is gone has no such part", ShellMenu.For("Nothing.Here!App").Count == 0);
            Console.WriteLine("      File Explorer offers: " + string.Join(", ", ShellMenu.For("Microsoft.Windows.Explorer")));

            var icons = new TaskbarState(); string none = icons.Signature;
            icons.HiddenIcons.Add(new KeyValuePair<string, System.Windows.Automation.AutomationElement>("WhatsApp", null)); bool noticed = icons.Signature != none;
            icons.Icons.Add(new KeyValuePair<string, System.Windows.Automation.AutomationElement>("Claude", null));
            Same("taskbar icons: those in view, then the hidden ones", icons.AllIcons.Select(i => i.Key), "Claude", "WhatsApp");
            True("a new hidden icon is noticed", noticed);
            True("the hidden icons open below the button and stay on the screen", IconDrop.LeftBelow(1000, 400, 0, 2736) == 800 && IconDrop.LeftBelow(2700, 400, 0, 2736) == 2328 && IconDrop.LeftBelow(10, 400, 0, 2736) == 8);

            Func<string, string, string, string> json = (tag, url, sum) => "{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"notes.txt\"},{\"name\":\"TabletHome.exe\",\"browser_download_url\":\"" + url + "\",\"digest\":\"" + sum + "\"}]}";
            string sha = "sha256:" + new string('a', 64), file = Updater.Files + "v1.2/TabletHome.exe";
            var rel = Updater.Parse(json("v1.2", file, sha));
            True("update: a release is read", rel != null && rel.Number == new Version(1, 2, 0) && rel.Url == file && rel.Hash == new string('a', 64));
            True("update: a file from elsewhere is refused", Updater.Parse(json("v1.2", "https://example.com/TabletHome.exe", sha)) == null);
            True("update: one without a checksum is refused", Updater.Parse(json("v1.2", file, "")) == null);
            True("update: no program or no version number, no update", Updater.Parse("{\"tag_name\":\"v2.0\",\"assets\":[]}") == null && Updater.Parse(json("newest", file, sha)) == null && Updater.Parse("[]") == null);
            True("update: 1.10 is newer than 1.9", Updater.Parse(json("v1.10.0", file, sha)).Number > Updater.Parse(json("1.9.5", file, sha)).Number);

            True("trackpad gestures are on unless turned off", Reload("mode=Auto").MacPad && !SaveAndLoad(x => x.MacPad = false).MacPad);

            // Where the pointer is, for how long: e at the edge, d on the Dock, o elsewhere. Gives whether the Dock is up after each.
            Func<string, string> dockUp = delegate(string steps)
            {
                var d = new DockEdge(); long now = 1000; var said = new List<string>();
                foreach (var step in steps.Split(' ')) { bool up = false; for (int ms = int.Parse(step.Substring(1)); ms >= 0; ms -= 50) up = d.Feed(step[0] == 'e', step[0] == 'd', now += 50); said.Add(up ? "up" : "-"); }
                return string.Join(" ", said);
            };
            Same("Dock: comes up when the pointer rests at the edge, not when it passes", new[] { dockUp("e100"), dockUp("e400"), dockUp("e100 o50 e100") }, "-", "up", "- - -");
            Same("Dock: stays while the pointer is on it, goes soon after", new[] { dockUp("e400 d9000 o100 d100 o500") }, "up up up up -");
            var tapped = new DockEdge(); for (long ms = 0; ms <= 400; ms += 50) tapped.Feed(true, false, 1000 + ms);
            bool wasUp = tapped.Open; tapped.Close(); for (long ms = 0; ms <= 900; ms += 50) tapped.Feed(true, false, 2000 + ms); bool again = tapped.Open;
            tapped.Feed(false, false, 3000); for (long ms = 0; ms <= 400; ms += 50) tapped.Feed(true, false, 4000 + ms);
            True("Dock: after a tap it only comes back once the pointer has left the edge", wasUp && !again && tapped.Open);

            True("the Home button shows unless turned off", Reload("mode=Auto").NeedsButton && !SaveAndLoad(x => x.FloatButton = false).NeedsButton);
            True("and comes back when the Windows key does not lead home", SaveAndLoad(x => { x.FloatButton = false; x.WinKey = false; }).NeedsButton);

            var aw = new AppWatch(); bool early = aw.Take(1000); aw.Changed(1000); aw.Changed(2000);
            Same("new apps: read again shortly after the last change and once more", new[] { early, aw.Take(4500), aw.Take(5000), aw.Take(5500), aw.Take(17000), aw.Take(90000) }.Select(x => x ? "yes" : "no"), "no", "no", "yes", "no", "yes", "no");

            // Fingers land one by one, move by dx and dy, and lift one by one.
            Func<int, double, double, int, string> two = delegate(int n, double dx, double dy, int ms)
            {
                var g = new PageSwipe(); var said = new List<string>(); double sum = 0; long now = 1000;
                g.Began += () => said.Add("began"); g.Slid += v => sum += v; g.Released += v => said.Add((sum > 0 ? "right" : "left") + (Math.Abs(v) > 0.35 ? " fast" : " slow"));
                Func<int, double, List<System.Windows.Point>> at = (count, p) => Enumerable.Range(0, count).Select(i => new System.Windows.Point(0.4 + i * 0.15 + dx * p, 0.3 + dy * p)).ToList();
                for (int c = 1; c < n; c++) g.Feed(at(c, 0), now += 8);
                for (int i = 0; i <= ms / 8; i++) g.Feed(at(n, i / (ms / 8.0)), now += 8);
                for (int c = n - 1; c >= 0; c--) g.Feed(at(c, 1), now += 8);
                return string.Join(" ", said) + (g.Idle ? "" : " not idle");
            };
            Same("pages: two fingers sideways", new[] { two(2, -0.3, 0.02, 200), two(2, 0.2, 0, 2000) }, "began left fast", "began right slow");
            var late = new PageSwipe(); double lateSpeed = -1; late.Began += delegate { }; late.Slid += delegate { }; late.Released += v => lateSpeed = v;
            for (int i = 0; i < 12; i++) late.Feed(Enumerable.Range(0, i < 8 ? 2 : 3).Select(n => new System.Windows.Point(0.3 + n * 0.1 + i * 0.01, 0.3)).ToList(), 1000 + i * 8);
            Same("pages: a third finger that lands late turns no page", new[] { lateSpeed.ToString() }, "0");
            Same("pages: one finger, three fingers, up and down, and a rest do nothing", new[] { two(1, 0.4, 0, 200), two(3, 0.4, 0, 200), two(2, 0.02, 0.3, 200), two(2, 0.005, 0, 400) }, "", "", "", "");

            // A finger from (x, y) by dx and dy in "ms", on a screen of 3 by 2.
            Func<double, double, double, double, int, string> edgeSwipe = delegate(double x, double y, double dx, double dy, int ms)
            {
                var es = new EdgeSwipe(); var said = new List<string>(); double sum = 0; long now = 1000;
                es.Began += () => said.Add("began"); es.WentFar += () => said.Add("far"); es.SideBegan += () => said.Add("side");
                es.Slid += v => sum += v; es.SideEnded += v => said.Add((sum < 0 ? "left" : "right") + (Math.Abs(v) > 0.35 ? " fast" : " slow")); es.Lifted += m => said.Add("lifted " + m);
                for (int i = 0; i <= ms / 8; i++) es.Feed(1, x + dx * i / (ms / 8), y + dy * i / (ms / 8), 1.5, now += 8);
                es.Feed(0, 0, 0, 1.5, now += 8);
                return string.Join(", ", said) + (es.Busy ? ", busy" : "");
            };
            Same("bottom edge: a short way up, far up", new[] { edgeSwipe(0.5, 0.999, 0, -0.08, 120), edgeSwipe(0.5, 0.999, 0.02, -0.5, 250) }, "began, lifted Short", "began, far, lifted Far");
            Same("bottom edge: along it", new[] { edgeSwipe(0.7, 0.999, -0.4, -0.05, 200), edgeSwipe(0.3, 0.999, 0.2, 0, 2000) }, "began, side, left fast, lifted Side", "began, side, right slow, lifted Side");
            // As a Surface reports a finger: in hundredths of a millimetre, not in pixels.
            var mid = TouchReader.Part(new System.Windows.Point(25324, 10058), 25977, 17318, false); var low = TouchReader.Part(new System.Windows.Point(1368, 1822), 2736, 1824, false); var over = TouchReader.Part(new System.Windows.Point(0, 0), 2736, 1824, true);
            Same("bottom edge: a finger half way up is not at the edge", new[] { edgeSwipe(mid.X, mid.Y, -0.4, 0, 200), edgeSwipe(low.X, low.Y, -0.4, 0, 200), edgeSwipe(over.X, over.Y, -0.4, 0, 200) }, "", "began, side, left fast, lifted Side", "began, side, left fast, lifted Side");
            Same("bottom edge: a tap, and a finger from elsewhere, do nothing", new[] { edgeSwipe(0.5, 0.999, 0, -0.005, 80), edgeSwipe(0.5, 0.9, 0, -0.5, 200) }, "began, lifted None", "");

            Func<double, double, double, double, string> pull = delegate(double x, double y, double dx, double dy)
            {
                var tp = new TopPull(); string began = ""; tp.Pulled += v => began += v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                for (int i = 0; i <= 20; i++) tp.Feed(1, x + dx * i / 20, y + dy * i / 20, 1.5);
                tp.Feed(0, 0, 0, 1.5); return began;
            };
            Same("top edge: down from it, straight or slanting", new[] { pull(0.45, 0, 0, 0.3), pull(0.98, 0, -0.17, 0.46) }, "0.45", "0.98");
            Same("top edge: along it, from below it, and a tap do nothing", new[] { pull(0.2, 0, 0.5, 0.06), pull(0.45, 0.05, 0, 0.3), pull(0.45, 0, 0, 0.01) }, "", "", "");

            // Recorded from a real finger on a Surface: time and height, the last number is when it was lifted. It never rests completely.
            Func<string, bool> heldBy = delegate(string path)
            {
                var rh = new HoldWatch(); var steps = path.Split(' '); int end = int.Parse(steps[steps.Length - 1]), at = 0; double y = 0; bool yes = false;
                for (int ms = 0; ms < end; ms += 10)
                {
                    while (at < steps.Length - 1 && int.Parse(steps[at].Split(':')[0]) <= ms) y = double.Parse(steps[at++].Split(':')[1], System.Globalization.CultureInfo.InvariantCulture);
                    rh.Feed(1, 0.5, y, 1000 + ms); yes |= rh.Held(1000 + ms);
                }
                return yes;
            };
            Same("swipe and hold: real ones count", new[] {
                heldBy("0:1.000 68:0.864 129:0.769 198:0.675 259:0.600 328:0.543 388:0.512 456:0.486 519:0.465 579:0.452 639:0.443 708:0.431 768:0.426 828:0.421 889:0.416 957:0.411 1017:0.409 1077:0.407 1139:0.406 1207:0.406 1268"),
                heldBy("0:1.000 68:0.891 129:0.843 199:0.794 259:0.755 328:0.703 388:0.672 448:0.641 509:0.608 578:0.572 638:0.541 698:0.510 767:0.482 827:0.464 887:0.449 947:0.439 1008:0.428 1077:0.420 1137:0.413 1198:0.408 1258:0.405 1327:0.402 1388:0.399 1448:0.395 1508:0.393 1568:0.392 1628:0.392 1698:0.394 1717"),
                heldBy("0:1.000 69:0.910 131:0.862 198:0.815 259:0.774 320:0.733 388:0.691 450:0.659 522:0.627 588:0.593 657:0.549 720:0.508 787:0.475 847:0.458 907:0.442 967:0.425 1027:0.408 1087:0.397 1147:0.385 1207:0.375 1268:0.363 1337:0.350 1397:0.341 1457:0.339 1519:0.341 1569"),
                heldBy("0:1.000 66:0.940 136:0.898 196:0.859 256:0.817 325:0.772 385:0.734 446:0.699 515:0.661 575:0.631 635:0.603 695:0.576 755:0.551 816:0.528 885:0.502 945:0.481 1005:0.465 1065:0.449 1125:0.435 1197:0.424 1266:0.417 1335:0.412 1398:0.410 1465:0.409 1525:0.408 1585:0.407 1646:0.407 1716:0.406 1779:0.406 1846:0.405 1914:0.405 1975:0.404 2035:0.404 2096:0.403 2165:0.403 2233:0.402 2294:0.401 2364:0.400 2424:0.400 2485:0.399 2554:0.399 2624:0.398 2685:0.398 2754:0.398 2824:0.398 2884:0.398 2903"),
                heldBy("0:1.000 68:0.909 129:0.864 189:0.815 258:0.758 320:0.710 388:0.661 448:0.616 517:0.563 577:0.519 638:0.485 707:0.451 767:0.428 827:0.410 887:0.398 947:0.391 1007:0.388 1067:0.386 1127:0.384 1187:0.383 1247:0.383 1318:0.382 1378:0.381 1439:0.380 1507:0.380 1567:0.379 1639:0.379 1707:0.378 1767:0.378 1827:0.378 1888:0.377 1959:0.377 2027:0.377 2087:0.377 2156:0.377 2216:0.377 2276:0.377 2337:0.377 2408"),
                heldBy("0:1.000 67:0.923 140:0.833 209:0.736 277:0.672 339:0.619 408:0.566 477:0.513 538:0.476 608:0.453 677:0.444 737:0.440 797:0.439 857:0.439 908"),
                heldBy("0:1.000 68:0.919 129:0.833 198:0.739 258:0.673 328:0.601 397:0.532 457:0.491 517:0.470 578:0.462 647:0.455 707:0.453 767:0.452 828:0.451 898:0.449 967:0.449 1027:0.448 1087:0.448 1147:0.450 1167")
            }.Select(x => x ? "held" : "no"), "held", "held", "held", "held", "held", "held", "held");
            Same("swipe and hold: real quick swipes do not", new[] {
                heldBy("0:0.660 69:0.600 140:0.514 209:0.441 269:0.392 329:0.353 389:0.322 458:0.310 469"),
                heldBy("0:0.586 60:0.484 122"),
                heldBy("0:0.417 60:0.481 121:0.627 190:0.694 250:0.701 311:0.702 382")
            }.Select(x => x ? "held" : "no"), "no", "no", "no");

            Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed.");
            return failed == 0 ? 0 : 1;
        }
    }
}
