using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Cutroom
{
    // Loaded only on an explicit Watch Now click. No converter, login profile or export access.
    public static class WatchPlayer
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetCurrentPackageFullName(ref uint length, StringBuilder buffer);

        internal static string PackageReferrer(string fullName)
        {
            if (String.IsNullOrEmpty(fullName)) return null;
            string[] parts = fullName.Split('_');
            if (parts.Length != 5 || Uri.CheckHostName(parts[0]) != UriHostNameType.Dns) return null;
            return "https://" + parts[0].ToLowerInvariant() + "/";
        }

        internal static string RegisteredReferrer()
        {
            // The Win32 assembly name alone is not a registered Windows package identity.
            uint length = 0;
            if (GetCurrentPackageFullName(ref length, null) != 122 || length > 256) return null;
            var name = new StringBuilder((int)length);
            return GetCurrentPackageFullName(ref length, name) == 0 ? PackageReferrer(name.ToString()) : null;
        }

        internal static string PlayerAddress(string watch, string referrer)
        {
            if (String.IsNullOrEmpty(watch) || MediaNames.YouTube(watch) != watch)
                throw new ArgumentException("Expected a canonical YouTube watch URL.");
            return referrer == null ? watch : "https://www.youtube.com/embed/" + watch.Substring(watch.Length - 11);
        }

        internal static WebView2 CreateBrowser(string folder)
        {
            return new WebView2 {
                CreationProperties = new CoreWebView2CreationProperties {
                    IsInPrivateModeEnabled = true, UserDataFolder = folder
                },
                AllowExternalDrop = false
            };
        }

        public static void Show(Window owner, string watch)
        {
            string referrer = RegisteredReferrer();
            string address = PlayerAddress(watch, referrer);
            var window = new Window {
                Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Title = "Watch now · RipStream", Width = Math.Min(1000, SystemParameters.WorkArea.Width),
                Height = Math.Min(690, SystemParameters.WorkArea.Height), MinWidth = 540, MinHeight = 400,
                Background = new SolidColorBrush(Color.FromRgb(20, 23, 28)), Foreground = Brushes.White
            };
            var layout = new DockPanel();
            var bar = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
            var open = new Button { Content = "Open on YouTube", Padding = new Thickness(12, 7, 12, 7) };
            var style = owner.TryFindResource(typeof(Button)) as Style;
            if (style != null) open.Style = style;
            var status = new TextBlock { Text = "Opening YouTube…", VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(open, Dock.Right);
            bar.Children.Add(open);
            bar.Children.Add(status);
            DockPanel.SetDock(bar, Dock.Top);
            layout.Children.Add(bar);
            window.Content = layout;
            open.Click += delegate {
                try {
                    Process.Start(new ProcessStartInfo(watch) { UseShellExecute = true });
                    window.Close();
                } catch (Exception) { status.Text = "Couldn’t open your browser. " + watch; }
            };
            var browser = CreateBrowser(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Cutroom", "WatchPlayer"));
            layout.Children.Add(browser);
            bool closed = false;
            window.Closed += delegate { closed = true; browser.Dispose(); };
            window.ContentRendered += async delegate {
                try {
                    await browser.EnsureCoreWebView2Async();
                    if (closed) return;
                    var web = browser.CoreWebView2;
                    if (!web.Profile.IsInPrivateModeEnabled) {
                        status.Text = "Private playback is unavailable. Try Open on YouTube.";
                        return;
                    }
                    web.Settings.IsPasswordAutosaveEnabled = false;
                    web.Settings.IsGeneralAutofillEnabled = false;
                    web.Settings.AreHostObjectsAllowed = false;
                    web.Settings.IsWebMessageEnabled = false;
                    web.Settings.AreDefaultContextMenusEnabled = false;
                    web.Settings.AreDevToolsEnabled = false;
                    web.Settings.IsSwipeNavigationEnabled = false;
                    web.DownloadStarting += (sender, args) => args.Cancel = true;
                    web.PermissionRequested += (sender, args) => args.State = CoreWebView2PermissionState.Deny;
                    web.NewWindowRequested += (sender, args) => {
                        args.Handled = true;
                        status.Text = "Open on YouTube to follow links or sign in.";
                    };
                    web.NavigationStarting += (sender, args) => {
                        if (args.Uri == address) return;
                        args.Cancel = true;
                        status.Text = "Use Open on YouTube to continue in your browser.";
                    };
                    web.NavigationCompleted += (sender, args) => {
                        if (!args.IsSuccess) status.Text = "Playback unavailable here. Try Open on YouTube.";
                        else status.Text = referrer == null ? "YouTube · Private browsing" : "YouTube player · If embedding is disabled, open on YouTube.";
                    };
                    if (referrer == null) web.Navigate(address);
                    else {
                        var request = web.Environment.CreateWebResourceRequest(address, "GET", null, "");
                        request.Headers.SetHeader("Referer", referrer);
                        web.NavigateWithWebResourceRequest(request);
                    }
                } catch (Exception) {
                    if (!closed) status.Text = "The WebView2 player is unavailable. Try Open on YouTube.";
                }
            };
            window.ShowDialog();
        }
    }
}
