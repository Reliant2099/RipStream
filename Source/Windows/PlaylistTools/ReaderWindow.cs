using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace Cutroom
{
    internal sealed class ReaderWindow
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new ReaderWindow(new ApiHttp()).View);
        }

        internal readonly Window View;
        readonly ApiHttp api;
        readonly TextBox link, client;
        readonly PasswordBox token;
        readonly CheckBox consent;
        readonly Button load, cancel, open, copy;
        readonly TextBlock result, status;
        CancellationTokenSource running;
        MusicPlaylistLink source;
        MusicPlaylist data;
        bool closed;

        internal ReaderWindow(ApiHttp api)
        {
            this.api = api;
            using (var xaml = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cutroom.ReaderWindow.xaml"))
                View = (Window)XamlReader.Load(xaml);
            link = (TextBox)View.FindName("Link");
            client = (TextBox)View.FindName("ClientId");
            token = (PasswordBox)View.FindName("AppleToken");
            consent = (CheckBox)View.FindName("Consent");
            load = (Button)View.FindName("Load");
            cancel = (Button)View.FindName("Cancel");
            open = (Button)View.FindName("OpenOriginal");
            copy = (Button)View.FindName("CopyTracks");
            status = (TextBlock)View.FindName("Status");
            result = (TextBlock)View.FindName("Result");
            link.TextChanged += delegate { Changed(); };
            consent.Checked += delegate { Refresh(); };
            consent.Unchecked += delegate { Refresh(); };
            client.TextChanged += delegate { Refresh(); };
            token.PasswordChanged += delegate { Refresh(); };
            load.Click += Read;
            cancel.Click += delegate { if (running != null) running.Cancel(); };
            open.Click += delegate {
                if (!open.IsEnabled) return;
                try { using (Process.Start(new ProcessStartInfo(source.Url) { UseShellExecute = true })) { } }
                catch (Exception) { status.Text = "Could not open the playlist in your browser."; }
            };
            copy.Click += delegate {
                if (!copy.IsEnabled) return;
                try
                {
                    Clipboard.SetText(data.Tsv);
                    status.Text = "Copied tab-separated titles, artists and available durations in seconds.";
                }
                catch (System.Runtime.InteropServices.COMException) { status.Text = "Clipboard busy. Try again."; }
            };
            View.Closed += delegate {
                closed = true;
                if (running != null) running.Cancel();
                data = null;
                token.Clear();
                client.Clear();
            };
            Changed();
        }

        void Changed()
        {
            if (running != null) running.Cancel();
            source = MusicPlaylist.ParseLink(link.Text);
            data = null;
            token.Clear();
            client.Clear();
            consent.IsChecked = false;
            result.Text = "";
            bool spotify = source != null && source.Provider == "Spotify";
            bool apple = source != null && source.Provider == "Apple Music";
            ((StackPanel)View.FindName("SpotifyPanel")).Visibility = spotify ? Visibility.Visible : Visibility.Collapsed;
            ((StackPanel)View.FindName("ApplePanel")).Visibility = apple ? Visibility.Visible : Visibility.Collapsed;
            status.Text = source == null ? "Paste a full link from open.spotify.com or music.apple.com." :
                apple && !source.Id.StartsWith("pl.", StringComparison.Ordinal) ? "Private Apple Music links require a text export." :
                "Ready for " + source.Provider + " setup. Loading only retrieves metadata.";
            open.Content = source == null ? "Open original" : "Open on " + source.Provider;
            Refresh();
        }

        void Refresh()
        {
            bool idle = running == null && !closed;
            link.IsEnabled = client.IsEnabled = token.IsEnabled = idle;
            consent.IsEnabled = open.IsEnabled = idle && source != null;
            cancel.IsEnabled = !idle && !closed;
            copy.IsEnabled = idle && data != null;
            load.IsEnabled = idle && consent.IsChecked == true && source != null && (source.Provider == "Spotify"
                ? !String.IsNullOrWhiteSpace(client.Text)
                : source.Provider == "Apple Music" && source.Id.StartsWith("pl.", StringComparison.Ordinal) && HasToken());
        }

        bool HasToken()
        {
            using (var value = token.SecurePassword) return value.Length > 0;
        }

        async void Read(object sender, RoutedEventArgs args)
        {
            if (!load.IsEnabled) return;
            running = new CancellationTokenSource();
            var cancelToken = running.Token;
            data = null;
            result.Text = "";
            Refresh();
            try
            {
                bool spotify = source.Provider == "Spotify";
                status.Text = spotify ? "Finish Spotify sign-in in your browser to load the playlist." : "Reading the Apple Music playlist…";
                var pending = spotify ? SpotifyReader.ReadAsync(source, client.Text.Trim(), api, cancelToken)
                    : AppleReader.ReadAsync(source, token.Password.Trim(), api, cancelToken);
                token.Clear();
                var playlist = await pending;
                cancelToken.ThrowIfCancellationRequested();
                data = playlist;
                result.Text = data.Name + " · " + data.Count + (data.Count == 1 ? " track" : " tracks");
                status.Text = "Loaded from " + source.Provider + ". Copy tracks to use the list.";
            }
            catch (OperationCanceledException) { status.Text = "Playlist request canceled or timed out."; }
            catch (FormatException ex) { status.Text = ex.Message; }
            catch (InvalidOperationException ex) { status.Text = ex.Message; }
            catch (Exception) { status.Text = "Could not load the playlist. Check your connection and provider setup."; }
            finally
            {
                token.Clear();
                running.Dispose();
                running = null;
                Refresh();
            }
        }
    }
}
