using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace Cutroom
{
    internal sealed class PlaylistReviewDialog
    {
        public readonly Window View;
        public ReviewExport[] Exports { get; private set; }

        readonly PlaylistReviewStore store;
        readonly ListBox tracks, candidates;
        List<int> ranked = new List<int>();
        bool refreshing;
        int editingIndex;
        MusicBrainzVideos videos = new MusicBrainzVideos();
        CancellationTokenSource lookup;
        MusicPlaylistLink importSource;

        // Both lists share a two-line template. List indices map back to the
        // stored playlist order and the original (unranked) candidate indices.
        sealed class Row
        {
            public string Heading { get; set; }
            public string Detail { get; set; }
            public string State { get; set; }
            public string Note { get; set; }
            public override string ToString() { return Heading + ", " + Detail + ", " + State; }
        }

        public PlaylistReviewDialog(Window owner, string stateFolder, MusicPlaylistLink initial = null)
        {
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cutroom.PlaylistReviewDialog.xaml"))
                View = (Window)XamlReader.Load(source);
            View.Owner = owner;
            View.DataContext = this;
            var buttonStyle = owner.TryFindResource(typeof(Button)) as Style;
            if (buttonStyle != null) View.Resources.Add(typeof(Button), buttonStyle);
            var scrollStyle = owner.TryFindResource(typeof(ScrollBar)) as Style;
            if (scrollStyle != null)
                foreach (string name in new[] { "ReviewTracks", "ReviewCandidates", "SavedPlaylists", "ImportedPlaylists" })
                    Find<ListBox>(name).Resources.Add(typeof(ScrollBar), scrollStyle);
            View.Width = Math.Min(View.Width, SystemParameters.WorkArea.Width);
            View.Height = Math.Min(View.Height, SystemParameters.WorkArea.Height);
            tracks = Find<ListBox>("ReviewTracks");
            candidates = Find<ListBox>("ReviewCandidates");
            // Keep an over-limit paste detectable by the importer instead of
            // silently saving a valid-looking prefix of the requested tracks.
            Text("TrackListText").MaxLength = PlaylistReview.MaxImportCharacters + 1;
            Exports = new ReviewExport[0];
            store = new PlaylistReviewStore(stateFolder);
            try {
                WireControls();
                ResumePlaylist();
                if (initial != null) ShowMusic(initial);
                View.Closed += delegate {
                    if (lookup != null) lookup.Cancel();
                    store.Dispose();
                };
            } catch {
                store.Dispose();
                throw;
            }
        }

        T Find<T>(string name) where T : FrameworkElement { return (T)View.FindName(name); }
        Button Button(string name) { return Find<Button>(name); }
        TextBox Text(string name) { return Find<TextBox>(name); }
        TextBlock Label(string name) { return Find<TextBlock>(name); }
        ReviewTrack SelectedTrack { get { return tracks.SelectedIndex >= 0 ? store.Tracks[tracks.SelectedIndex] : null; } }
        int SelectedCandidate { get { return candidates.SelectedIndex >= 0 ? ranked[candidates.SelectedIndex] : -1; } }
        bool PreferLyrics { get { return Find<CheckBox>("PreferLyrics").IsChecked == true; } }

        void Bind(string name, Action action)
        {
            Button(name).Click += delegate {
                try { action(); }
                catch (Exception ex) { Say(ex.Message, true); }
            };
        }

        void WireControls()
        {
            tracks.SelectionChanged += delegate {
                if (!refreshing) { RefreshCandidates(-1); Say(""); }
            };
            candidates.SelectionChanged += delegate { if (!refreshing) { UpdateActions(); Say(""); } };
            var saved = Find<ListBox>("SavedPlaylists");
            Bind("Playlists", delegate {
                Page("PlaylistsPage");
                saved.ItemsSource = store.Names.ToList();
                saved.SelectedIndex = store.Active;
                saved.ScrollIntoView(saved.SelectedItem);
            });
            Bind("OpenSaved", delegate {
                store.OpenPlaylist(saved.SelectedIndex);
                ResumePlaylist();
            });
            Bind("CreatePlaylist", delegate {
                store.NewPlaylist(Text("PlaylistName").Text);
                Text("PlaylistName").Clear();
                ResumePlaylist();
            });
            Bind("CancelSaved", delegate { Page("ReviewPage"); });
            Bind("ImportFile", PickMetadata);
            Bind("MusicServices", delegate { ShowMusic(null); });
            Bind("MusicBack", delegate { Page("ReviewPage"); });
            Bind("MusicFile", PickMetadata);
            Bind("MusicPaste", delegate {
                Page("PastePage", MusicPlaylist.ParseLink(Text("MusicLink").Text));
                Text("TrackListText").Focus();
            });
            Bind("ResumeLocalCopy", delegate {
                var link = MusicPlaylist.ParseLink(Text("MusicLink").Text);
                if (link == null) return;
                store.OpenPlaylist(store.LatestCopy(link.Provider, link.Id));
                ResumePlaylist();
                Say("Import again to see changes from " + link.Provider + ".");
            });
            Text("MusicLink").TextChanged += delegate { UpdateMusicLink(); };
            Bind("OpenMusicPlaylist", delegate {
                var link = MusicPlaylist.ParseLink(Text("MusicLink").Text);
                if (link != null) OpenPage(link.Url);
            });
            var choices = Find<ListBox>("ImportedPlaylists");
            choices.SelectionChanged += delegate {
                var choice = choices.SelectedItem as MusicPlaylist;
                Button("AddPlaylist").IsEnabled = choice != null && choice.Error == null;
                Say(choice == null ? "" : choice.Error ?? "", true);
            };
            Bind("AddPlaylist", delegate { Append((MusicPlaylist)choices.SelectedItem, importSource); });
            Bind("CancelPlaylist", delegate { Page("ReviewPage"); });
            Bind("PasteList", delegate { Page("PastePage"); Text("TrackListText").Focus(); });
            Bind("ImportText", delegate {
                string text = Text("TrackListText").Text;
                if (text.Length > PlaylistReview.MaxImportCharacters)
                    throw new FormatException("Paste a shorter list or choose an export file.");
                var link = MusicPlaylist.ParseLink(text);
                if (link != null) ShowMusic(link);
                else ChoosePlaylist(MusicPlaylist.Parse(text), importSource);
            });
            Bind("CancelPaste", delegate { Page("ReviewPage"); });
            Bind("NewCandidate", delegate { Edit(-1); });
            Bind("EditCandidate", delegate { Edit(SelectedCandidate); });
            Bind("CancelEdit", delegate { Page("ReviewPage"); });
            Bind("SaveCandidate", SaveCandidate);
            Bind("AcceptCandidate", delegate {
                int row = tracks.SelectedIndex, candidate = SelectedCandidate;
                store.Accept(row, candidate);
                Refresh(row, candidate);
                Say("");
            });
            Bind("SkipTrack", delegate {
                int row = tracks.SelectedIndex;
                store.Skip(row);
                Refresh(row);
                Say("Track skipped.");
            });
            Bind("WatchCandidate", delegate {
                string url = PlaylistReview.CanonicalWatchUrl(SelectedTrack.Candidates[SelectedCandidate].WatchUrl);
                WatchNow.Show(View, url);
            });
            Bind("OpenCandidate", delegate {
                OpenPage(PlaylistReview.CanonicalWatchUrl(SelectedTrack.Candidates[SelectedCandidate].WatchUrl));
            });
            Bind("SearchYouTube", delegate { OpenPage(PlaylistReview.SearchUrl(SelectedTrack, PreferLyrics)); });
            Bind("FindVideos", ShowLookup);
            Button("LookupBatch").Click += async delegate { await FindVideosAsync(false); };
            Button("LookupOne").Click += async delegate { await FindVideosAsync(true); };
            Bind("LookupBack", delegate {
                if (lookup != null) lookup.Cancel();
                else Page("ReviewPage");
            });
            Find<CheckBox>("PreferLyrics").Click += delegate { RefreshCandidates(-1); };
            Bind("LocalExport", PickLocalFile);
            Bind("PrepareExports", PrepareExports);
            View.PreviewKeyDown += delegate(object sender, KeyEventArgs args) {
                if (args.Key != Key.Escape) return;
                if (lookup != null) lookup.Cancel();
                else if (Find<Grid>("ReviewPage").Visibility == Visibility.Visible) View.Close();
                else Page("ReviewPage");
                args.Handled = true;
            };
        }

        void Page(string name, MusicPlaylistLink source = null)
        {
            // A link applies only to the current paste or archive choice. Back, Escape
            // and any new action discard the association, including after a failed import.
            if (importSource != null && name != "ChoosePage") Text("TrackListText").Clear();
            importSource = source;
            if (name == "PastePage") {
                if (source != null) Text("TrackListText").Clear();
                Label("PasteHeading").Text = source == null ? "Paste track list" : "Paste tracks from " + source.Provider;
                Button("ImportText").Content = source == null ? "Add tracks" : "Start review";
            }
            foreach (string page in new[] { "ReviewPage", "PastePage", "EditorPage", "MusicPage", "ChoosePage", "PlaylistsPage", "VideoPage" })
                Find<FrameworkElement>(page).Visibility = page == name ? Visibility.Visible : Visibility.Collapsed;
            Button("Playlists").Visibility = name == "ReviewPage" ? Visibility.Visible : Visibility.Collapsed;
            if (name != "ChoosePage") Find<ListBox>("ImportedPlaylists").ItemsSource = null;
            Say("");
            if (name == "ReviewPage") tracks.Focus();
        }

        List<int> PendingLookups()
        {
            var rows = store.Tracks;
            return Enumerable.Range(0, rows.Count).Where(i => rows[i].Status == "Pending" &&
                !rows[i].VideoLookupDone && rows[i].Candidates.Count < PlaylistReview.MaxCandidates).Take(10).ToList();
        }

        void ShowLookup()
        {
            Page("VideoPage");
            int count = PendingLookups().Count;
            Button("LookupBatch").IsEnabled = count > 0;
            Button("LookupOne").IsEnabled = SelectedTrack != null && SelectedTrack.Status == "Pending" &&
                SelectedTrack.Candidates.Count < PlaylistReview.MaxCandidates;
            Button("LookupBatch").Content = count == 0 ? "Search new tracks" :
                count == 1 ? "Search next track" : "Search " + count + " tracks";
            Label("VideoPlan").Text = Button("LookupOne").IsEnabled
                ? "Selected  ·  " + SelectedTrack.Artist + " — " + SelectedTrack.Title
                : "Select a pending track to search it on its own.";
            Label("LookupProgress").Text = count == 0 ? "No new tracks to search." : "";
        }

        async Task FindVideosAsync(bool selectedOnly)
        {
            if (lookup != null) return;
            var rows = selectedOnly ? new List<int> { tracks.SelectedIndex } : PendingLookups();
            if (rows.Count == 0) return;
            lookup = new CancellationTokenSource();
            Button("LookupBatch").IsEnabled = Button("LookupOne").IsEnabled = false;
            Button("LookupBack").Content = "Cancel";
            int added = 0, done = 0;
            string reason = "";
            bool error = false;
            var cache = new Dictionary<string, List<ReviewCandidate>>();
            try {
                foreach (int i in rows) {
                    var row = store.Tracks[i];
                    Label("LookupProgress").Text = "Checking " + (done + 1) + " of " + rows.Count + "  ·  " + row.Artist + " — " + row.Title;
                    List<ReviewCandidate> results;
                    string query = row.Artist + "\t" + row.Title;
                    if (!cache.TryGetValue(query, out results)) {
                        results = await videos.FindAsync(row, lookup.Token);
                        cache.Add(query, results);
                    }
                    lookup.Token.ThrowIfCancellationRequested();
                    added += store.AddVideoMatches(i, results);
                    done++;
                }
            }
            catch (OperationCanceledException) { reason = "Search canceled. "; }
            catch (Exception ex) { reason = ex.Message + " "; error = true; }
            finally {
                lookup.Dispose();
                lookup = null;
                Button("LookupBack").Content = "Back";
            }
            if (!View.IsVisible) return;
            Page("ReviewPage");
            Refresh(rows[0]);
            Say(reason + "Checked " + done + " of " + rows.Count + "  ·  " + added +
                (added == 1 ? " new match" : " new matches"), error);
        }

        void Say(string message, bool error = false)
        {
            var status = Label("ReviewStatus");
            status.Text = message;
            status.Foreground = new SolidColorBrush(error ? Color.FromRgb(255,165,158) : Color.FromRgb(174,184,199));
        }

        static string Details(string artist, int? seconds)
        {
            return seconds.HasValue ? artist + "  ·  " + PlaylistReview.FormatDuration(seconds) : artist;
        }

        void ResumePlaylist()
        {
            Page("ReviewPage");
            Refresh(store.Tracks.ToList().FindIndex(t => t.Status == "Pending"));
        }

        void Refresh(int row, int candidate = -1)
        {
            refreshing = true;
            try {
                Label("CurrentPlaylist").Text = store.Name;
                Label("CurrentPlaylist").ToolTip = store.Name;
                tracks.ItemsSource = store.Tracks.Select((t, n) => new Row {
                    Heading = (n + 1) + ".  " + t.Title, Detail = Details(t.Artist, t.DurationSeconds),
                    State = t.Status != "Pending" || !t.VideoLookupDone ? t.Status :
                        t.Candidates.Count == 0 ? "No match" : "Review"
                }).ToList();
                tracks.SelectedIndex = tracks.Items.Count == 0 ? -1 : Math.Max(0, Math.Min(row, tracks.Items.Count - 1));
                if (tracks.SelectedItem != null) tracks.ScrollIntoView(tracks.SelectedItem);
                Label("TracksHeading").Text = "Tracks  ·  " + store.Tracks.Count;
                Label("EmptyTracks").Visibility = store.Tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            } finally { refreshing = false; }
            RefreshCandidates(candidate);
        }

        void RefreshCandidates(int desired)
        {
            refreshing = true;
            try {
                var track = SelectedTrack;
                ranked = track == null ? new List<int>() : PlaylistReview.RankedIndices(track, PreferLyrics);
                candidates.ItemsSource = ranked.Select(i => {
                    var c = track.Candidates[i];
                    return new Row { Heading = c.Title, Detail = Details(c.Artist, c.DurationSeconds), Note = PlaylistReview.MatchNotes(track, c),
                        State = track.AcceptedIndex == i ? "Accepted" : "" };
                }).ToList();
                if (track != null && desired == -1) desired = track.AcceptedIndex ?? -1;
                candidates.SelectedIndex = ranked.Count == 0 ? -1 : Math.Max(0, ranked.IndexOf(desired));
                if (candidates.SelectedItem != null) candidates.ScrollIntoView(candidates.SelectedItem);
                Label("EmptyCandidates").Visibility = ranked.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Label("EmptyCandidates").Text = track == null || track.Status == "Skipped" ? ""
                    : track.VideoLookupDone ? "No matches found. Search YouTube or add a match."
                    : "Find matches or add one yourself.";
            } finally { refreshing = false; }
            UpdateActions();
        }

        void UpdateActions()
        {
            var track = SelectedTrack;
            int candidate = SelectedCandidate;
            Button("NewCandidate").IsEnabled = track != null;
            Button("SearchYouTube").IsEnabled = track != null;
            Button("FindVideos").IsEnabled = store.Tracks.Any(t => t.Status == "Pending");
            Button("EditCandidate").IsEnabled = candidate >= 0;
            Button("AcceptCandidate").IsEnabled = candidate >= 0 && track.AcceptedIndex != candidate;
            Button("SkipTrack").IsEnabled = track != null && track.Status != "Skipped";
            bool watch = candidate >= 0 && !String.IsNullOrEmpty(track.Candidates[candidate].WatchUrl);
            Button("WatchCandidate").IsEnabled = watch;
            Button("OpenCandidate").IsEnabled = watch;
            Button("OpenCandidate").Visibility = watch ? Visibility.Visible : Visibility.Collapsed;
            bool accepted = track != null && track.Status == "Accepted";
            bool reviewingAcceptance = accepted && track.AcceptedIndex == candidate;
            Button("LocalExport").IsEnabled = reviewingAcceptance;
            bool attached = accepted && !String.IsNullOrEmpty(track.LocalPath);
            Button("LocalExport").Content = attached ? "Replace file…" : "Attach file…";
            Label("ExportHint").Text = track == null || track.Status == "Skipped" ? ""
                : accepted && !reviewingAcceptance ? "Select the accepted match to attach a file."
                : attached ? Path.GetFileName(track.LocalPath)
                : accepted ? "Attach an audio or video file from this PC." : "Accept a match first, then attach a file from this PC.";
            Label("ExportHint").ToolTip = attached ? track.LocalPath : null;
            int ready = store.Tracks.Count(t => t.Status == "Accepted" && !String.IsNullOrEmpty(t.LocalPath));
            Button("PrepareExports").IsEnabled = ready > 0;
            Button("PrepareExports").Content = ready == 0 ? "Review MP3s" : "Review MP3s (" + ready + ")";
        }

        void PickMetadata()
        {
            var pick = new OpenFileDialog { Title = "Import a track list", CheckFileExists = true,
                Filter = "Playlist exports and track lists|*.json;*.tsv;*.txt|Spotify JSON|*.json|Apple Music or iTunes text|*.txt;*.tsv|All files|*.*" };
            if (pick.ShowDialog(View) == true) ImportFile(pick.FileName);
        }

        internal void ImportFile(string path)
        {
            var source = Find<ScrollViewer>("MusicPage").Visibility == Visibility.Visible
                ? MusicPlaylist.ParseLink(Text("MusicLink").Text) : null;
            ChoosePlaylist(MusicPlaylist.ReadFile(path), source);
        }

        static void OpenPage(string url)
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        void ShowMusic(MusicPlaylistLink link)
        {
            Page("MusicPage");
            Text("MusicLink").Text = link == null ? "" : link.Url;
            if (link != null) Text("TrackListText").Clear();
            UpdateMusicLink();
            Text("MusicLink").Focus();
            Text("MusicLink").SelectAll();
        }

        void UpdateMusicLink()
        {
            string text = Text("MusicLink").Text;
            var link = MusicPlaylist.ParseLink(text);
            Button("OpenMusicPlaylist").IsEnabled = link != null;
            bool valid = link != null || String.IsNullOrWhiteSpace(text);
            Button("MusicPaste").IsEnabled = Button("MusicFile").IsEnabled = valid;
            int index = link == null ? -1 : store.LatestCopy(link.Provider, link.Id);
            Find<FrameworkElement>("LocalCopy").Visibility = index < 0 ? Visibility.Collapsed : Visibility.Visible;
            Label("LocalCopyName").Text = index < 0 ? "" : store.Names.ElementAt(index) + "  ·  Doesn’t sync with " + link.Provider;
            const string spotify = "Use the playlist file from your Spotify account export.";
            const string apple = "Use a text file exported from Apple Music or iTunes.";
            Label("MusicInstructions").Text = link == null ? "Use a Spotify playlist file or an Apple Music text file." :
                link.Provider == "Spotify" ? spotify : apple;
            const string spotifyDetails = "Choose Playlist*.json from your Spotify export.";
            const string appleDetails = "For Apple Music, choose a tab-separated file with Name and Artist columns. Time is optional.";
            Button("MusicFile").ToolTip = link == null ? spotifyDetails + "\n" + appleDetails :
                link.Provider == "Spotify" ? spotifyDetails : appleDetails;
            Say(link == null && !String.IsNullOrWhiteSpace(text) ?
                "Use a full playlist link from open.spotify.com or music.apple.com." : "", true);
        }

        void ChoosePlaylist(List<MusicPlaylist> lists, MusicPlaylistLink source)
        {
            if (lists.Count == 1) { Append(lists[0], source); return; }
            Page("ChoosePage", source);
            var choices = Find<ListBox>("ImportedPlaylists");
            choices.ItemsSource = lists;
            choices.SelectedIndex = 0;
        }

        void Append(MusicPlaylist playlist, MusicPlaylistLink source)
        {
            if (playlist.Error != null) throw new FormatException(playlist.Error);
            bool plain = playlist.Provider == "RipStream";
            if (!plain && source != null && playlist.Provider != source.Provider)
                throw new FormatException("Choose an export from " + source.Provider + " for this link.");
            bool separate = !plain || source != null;
            int first = separate ? 0 : store.Tracks.Count;
            if (separate) {
                string name = String.IsNullOrWhiteSpace(playlist.Name) ? playlist.Provider : playlist.Name;
                if (plain) name = source.Provider + " playlist";
                if (name.Length > 120) name = name.Substring(0, Char.IsHighSurrogate(name[119]) ? 119 : 120);
                if (source == null) store.NewPlaylist(name, playlist.Tsv);
                else store.NewPlaylist(name, playlist.Tsv, source.Provider, source.Id);
            } else store.Import(playlist.Tsv);
            Text("TrackListText").Clear();
            Page("ReviewPage");
            Refresh(first);
            Say("Added " + playlist.Count + (playlist.Count == 1 ? " track" : " tracks") + " to " + store.Name + ".");
        }

        void Edit(int candidate)
        {
            var track = SelectedTrack;
            var item = candidate < 0 ? null : track.Candidates[candidate];
            editingIndex = candidate;
            Label("EditorHeading").Text = candidate < 0 ? "Add match" : "Edit match";
            Text("CandidateTitle").Text = item == null ? track.Title : item.Title;
            Text("CandidateArtist").Text = item == null ? track.Artist : item.Artist;
            Text("CandidateDuration").Text = PlaylistReview.FormatDuration(item == null ? track.DurationSeconds : item.DurationSeconds);
            Text("CandidateUrl").Text = item == null ? "" : item.WatchUrl;
            Page("EditorPage");
            if (track.AcceptedIndex == candidate && !String.IsNullOrEmpty(track.LocalPath))
                Say("If you change this match, you’ll need to attach the file again.");
            // The ScrollViewer creates its content presenter when first laid out.
            // Ensure the title is in the visual tree before moving keyboard focus.
            Find<ScrollViewer>("EditorPage").UpdateLayout();
            Text("CandidateTitle").Focus();
            Text("CandidateTitle").SelectAll();
        }

        void SaveCandidate()
        {
            int row = tracks.SelectedIndex;
            int index = editingIndex < 0 ? SelectedTrack.Candidates.Count : editingIndex;
            var candidate = new ReviewCandidate { Title = Text("CandidateTitle").Text, Artist = Text("CandidateArtist").Text,
                DurationSeconds = PlaylistReview.ParseDuration(Text("CandidateDuration").Text), WatchUrl = Text("CandidateUrl").Text };
            store.SetCandidate(row, editingIndex, candidate);
            Page("ReviewPage");
            Refresh(row, index);
            Say("Match saved.");
        }

        void PickLocalFile()
        {
            var pick = new OpenFileDialog { Title = "Attach an audio or video file", CheckFileExists = true,
                Filter = ReviewExport.FileFilter };
            if (pick.ShowDialog(View) == true) AttachLocalFile(pick.FileName);
        }

        internal void AttachLocalFile(string path)
        {
            int row = tracks.SelectedIndex;
            store.AttachLocalFile(row, ReviewExport.CheckFile(path));
            Refresh(row);
            Say("");
        }

        void PrepareExports()
        {
            var result = new List<ReviewExport>();
            for (int row = 0; row < store.Tracks.Count; row++) {
                var track = store.Tracks[row];
                if (track.Status != "Accepted" || String.IsNullOrEmpty(track.LocalPath)) continue;
                var match = track.Candidates[track.AcceptedIndex.Value];
                result.Add(new ReviewExport { Id = track.Id, Number = row + 1, Title = match.Artist + " - " + match.Title,
                    TrackTitle = match.Title, Artist = match.Artist, LocalPath = track.LocalPath });
            }
            if (result.Count == 0) return;
            Exports = result.ToArray();
            View.Close();
        }
    }
}
