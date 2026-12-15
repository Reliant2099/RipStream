using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

static class UpdateView
{
    [STAThread] static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Guard.Start();
        var assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var target = (System.Runtime.Versioning.TargetFrameworkAttribute)Attribute.GetCustomAttribute(
            assembly, typeof(System.Runtime.Versioning.TargetFrameworkAttribute));
        if (target == null || target.FrameworkName != ".NETFramework,Version=v4.8")
            throw new Exception("Release EXE must target .NET 4.8 for system TLS defaults");
        var root = Path.Combine(args[1], Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        object desk = Activator.CreateInstance(assembly.GetType("Cutroom.Desk"),
            new object[]{Path.Combine(root,"prefs.txt"),root});
        var view = (Window)desk.GetType().GetField("View").GetValue(desk);
        Guard.Offscreen(view);
        string opened = null;
        int count = 0;
        Func<Task<string>> feed = delegate {
            if (++count == 1) throw new IOException();
            if (count == 2) return Task.FromResult("{\"schema\":1,\"windows\":{\"version\":\"1.6.6\",\"build\":8,\"tag\":\"windows-2026.12.15-r4\"}}");
            if (count == 3) return Task.FromResult("{\"schema\":1}");
            return Task.FromResult("{\"schema\":1,\"windows\":{\"build\":9,\"version\":\"1.6.7\",\"tag\":\"windows-1.6.7\"}}");
        };
        Activator.CreateInstance(assembly.GetType("Cutroom.UpdateBar"), BindingFlags.NonPublic|BindingFlags.Instance,
            null,new object[]{view,Path.Combine(root,"updates.json"), feed, new Action<string>(url=>opened=url)},null);
        view.Show();
        var button = (Button)view.FindName("UpdateApp");
        Action<string> wait = text => {
            for (int i=0; i<300; i++) {
                Guard.Idle();
                if (button.IsEnabled && button.IsVisible && (string)button.Content == text && Guard.OneWindow) return;
                Thread.Sleep(10);
            }
            throw new Exception("Expected " + text + ", saw " + button.Content);
        };
        wait("Retry update check");
        if (opened != null) throw new Exception("Automatic browser launch");
        Guard.Click(view,"Releases");
        if (opened != "https://reliant2099.github.io/RipStream-Site/#windows") throw new Exception("Recovery page");
        opened = null;
        Guard.Click(view,"UpdateApp");
        wait("Up to date");
        if (((Button)view.FindName("Releases")).IsVisible) throw new Exception("Stale fallback");
        Guard.Click(view,"UpdateApp");
        wait("No Windows release");
        Guard.Click(view,"UpdateApp");
        wait("View update 1.6.7 ↗");
        if (opened != null) throw new Exception("Automatic navigation");
        Guard.Click(view,"UpdateApp");
        if (opened != "https://reliant2099.github.io/RipStream-Site/#windows" || count!=4)
            throw new Exception("Update did not open the exact release");
        view.Close();
        app.Shutdown();
        Console.WriteLine("PASS launch, retry, empty feed, update button and Windows download page routing");
    }
}
