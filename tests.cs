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

            Console.WriteLine(failed == 0 ? "All checks passed." : failed + " checks failed.");
            return failed == 0 ? 0 : 1;
        }
    }
}
