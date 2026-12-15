using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Microsoft.Win32;

namespace Cutroom
{
    // Separate process, with no command-line input, deep links, export or downloader access.
    internal sealed class MatchesWindow
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.Run(new MatchesWindow(new ApiHttp()).View);
        }

        internal readonly Window View;
        readonly ApiHttp api;
        readonly ListBox songs, videos;
        readonly ComboBox lists;
        readonly PasswordBox key;
        CancellationTokenSource running;
        MatchQueue queue;
        MatchRow Song { get { return songs.SelectedItem as MatchRow; } }
        bool Lyrics { get { return Get<CheckBox>("Lyrics").IsChecked == true; } }

        T Get<T>(string name) where T : FrameworkElement { return (T)View.FindName(name); }
        Button Button(string name) { return Get<Button>(name); }
        void Say(string text) { Get<TextBlock>("Status").Text = text; }

        internal MatchesWindow(ApiHttp api)
        {
            this.api = api;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cutroom.MatchesWindow.xaml"))
                View = (Window)XamlReader.Load(stream);
            songs = Get<ListBox>("Songs");
            videos = Get<ListBox>("Videos");
            lists = Get<ComboBox>("Lists");
            key = Get<PasswordBox>("Key");
            Bind("Terms", delegate { Browse("https://www.youtube.com/t/terms"); });
            Bind("Google", delegate { Browse("https://policies.google.com/privacy"); });
            Bind("Settings", delegate { Browse("https://security.google.com/settings/security/permissions"); });
            Bind("Privacy", delegate { Privacy(true); });
            Bind("Agree", delegate {
                Privacy(false);
                Button("Agree").Content = "Back to review";
            });
            Bind("OpenFile", delegate {
                var pick = new OpenFileDialog { Title = "Choose playlist metadata", Filter = "Playlists|*.json;*.tsv;*.txt" };
                if (pick.ShowDialog(View) == true) Import(MusicPlaylist.ReadFile(pick.FileName));
            });
            Bind("Paste", delegate {
                string text = Clipboard.GetText();
                if (MusicPlaylist.ParseLink(text) != null)
                    throw new FormatException("Paste the song rows from your own playlist. A link alone needs provider access.");
                Import(MusicPlaylist.Parse(text));
            });
            lists.SelectionChanged += delegate {
                var list = lists.SelectedItem as MusicPlaylist;
                if (list == null) return;
                queue = list.Error == null ? new MatchQueue(list) : null;
                songs.ItemsSource = queue == null ? null : queue.Rows;
                songs.SelectedIndex = queue == null ? -1 : 0;
                Get<CheckBox>("Lyrics").IsChecked = false;
                Say(list.Error ?? "Ready. Open a browser search for one song or find matches in batches.");
                Update();
            };
            songs.SelectionChanged += delegate { ShowHits(); };
            videos.SelectionChanged += delegate { Actions(); };
            key.PasswordChanged += delegate { Actions(); };
            Button("Search").Click += Search;
            Bind("Stop", delegate { if (running != null) running.Cancel(); });
            Bind("Browser", delegate {
                Browse(PlaylistReview.SearchUrl(new ReviewTrack { Title = Song.Title, Artist = Song.Artist }, Lyrics));
            });
            Bind("Watch", delegate { Browse(((VideoHit)videos.SelectedItem).WatchUrl); });
            Bind("Accept", delegate { Decide((VideoHit)videos.SelectedItem); });
            Bind("Skip", delegate { Decide(null); });
            Bind("Reset", delegate {
                Song.Choice = null;
                Song.Skipped = false;
                Song.Hits = null;
                Update();
                Say("Ready for a new search. Other tracks are unchanged.");
            });
            View.Closed += delegate {
                if (running != null) running.Cancel();
                key.Clear();
            };
            Privacy(true);
            Update();
        }

        void Privacy(bool show)
        {
            var panel = Get<Border>("Policy");
            panel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            foreach (UIElement child in ((Grid)panel.Parent).Children)
                if (child != panel && Grid.GetRow(child) > 0) child.IsEnabled = !show;
            if (show) Button("Agree").Focus();
            else Button("OpenFile").Focus();
        }

        void Bind(string name, Action action)
        {
            var control = Button(name);
            control.Click += delegate {
                if (!control.IsEnabled) return;
                try { action(); }
                catch (FormatException ex) { Say(ex.Message); }
                catch (IOException) { Say("Couldn’t open that file. Check the file and try again."); }
                catch (Exception) { Say("Couldn’t complete that action. Check your selection and try again."); }
            };
        }

        static void Browse(string url)
        {
            using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
        }

        internal void Import(List<MusicPlaylist> playlists)
        {
            lists.ItemsSource = playlists;
            lists.Visibility = playlists.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            lists.SelectedIndex = 0;
        }

        void ShowHits()
        {
            var row = Song;
            videos.ItemsSource = row == null ? null : row.Hits;
            videos.SelectedItem = row == null ? null : row.Choice;
            Get<TextBlock>("Hint").Text = row == null ? "Open or paste your song list to begin." :
                row.Hits == null ? "Select Search YouTube to open this song in your browser. No developer account is needed." :
                row.Hits.Count == 0 ? "No results. Try a browser search or reset this track." : "";
            Actions();
        }

        void Actions()
        {
            var row = Song;
            bool idle = running == null;
            Button("Watch").IsEnabled = videos.SelectedItem != null;
            Button("Browser").IsEnabled = row != null;
            Button("Accept").IsEnabled = idle && videos.SelectedItem != null;
            Button("Skip").IsEnabled = idle && row != null && !row.Skipped;
            Button("Reset").IsEnabled = idle && row != null && (row.Hits != null || row.Skipped);
            using (var password = key.SecurePassword)
                Button("Search").IsEnabled = idle && queue != null && queue.Remaining > 0 && password.Length > 0;
        }

        void Update()
        {
            bool idle = running == null;
            key.IsEnabled = lists.IsEnabled = Get<CheckBox>("Lyrics").IsEnabled = idle;
            Button("OpenFile").IsEnabled = Button("Paste").IsEnabled = idle;
            Button("Stop").Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
            Button("Search").Content = !idle ? "Searching…" : queue == null || queue.Remaining == 0 ?
                "Find matches" : "Find matches (" + Math.Min(queue.Remaining, MatchQueue.BatchSize) + ")";
            Get<TextBlock>("Summary").Text = queue == null ? "Your tracks" :
                queue.Rows.Count + " tracks   ·   " + queue.Rows.Count(r => r.Choice != null) + " accepted   ·   " +
                queue.Rows.Count(r => r.Skipped) + " skipped";
            int index = songs.SelectedIndex;
            songs.Items.Refresh();
            songs.SelectedIndex = index;
            ShowHits();
        }

        void Decide(VideoHit hit)
        {
            var item = Song;
            item.Skipped = hit == null;
            item.Choice = hit;
            Update();
            var pending = queue.Rows.Where(row => !row.Skipped && row.Choice == null);
            var next = pending.FirstOrDefault(row => row.Position > item.Position) ?? pending.FirstOrDefault();
            if (next != null) {
                songs.SelectedItem = next;
                songs.ScrollIntoView(next);
                Say(hit == null ? "Track skipped." : "Match accepted for this session.");
            } else Say("All tracks reviewed. Choose any track to revisit your decision.");
        }

        async void Search(object sender, RoutedEventArgs args)
        {
            if (!Button("Search").IsEnabled) return;
            running = new CancellationTokenSource();
            Update();
            Say("Looking up tracks on YouTube…");
            try
            {
                int count = await queue.SearchAsync(api, key.Password.Trim(), Lyrics, running.Token, Update);
                Say("Finished " + count + (count == 1 ? " search." : " searches.") + " Review in YouTube order. " +
                    (queue.Remaining == 0 ? "" : queue.Remaining + " tracks still pending search."));
            }
            catch (OperationCanceledException) { Say("Search canceled. Completed results are still available."); }
            catch (InvalidOperationException ex) { Say(ex.Message); }
            catch (Exception) { Say("YouTube search failed. Check your connection or try a browser search."); }
            finally
            {
                running.Dispose();
                running = null;
                Update();
            }
        }
    }
}
