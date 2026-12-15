using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Cutroom
{
    internal sealed class UpdateBar
    {
        readonly Button action, releases;
        readonly string cache;
        readonly Func<Task<string>> fetch;
        readonly Action<string> open;
        ReleaseCheck result;

        internal UpdateBar(Window view, string cache, Func<Task<string>> fetch, Action<string> open)
        {
            this.cache = cache;
            this.fetch = fetch;
            this.open = open;
            action = (Button)view.FindName("UpdateApp");
            releases = (Button)view.FindName("Releases");
            action.Click += delegate {
                if (result != null && result.Available) Visit(result.Page);
                else Check(true);
            };
            releases.Click += delegate { Visit(ReleaseCheck.Releases); };
            view.Loaded += delegate { Check(false); };
        }

        void Visit(string page)
        {
            try { open(page); }
            catch (Exception) {
                MessageBox.Show(Window.GetWindow(action), "Open this page in your browser:\n" + page, "RipStream updates");
            }
        }

        async void Check(bool manual)
        {
            if (!action.IsEnabled) return;
            action.IsEnabled = false;
            action.Content = "Checking…";
            action.ToolTip = "Checking for updates…";
            releases.Visibility = Visibility.Collapsed;
            var dispatcher = action.Dispatcher;
            var checkedRelease = await Task.Run(() => ReleaseCheck.Read(cache, manual, fetch)).ConfigureAwait(false);
            if (dispatcher.HasShutdownStarted) return;
            try { await dispatcher.InvokeAsync(() => Render(checkedRelease, manual)).Task.ConfigureAwait(false); }
            catch (TaskCanceledException) { /* The window closed before the UI callback ran. */ }
        }

        void Render(ReleaseCheck checkedRelease, bool manual)
        {
            if (!action.IsLoaded) return;
            result = checkedRelease;
            if (result == null)
            {
                action.Content = "Retry update check";
                action.ToolTip = "Couldn’t check for updates. Try again or view the Windows download page.";
                releases.Visibility = Visibility.Visible;
            }
            else if (result.Available)
            {
                action.Content = "View update " + result.Version + " ↗";
                action.Foreground = (System.Windows.Media.Brush)action.FindResource("Mint");
                action.ToolTip = "Open the Windows download page to get this update.";
            }
            else
            {
                action.Content = !manual ? "Check for updates" :
                    result.Number == 0 ? "No Windows release" : "Up to date";
                action.ToolTip = result.Number == 0 ? "No Windows download published. Click to check again." :
                    "RipStream " + typeof(UpdateBar).Assembly.GetName().Version.ToString(3) + " · Check GitHub again";
            }
            action.IsEnabled = true;
        }
    }
}
