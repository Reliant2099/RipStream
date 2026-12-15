using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Exercise the built application's startup and local conversion controls with
// a synthetic clip and private preferences, avoiding native file dialogs.
internal static class ConversionView
{
    static Window main;
    static Exception failure;
    static int checks;

    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    static T Find<T>(string name) where T : FrameworkElement
    {
        var element = main.FindName(name) as T;
        if (element == null) throw new Exception("Missing " + name);
        return element;
    }

    static void ConvertLocalFile(string sample, string destination, string prefs)
    {
        byte[] original = File.ReadAllBytes(sample);
        Find<RadioButton>("FileMode").IsChecked = true;
        Find<TextBox>("Source").Text = sample;
        Check(Find<Button>("Browse").IsVisible && Find<Button>("Change").IsVisible &&
            !Find<Button>("WatchVideo").IsVisible, "Local media offers file and folder selection");
        foreach (string format in new[] { "MP4", "MP3" }) {
            Find<RadioButton>(format == "MP4" ? "Video" : "Audio").IsChecked = true;
            Find<CheckBox>("Trim").IsChecked = format == "MP4";
            if (format == "MP4") {
                Find<TextBox>("StartTime").Text = "0:01";
                Find<TextBox>("EndTime").Text = "0:04";
            }
            string pattern = "*." + format.ToLowerInvariant();
            Check(Find<TextBlock>("GoText").Text == "Convert to " + format &&
                Directory.GetFiles(destination, pattern).Length == 0, format + " conversion waits for an explicit click");
            Guard.Click(main, "Go");
            var start = Stopwatch.StartNew();
            while (!Find<StackPanel>("Form").IsEnabled && start.Elapsed < TimeSpan.FromSeconds(40)) {
                Guard.Idle();
                Thread.Sleep(20);
            }
            string status = Find<TextBlock>("Status").Text;
            string[] files = Directory.GetFiles(destination, pattern);
            Check(files.Length == 1 && new FileInfo(files[0]).Length > 1024 && status.StartsWith("Saved") &&
                Find<TextBlock>("RevealText").Text == "Show file", "Converted and saved " + format + ". " + status);
        }
        Check(Find<TextBox>("Source").Text == sample && File.ReadAllBytes(sample).SequenceEqual(original),
            "Conversions preserve the local file and its path");
        Find<RadioButton>("LinkMode").IsChecked = true;
        Check(Find<TextBlock>("Destination").Text == destination && File.ReadAllLines(prefs)[0] == destination,
            "Switching back to links preserves the destination and preferences");
    }

    [STAThread] static int Main(string[] args)
    {
        string stateFolder = Path.Combine(Path.GetTempPath(), "RipStream-convert-" + Guid.NewGuid().ToString("N"));
        try {
            var app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            string destination = Path.Combine(Path.GetFullPath(args[1]), Guid.NewGuid().ToString("N").Substring(0, 8));
            string sample = Path.GetFullPath(args[2]);
            Directory.CreateDirectory(destination);
            Directory.CreateDirectory(stateFolder);
            string prefs = Path.Combine(stateFolder, "preferences.txt");
            File.WriteAllLines(prefs, new[] { destination, "0", "1", "1" });
            // Startup reads this fresh synthetic index instead of contacting GitHub.
            File.WriteAllText(Path.Combine(stateFolder, "updates-v2.json"), "{\"schema\":1,\"windows\":null}");
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
                    if (main != null) return;
                    main = (Window)sender;
                    Guard.Offscreen(main);
                    main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                        try { ConvertLocalFile(sample, destination, prefs); }
                        catch (Exception ex) { failure = ex; }
                        finally { main.Close(); }
                    }));
                }));
            var launch = app.GetType("Cutroom.Program", true).GetMethod("RunWindow", BindingFlags.Static | BindingFlags.NonPublic);
            launch.Invoke(null, new object[] { null, prefs, Path.Combine(Path.GetDirectoryName(app.Location), "tools") });
            if (failure != null) throw failure;
            if (checks == 0) throw new Exception("Missing WPF startup");
            Console.WriteLine("Local conversion UI checks passed " + checks);
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally {
            if (Directory.Exists(stateFolder)) {
                try {
                    foreach (string file in new[] { "preferences.txt", "updates-v2.json" })
                        File.Delete(Path.Combine(stateFolder, file));
                    Directory.Delete(stateFolder, false);
                } catch (IOException) { Console.Error.WriteLine("Temporary test state remains in " + stateFolder); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("Temporary test state remains in " + stateFolder); }
            }
        }
    }
}
