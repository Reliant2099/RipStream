using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// Accept only the two synthetic URIs captured by windows-handoff.cjs. Use
// the real parser and WPF startup controls without invoking the shell, the
// updater or the user's settings and tools.
static class WindowsHandoff
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static int clicks;

    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Windows handoff failed: " + label);
    }

    static void Exercise(Assembly app, string raw, bool batch, string expected)
    {
        var parse = app.GetType("Cutroom.BrowserLink", true).GetMethod("Parse");
        var incoming = parse.Invoke(null, new object[] { new[] { raw } });
        Check(incoming != null, "parser rejected browser URI");
        Check((bool)incoming.GetType().GetField("Batch").GetValue(incoming) == batch, "mode");
        Check((string)incoming.GetType().GetField("Url").GetValue(incoming) == expected, "canonical URL");
        Check(parse.Invoke(null, new object[] { new[] { raw + "&preview=1" } }) == null, "extra action rejected");

        var type = app.GetType("Cutroom.Desk", true);
        var desk = Activator.CreateInstance(type, new object[] { Path.GetFullPath("prefs.txt"), Path.GetFullPath("tools") });
        var window = (Window)type.GetField("View").GetValue(desk);
        Guard.Offscreen(window);
        type.GetMethod("OpenLink", Private).Invoke(desk, new[] { incoming });
        window.Show();
        Guard.Idle();
        Check(Guard.OneWindow && clicks == 0, "no dialog, focus or automatic clicks");
        Check(((TextBox)window.FindName("Source")).Text == expected, "prefilled link");
        Check(((TextBlock)window.FindName("Destination")).Text == Path.GetFullPath("output"), "private output folder");
        Check(type.GetField("cancel", Private).GetValue(desk) == null, "no conversion");
        var panel = Guard.Panel();
        Check((panel != null) == batch, "correct view");
        if (batch) {
            var controller = type.GetField("batch", Private).GetValue(desk);
            Check(((TextBox)panel.FindName("BatchSource")).Text == expected, "playlist source");
            Check(((Button)panel.FindName("Scan")).IsEnabled && !((Button)panel.FindName("StartBatch")).IsEnabled
                && ((ListBox)panel.FindName("Rows")).Items.Count == 0, "waiting for preview");
            Check(controller.GetType().GetField("active", Private).GetValue(controller) == null &&
                controller.GetType().GetField("account", Private).GetValue(controller) == null, "no scan or sign-in");
        } else {
            Check(((TextBlock)window.FindName("Status")).Text.Contains("Link from browser")
                && ((Button)window.FindName("Go")).IsEnabled, "video awaits review");
        }
        window.Close();
        Check(Directory.GetFileSystemEntries("output").Length == 0, "no media or jobs created");
        Console.WriteLine("PASS Windows " + (batch ? "playlist" : "video") + " awaits review, extra action rejected");
    }

    [STAThread] static int Main(string[] args)
    {
        try {
            Check(args.Length == 2, "expected two captured URIs");
            var app = Assembly.LoadFrom(Path.GetFullPath("RipStream.exe"));
            Check(app.GetName().Version.ToString() == "1.6.3.0", "assembly version");
            Directory.CreateDirectory("tools");
            Directory.CreateDirectory("output");
            File.WriteAllLines("prefs.txt", new[] { Path.GetFullPath("output"), "1", "2", "3" });
            var context = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Guard.Start();
            EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent,
                new RoutedEventHandler(delegate { clicks++; }), true);
            Exercise(app, args[0], false, "https://www.youtube.com/watch?v=clip0000001");
            Exercise(app, args[1], true, "https://www.youtube.com/playlist?list=PL0123456789abcdef");
            context.Shutdown();
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
