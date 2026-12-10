using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;

// Run in an isolated directory containing the release assets. No game or input calls.
internal static class ChestRegressionTests
{
    const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Assembly app;
    static int checks;

    static object Pixels(Bitmap frame) {
        return Activator.CreateInstance(app.GetType("Pixels"), Members, null, new object[] {frame}, null);
    }
    static object Find(Bitmap frame, CancellationToken token) {
        var method = app.GetType("ChestLocator").GetMethod("Find", Members, null,
            new[] {app.GetType("Pixels"), typeof(CancellationToken)}, null);
        return method.Invoke(null, new object[] {Pixels(frame), token});
    }
    static void Check(bool passed, string name) {
        if (!passed) throw new Exception(name);
        checks++;
    }
    static object Expect(Bitmap frame, string kind, Rectangle bounds) {
        var target = Find(frame, CancellationToken.None);
        Check(target != null, "Missed " + kind);
        Check((string)target.GetType().GetField("Kind", Members).GetValue(target) == kind, "Wrong kind");
        Check((Rectangle)target.GetType().GetField("Bounds", Members).GetValue(target) == bounds, "Wrong button bounds");
        return target;
    }
    static void Main(string[] args) {
        app = Assembly.LoadFrom(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender,ResolveEventArgs e) { return new AssemblyName(e.Name).Name == app.GetName().Name ? app : null; };
        string assets = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");
        using (var frame = new Bitmap(Path.Combine(args[1], "blue-missed-1805.png")))
        using (var icon = new Bitmap(Path.Combine(assets, "blue_chest.png"))) {
            Rectangle button = new Rectangle(750, 726, 56, 38);
            var target = Expect(frame, "蓝箱", button);
            using (var g = Graphics.FromImage(frame)) {
                g.FillRectangle(Brushes.Black, 50, 680, 68, 46);
                g.DrawImageUnscaled(icon, 62, 684);
                g.FillRectangle(Brushes.Black, 280, 726, 68, 46);
                g.DrawImageUnscaled(icon, 292, 730);
            }
            Expect(frame, "蓝箱", button);
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black, button);
            Check(Find(frame, CancellationToken.None) == null, "Unframed icons must be ignored");
            Check(!(bool)target.GetType().GetMethod("Matches", Members).Invoke(target, new[] {Pixels(frame)}), "Removed chest passed the click guard");
            using (var cancel = new CancellationTokenSource()) {
                cancel.Cancel();
                try { Find(frame, cancel.Token); throw new Exception("Did not cancel"); }
                catch (TargetInvocationException e) { Check(e.InnerException is OperationCanceledException, "Wrong cancellation result"); }
            }
        }
        using (var frame = new Bitmap(Path.Combine(args[1], "open-blue-and-brown.png"))) {
            Expect(frame, "蓝箱", new Rectangle(718, 726, 56, 38));
            using (var g = Graphics.FromImage(frame)) g.FillRectangle(Brushes.Black,710,720,68,50);
            Expect(frame, "棕箱", new Rectangle(782, 726, 56, 38));
        }
        // The wide lid occludes the upper right edge. Both a same-row decoy
        // and the game's alternate valid rim appear on this simulated frame.
        using (var frame = new Bitmap(260, 100))
        using (var icon = new Bitmap(Path.Combine(assets, "plague_boss_chest_open.png"))) {
            var button = new Rectangle(150, 40, 56, 38);
            using (var g = Graphics.FromImage(frame)) {
                g.Clear(Color.Black);
                g.FillRectangle(Brushes.White, button);
                g.DrawImageUnscaled(icon, 30, 46);
                g.DrawImageUnscaled(icon, button.X + 15, button.Y + 6);
            }
            frame.SetPixel(button.X+52, button.Y+8, Color.Black);
            frame.SetPixel(button.X+52, button.Y+17, Color.Black);
            Expect(frame, "瘟疫首领箱", button);

            var templateType = app.GetType("Template");
            var template = Activator.CreateInstance(templateType, Members, null,
                new object[] {"plague_boss_chest_open"}, null);
            var ordinary = templateType.GetMethod("Find", Members, null, new[] {app.GetType("Pixels")}, null);
            Check((Point)ordinary.Invoke(template, new[] {Pixels(frame)}) == new Point(30,46),
                "Ordinary template searches must still accept the first matching icon");
        }
        Console.WriteLine("PASS " + checks + " chest checks");
    }
}
