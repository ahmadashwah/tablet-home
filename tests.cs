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

            Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed.");
            return failed == 0 ? 0 : 1;
        }
    }
}
