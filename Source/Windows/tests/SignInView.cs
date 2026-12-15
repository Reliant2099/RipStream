using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Exercise the built dialog with synthetic profile names. Never click Open,
// discover real profiles, launch a browser or create a sign-in session.
static class SignInView
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static T Field<T>(object prompt, string name)
    {
        return (T)prompt.GetType().GetField(name, Private).GetValue(prompt);
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Sign-in dialog: " + message);
    }

    static void Capture(Window window, string path)
    {
        Guard.Idle();
        var body = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)Math.Ceiling(body.ActualWidth),
            (int)Math.Ceiling(body.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        var fill = new DrawingVisual();
        using (var dc = fill.RenderOpen()) dc.DrawRectangle(window.Background, null, new Rect(body.RenderSize));
        image.Render(fill);
        image.Render(body);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var file = File.Create(path)) png.Save(file);
    }

    static void CheckScope(object prompt, bool batch, string browser)
    {
        var consent = Field<TextBlock>(prompt, "consent");
        var scope = Field<TextBlock>(prompt, "scope");
        var text = consent.Text.ToLowerInvariant();
        Check(consent.IsVisible && (browser == "Separate"
            ? text.Contains("temporary") && !text.Contains("all sites")
            : text.Contains("cookies for all sites") && consent.Text.Contains(browser)),
            "explain access for " + browser);
        var limit = scope.Text.ToLowerInvariant();
        Check(scope.IsVisible && (batch ? limit.Contains("one preview") && limit.Contains("one download")
            : limit.Contains("one video")), "show the scope of this approval");
        if (batch) Check(Convert.ToString(scope.ToolTip).Contains("15 minutes"),
            "keep the selection timeout in the preview tooltip");
        Check(!Field<bool>(prompt, "accepted") && Field<object>(prompt, "session") == null,
            "selecting a browser or profile never authorizes access");
    }

    static void Exercise(Assembly app, Window owner, string folder, bool batch)
    {
        var link = app.GetType(batch ? "Cutroom.CollectionLink" : "Cutroom.SocialLink").GetMethod("Parse")
            .Invoke(null, new object[] { batch ? "https://www.youtube.com/playlist?list=PL0123456789abcdef"
                                             : "https://www.youtube.com/watch?v=clip0000001" });
        var type = app.GetType("Cutroom.SignInDialog");
        var prompt = Activator.CreateInstance(type, batch ? new object[] { owner, link } : new object[] { owner, link, "MP3" });
        var window = Field<Window>(prompt, "dialog");
        var proceed = Field<Button>(prompt, "proceed");
        Guard.Offscreen(window);
        window.Show();
        Guard.Idle();
        var choices = Field<Grid>(prompt, "browsers").Children;
        string prefix = Path.Combine(folder, batch ? "playlist-" : "video-");
        foreach (string browser in new[] { "Separate", "Chrome" })
        {
            RadioButton choice = null;
            foreach (RadioButton button in choices)
                if (button.Tag.ToString() == browser) choice = button;
            Check(choice != null && choice.IsVisible, "missing " + browser);
            Check(!String.IsNullOrWhiteSpace(Convert.ToString(choice.ToolTip)), "missing help for " + browser);
            choice.IsChecked = true;
            Guard.Idle();
            CheckScope(prompt, batch, browser);
            Check((string)proceed.Content == "Open " + (browser == "Separate" ? "Firefox" : browser),
                "opening the chosen browser is a separate step");
            Capture(window, prefix + browser + ".png");
        }

        // QueueView covers the chooser. Supply a synthetic result to render the confirmation.
        var fixture = Activator.CreateInstance(app.GetType("Cutroom.BrowserProfile"), Private, null,
            new object[] { Field<object>(prompt, "browser"), Path.Combine(folder, "Profile 7") }, null);
        type.GetField("choice", Private).SetValue(prompt, fixture);
        type.GetMethod("ConfirmTab", Private).Invoke(prompt, null);
        Capture(window, prefix + "confirm.png");
        CheckScope(prompt, batch, "Chrome");
        Check(Field<TextBlock>(prompt, "note").Text.Contains("Profile 7"), "identify the selected profile");
        Check(proceed.IsVisible && proceed.IsEnabled && (string)proceed.Content ==
            (batch ? "Preview with account" : "Download MP3"), "name the action before approval");
        Field<Button>(prompt, "cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Guard.Offscreen(owner);
        Guard.Idle();
        Check(Guard.OneWindow && !Field<bool>(prompt, "accepted"), "cancel without granting access");
    }

    [STAThread] static int Main(string[] args)
    {
        try {
            var context = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Guard.Start();
            var app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Directory.CreateDirectory(args[1]);
            Window owner;
            using (var xaml = app.GetManifestResourceStream("Cutroom.Main.xaml"))
                owner = (Window)XamlReader.Load(xaml);
            Guard.Offscreen(owner);
            owner.Show();
            Guard.Idle();
            Exercise(app, owner, args[1], false);
            Exercise(app, owner, args[1], true);
            owner.Close();
            context.Shutdown();
            Console.WriteLine("PASS sign-in disclosures and confirmation for video and playlist");
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
