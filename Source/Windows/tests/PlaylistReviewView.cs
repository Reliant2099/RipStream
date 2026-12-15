using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Run the built application's WPF startup and modal review flow with private
// preferences and a synthetic clip. Supply picker results without opening a
// shell file dialog or altering the user's clipboard, settings or history.
internal static class PlaylistReviewView
{
    static Window main;
    static string fixture, sample, destination, stateFolder;
    static Exception failure;
    static int checks;
    static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    static T Find<T>(FrameworkElement root, string name) where T : FrameworkElement
    {
        var element = root.FindName(name) as T;
        if (element == null) throw new Exception("Missing " + name);
        return element;
    }

    static void Click(FrameworkElement root, string name)
    {
        try { Guard.Click(root, name); }
        catch (Exception ex) {
            var status = root.FindName("ReviewStatus") as TextBlock;
            throw new Exception(ex.Message + (status == null ? "" : ". " + status.Text), ex);
        }
        root.UpdateLayout();
        root.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
    }

    static void Review(Action<Window> act, string action = "PlaylistReview")
    {
        Exception error = null;
        bool visited = false;
        main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
            var review = main.OwnedWindows.Cast<Window>().SingleOrDefault();
            if (review == null) return;
            try { visited = true; act(review); }
            catch (Exception ex) { error = ex; }
            finally { if (review.IsVisible) review.Close(); }
        }));
        Click(main, action);
        if (error != null) throw error;
        Check(visited, "Opened review from the main converter. " + Find<TextBlock>(main,"Status").Text);
    }

    static void PickerResult(Window view, string method, string path)
    {
        object dialog = view.DataContext;
        dialog.GetType().GetMethod(method, Instance).Invoke(dialog, new object[] { path });
    }

    static void Capture(Window view, string name)
    {
        view.UpdateLayout();
        var root = (FrameworkElement)view.Content;
        var width = (int)Math.Ceiling(root.ActualWidth + root.Margin.Left + root.Margin.Right);
        var height = (int)Math.Ceiling(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen()) {
            var area = new Rect(0, 0, width, height);
            context.DrawRectangle(view.Background, null, area);
            var brush = new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area };
            context.DrawRectangle(brush, null, area);
        }
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(Path.GetDirectoryName(destination), name + ".png"))) encoder.Save(stream);
    }

    static void CreatePlaylist(Window view, string name)
    {
        Click(view, "Playlists");
        Find<TextBox>(view, "PlaylistName").Text = name;
        Click(view, "CreatePlaylist");
        // Button handlers show save failures in ReviewStatus. Never import into
        // the previous playlist if creation failed or the review page stayed hidden.
        var tracks = Find<ListBox>(view, "ReviewTracks");
        if (!tracks.IsVisible || tracks.Items.Count != 0 || Find<TextBlock>(view, "CurrentPlaylist").Text != name)
            throw new Exception("Couldn’t create " + name + ". " + Find<TextBlock>(view, "ReviewStatus").Text);
    }

    static void LookupVideos(Window view, bool live)
    {
        CreatePlaylist(view, "Video matches");
        Click(view, "PasteList");
        Find<TextBox>(view, "TrackListText").Text = live ? "Take On Me\ta-ha\t3:45" :
            "Harbor Lights\tNorth Lantern\t3:20\nHarbor Lights\tNorth Lantern\nNo Link\tSignal House\nSkip Me\tArtist";
        Click(view, "ImportText");
        var tracks = Find<ListBox>(view, "ReviewTracks");
        var candidates = Find<ListBox>(view, "ReviewCandidates");
        int calls = 0;
        if (!live) {
            tracks.SelectedIndex = 3;
            Click(view, "SkipTrack");
            tracks.SelectedIndex = 0;
            object dialog = view.DataContext;
            var field = dialog.GetType().GetField("videos", Instance);
            Func<string, CancellationToken, Task<string>> fetch = (url, token) => {
                calls++;
                if (url.Contains("No%20Link")) return Task.FromResult(@"{""recordings"":[]}");
                if (url.Contains("query=")) return Task.FromResult(@"{""recordings"":[{
                    ""id"":""10000000-1111-2222-3333-000000000001"",""video"":true,""title"":""Harbor Lights"",
                    ""length"":200000,""artist-credit"":[{""name"":""North Lantern""}]}]}");
                return Task.FromResult(@"{""id"":""10000000-1111-2222-3333-000000000001"",""relations"":[{
                    ""type-id"":""7e41ef12-a124-4324-afdb-fdbae687a89c"",""target-type"":""url"",
                    ""url"":{""resource"":""https://www.youtube.com/watch?v=Example0001""}}]}");
            };
            field.SetValue(dialog, Activator.CreateInstance(field.FieldType, Instance, null, new object[] { fetch }, null));
        }
        Click(view, "FindVideos");
        Check(calls == 0 && Find<Button>(view, "LookupBatch").IsVisible, "Opening the lookup page waits for permission");
        Click(view, "LookupBatch");
        var start = Stopwatch.StartNew();
        while (!tracks.IsVisible && start.Elapsed < TimeSpan.FromSeconds(80)) {
            view.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            Thread.Sleep(40);
        }
        var status = Find<TextBlock>(view, "ReviewStatus").Text;
        Console.WriteLine(status);
        Check(tracks.IsVisible && candidates.Items.Count > 0 && Find<Button>(view, "WatchCandidate").IsEnabled &&
            !Find<Button>(view, "PrepareExports").IsEnabled && Find<Button>(view, "AcceptCandidate").IsEnabled,
            "Watch-only candidates available without auto-acceptance or exports");
        if (live) {
            foreach (object row in candidates.Items) Console.WriteLine(row);
            Capture(view, "public-song");
            return;
        }
        Check(calls == 3 && tracks.Items[1].ToString().Contains("Review") && tracks.Items[2].ToString().Contains("No match") &&
            tracks.Items[3].ToString().Contains("Skipped"), "One query per recording, unmatched and skipped remain distinct");
        Click(view, "FindVideos");
        Check(!Find<Button>(view, "LookupBatch").IsEnabled, "No duplicate batch");
        Click(view, "LookupOne");
        Check(candidates.Items.Count == 1 && calls == 5, "Repeat lookup preserves unique watch URLs");
    }

    static void MusicImports()
    {
        var source = Find<TextBox>(main, "Source");
        source.Text = "https://open.spotify.com/playlist/1234567890abcdEFGHijkl?si=test";
        Check(Find<TextBlock>(main, "GoText").Text == "Review Spotify playlist" &&
            !Find<Button>(main, "SignIn").IsVisible, "Spotify link routes to review without video sign-in");
        Review(delegate(Window view) {
            Check(Find<TextBox>(view, "MusicLink").Text == source.Text.Split('?')[0] &&
                Find<Button>(view, "OpenMusicPlaylist").IsEnabled, "Canonical Spotify link fills the provider page");
            Capture(view, "spotify");
            var tracks = Find<ListBox>(view, "ReviewTracks");
            int before = tracks.Items.Count;
            PickerResult(view, "ImportFile", Path.Combine(Path.GetDirectoryName(fixture), "spotify-playlists.json"));
            var lists = Find<ListBox>(view, "ImportedPlaylists");
            Check(lists.Items.Count == 2 && tracks.Items.Count == before, "Archive waits for playlist choice");
            lists.SelectedIndex = 1;
            Click(view, "AddPlaylist");
            Check(tracks.Items.Count == 1 && tracks.SelectedItem.ToString().Contains("Harbor Lights (Live)") &&
                !Find<Button>(view, "PrepareExports").IsEnabled && Find<TextBlock>(view, "CurrentPlaylist").Text == "Rehearsal",
                "Imported only the chosen Spotify playlist");
        }, "Go");
        source.Text = "https://music.apple.com/us/playlist/test/pl.u-Fake987";
        Check(Find<TextBlock>(main, "SiteName").Text == "Apple Music", "Apple Music recognized by main window");
        Review(delegate(Window view) {
            Check(Find<TextBlock>(view, "MusicInstructions").Text.Contains("Apple Music"), "Apple Music export instructions visible");
            var tracks = Find<ListBox>(view, "ReviewTracks");
            PickerResult(view, "ImportFile", Path.Combine(Path.GetDirectoryName(fixture), "apple-music.txt"));
            Check(tracks.Items.Count == 3 && tracks.Items[1].ToString().Contains("3:15"),
                "Apple Music export preserves track positions and times");
            CreatePlaylist(view, "Ten-song rehearsal");
            PickerResult(view, "ImportFile", Path.Combine(Path.GetDirectoryName(fixture), "ten-songs.tsv"));
            Check(tracks.Items.Count == 10, "Ten-song example imports in full");
            var preference = Find<CheckBox>(view, "PreferLyrics");
            preference.IsChecked = true;
            preference.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Find<ListBox>(view, "ReviewCandidates").SelectedItem.ToString().Contains("Official Lyric Video"),
                "Lyric preference selects the best matching lyric version without accepting");
            Capture(view, "ten-songs");
            Click(view, "Playlists");
            Find<ListBox>(view, "SavedPlaylists").SelectedIndex = 0;
            Click(view, "OpenSaved");
            Check(tracks.Items.Count == 4 && Find<Button>(view, "PrepareExports").IsEnabled,
                "Switching playlists restores original review and attachments");
        });
        LinkedCopies(source);
        source.Text = "https://youtu.be/Example0001";
        Check(Find<Button>(main, "WatchVideo").IsVisible && main.OwnedWindows.Count == 0,
            "YouTube watch action waits for a click");
        source.Text = "";
    }

    static void LinkedCopies(TextBox source)
    {
        const string apple = "https://music.apple.com/gb/playlist/new-name/pl.u-Fake987?i=privateTracking";
        const string spotify = "https://open.spotify.com/playlist/1234567890abcdEFGHijkl";
        source.Text = apple;
        Review(delegate(Window view) {
            var tracks = Find<ListBox>(view, "ReviewTracks");
            Check(Find<Button>(view, "ResumeLocalCopy").IsVisible &&
                Find<TextBlock>(view, "LocalCopyName").Text.Contains("Doesn’t sync with Apple Music"), "Apple link recalls local export across storefronts");
            Click(view, "ResumeLocalCopy");
            Check(tracks.Items.Count == 3 && tracks.Items[1].ToString().Contains("3:15"), "Local copy preserves the first snapshot");
            Click(view, "MusicServices");
            var link = Find<TextBox>(view, "MusicLink");
            Check(link.Text == "" && !Find<Button>(view, "ResumeLocalCopy").IsVisible, "Opening provider page clears previous link");
            link.Text = spotify;
            Click(view, "ResumeLocalCopy");
            Check(Find<TextBlock>(view, "CurrentPlaylist").Text == "Rehearsal", "Link opens only the selected Spotify archive entry");
            Click(view, "MusicServices");
            link.Text = apple;
            Click(view, "MusicPaste");
            Find<TextBox>(view, "TrackListText").Text = "Updated\tArtist";
            Click(view, "ImportText");
            Check(tracks.Items.Count == 1 && tracks.Items[0].ToString().Contains("Updated"), "Linked TSV creates a new snapshot");
            Click(view, "SkipTrack");
        }, "Go");
        Review(delegate(Window view) {
            Click(view, "ResumeLocalCopy");
            var tracks = Find<ListBox>(view, "ReviewTracks");
            Check(tracks.Items.Count == 1 && tracks.Items[0].ToString().Contains("Skipped"), "Newest saved copy retains decisions");
            Click(view, "MusicServices");
            var link = Find<TextBox>(view, "MusicLink");
            link.Text = apple;
            link.Text = apple.Replace("Fake987", "Other987");
            Check(!Find<Button>(view, "ResumeLocalCopy").IsVisible, "Different ID hides stale resume action");
            Click(view, "MusicPaste");
            Find<TextBox>(view, "TrackListText").Text = "Canceled\tArtist";
            Click(view, "CancelPaste");
            Click(view, "PasteList");
            Check(Find<TextBox>(view, "TrackListText").Text == "", "Cancel discards the linked paste");
            Find<TextBox>(view, "TrackListText").Text = "Ordinary\tArtist";
            Click(view, "ImportText");
            Check(tracks.Items.Count == 2 && tracks.Items[0].ToString().Contains("Skipped"),
                "An ordinary paste after cancellation uses the active list");
            Click(view, "MusicServices");
            link.Text = spotify;
            PickerResult(view, "ImportFile", Path.Combine(Path.GetDirectoryName(fixture), "spotify-playlists.json"));
            Click(view, "CancelPlaylist");
            Click(view, "MusicServices");
            link.Text = apple;
            Click(view, "MusicBack");
            PickerResult(view, "ImportFile", fixture);
            Check(tracks.Items.Count == 5, "Cancel and back leave the regular importer unlinked");
        }, "Go");
        string state = File.ReadAllText(Path.Combine(stateFolder, "playlist-review-v1.json"));
        Check(!state.Contains("privateTracking") && !state.Contains("music.apple.com") && !state.Contains("open.spotify.com") &&
            !state.Contains("Other987"), "Review file keeps IDs without share URLs, tracking or canceled links");
    }

    static void ConvertLocalFile(bool testTrim = false)
    {
        byte[] original = File.ReadAllBytes(sample);
        Find<RadioButton>(main, "FileMode").IsChecked = true;
        Find<TextBox>(main, "Source").Text = sample;
        Check(Find<Button>(main, "Browse").IsVisible && Find<Button>(main, "Change").IsVisible &&
            !Find<Button>(main, "WatchVideo").IsVisible, "Local media offers file and folder selection");
        foreach (string format in new[] { "MP4", "MP3" }) {
            Find<RadioButton>(main, format == "MP4" ? "Video" : "Audio").IsChecked = true;
            if (testTrim) {
                Find<CheckBox>(main, "Trim").IsChecked = format == "MP4";
                if (format == "MP4") {
                    Find<TextBox>(main, "StartTime").Text = "0:01";
                    Find<TextBox>(main, "EndTime").Text = "0:04";
                }
            }
            string pattern = "*." + format.ToLowerInvariant();
            Check(Find<TextBlock>(main, "GoText").Text == "Convert to " + format &&
                Directory.GetFiles(destination, pattern).Length == 0, format + " conversion waits for an explicit click");
            Click(main, "Go");
            var start = Stopwatch.StartNew();
            while (!Find<StackPanel>(main, "Form").IsEnabled && start.Elapsed < TimeSpan.FromSeconds(40)) {
                main.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
                System.Threading.Thread.Sleep(20);
            }
            string status = Find<TextBlock>(main, "Status").Text;
            string[] files = Directory.GetFiles(destination, pattern);
            Check(files.Length == 1 && new FileInfo(files[0]).Length > 1024 && status.StartsWith("Saved") &&
                Find<TextBlock>(main, "RevealText").Text == "Show file", "Converted and saved " + format + ". " + status);
        }
        Check(File.ReadAllBytes(sample).SequenceEqual(original), "Conversions preserve the original file");
        Find<RadioButton>(main, "LinkMode").IsChecked = true;
        string prefs = Path.Combine(stateFolder, "preferences.txt");
        Check(Find<TextBlock>(main, "Destination").Text == destination && File.ReadAllLines(prefs)[0] == destination,
            "Playlist folder selection preserves the regular destination and preferences");
    }

    static void Exercise()
    {
        Review(delegate(Window view) {
            PickerResult(view, "ImportFile", fixture);
            var tracks = Find<ListBox>(view, "ReviewTracks");
            var candidates = Find<ListBox>(view, "ReviewCandidates");
            Check(tracks.Items.Count == 3 && tracks.Items[0].ToString().Contains("Harbor Lights")
                && tracks.Items[1].ToString().Contains("Night Ferry") && tracks.Items[2].ToString().Contains("Harbor Lights"),
                "Imported fixture keeps source order and duplicate track");
            Check(candidates.Items.Count == 4 && candidates.SelectedIndex == 0 &&
                candidates.SelectedItem.ToString().StartsWith("Harbor Lights, North Lantern"), "Studio candidate ranks first");
            Check(Find<Button>(view, "WatchCandidate").IsEnabled && !Find<Button>(view, "LocalExport").IsEnabled,
                "Watch link is available before export permission");
            Click(view, "EditCandidate");
            Find<TextBox>(view, "CandidateDuration").Text = "3:20";
            Click(view, "SaveCandidate");
            Check(tracks.SelectedItem.ToString().Contains("Pending"), "Editing a candidate requires explicit acceptance");
            Click(view, "AcceptCandidate");
            Check(!Find<Button>(view, "PrepareExports").IsEnabled, "Acceptance alone does not queue a watch URL");
            PickerResult(view, "AttachLocalFile", sample);
            tracks.SelectedIndex = 1;
            Click(view, "SkipTrack");
            Click(view, "PasteList");
            Find<TextBox>(view, "TrackListText").Text = "Local rehearsal\tTest artist\t0:05";
            Click(view, "ImportText");
            Check(tracks.Items.Count == 4 && tracks.SelectedIndex == 3, "Pasted track appends in order");
            Click(view, "NewCandidate");
            Click(view, "SaveCandidate");
            Click(view, "AcceptCandidate");
            PickerResult(view, "AttachLocalFile", sample);
        });
        Review(delegate(Window view) {
            var tracks = Find<ListBox>(view, "ReviewTracks");
            Check(tracks.Items.Count == 4 && tracks.Items[0].ToString().Contains("Accepted")
                && tracks.Items[1].ToString().Contains("Skipped") && tracks.Items[2].ToString().Contains("Pending")
                && tracks.Items[3].ToString().Contains("Accepted"), "Reopened ordered decisions");
            Check(tracks.SelectedIndex == 2, "Review resumes at the first pending track");
            tracks.SelectedIndex = 0;
            Check(Find<TextBlock>(view, "ExportHint").Text.Contains(Path.GetFileName(sample)), "Reopened local attachment");
            Click(view, "PrepareExports");
        });
        var batch = (FrameworkElement)Find<ContentControl>(main, "BatchHost").Content;
        var rows = Find<ListBox>(batch, "Rows");
        Check(rows.Items.Count == 2, "Only the two accepted and attached tracks enter the MP3 queue");
        string[] titles = rows.Items.Cast<object>().Select(r => (string)r.GetType().GetProperty("Title").GetValue(r, null)).ToArray();
        Check(titles[0].Contains("Harbor Lights") && titles[1].Contains("Local rehearsal"), "MP3 queue preserves playlist order");
        Check(Find<Button>(batch, "ChooseBatch").IsVisible && Find<Button>(batch, "ChooseBatch").IsEnabled,
            "Local queue allows a separate folder selection");
        var controller = batch.DataContext;
        string exportFolder = Path.Combine(destination, "exports");
        Directory.CreateDirectory(exportFolder);
        controller.GetType().GetMethod("SetParent", Instance).Invoke(controller, new object[] { exportFolder });
        Check(Find<TextBlock>(batch, "DestinationLabel").Text == "Save to" &&
            Find<TextBlock>(batch, "BatchFolder").Text == Path.Combine(exportFolder, "Reviewed tracks"),
            "Queue shows the chosen export folder");
        Check(Directory.GetFiles(destination, "*.mp3", SearchOption.AllDirectories).Length == 0, "Preparing exports waits for an explicit click");
        Click(batch, "StartBatch");
        WaitForFinish(batch);
        string[] files = Directory.GetFiles(destination, "*.mp3", SearchOption.AllDirectories);
        Check(files.Length == 2 && files.All(p => Path.GetDirectoryName(p) == Path.Combine(exportFolder, "Reviewed tracks") &&
            new FileInfo(p).Length > 1024), "Real FFmpeg queue saved both sample MP3s in the chosen folder");
        var playlist = Directory.GetFiles(exportFolder, "*.m3u8", SearchOption.AllDirectories).Single();
        Check(File.ReadAllLines(playlist).SequenceEqual(new[] { "#EXTM3U", "./North Lantern - Harbor Lights.mp3",
            "./Test artist - Local rehearsal.mp3" }), "The M3U8 lists only completed tracks in playlist order");
        Click(batch, "StartBatch");
        WaitForFinish(batch);
        Check(rows.Items.Cast<object>().All(r => (string)r.GetType().GetProperty("Status").GetValue(r, null) == "Already saved"),
            "Repeat export recognized both files through the batch history");
        Click(batch, "CloseBatch");
        Check(Find<Button>(main, "PlaylistReview").IsVisible, "Back returns to the main converter");
        Console.WriteLine("MP3 sample: " + files[0]);
        MusicImports();
        ConvertLocalFile();
        Review(view => LookupVideos(view, false));
        Review(delegate(Window view) {
            Check(Find<ListBox>(view, "ReviewCandidates").Items.Count == 1, "Video links survive restart");
            Click(view, "FindVideos");
            Check(!Find<Button>(view, "LookupBatch").IsEnabled, "Completed lookups survive restart");
        });
    }

    static void WaitForFinish(FrameworkElement batch)
    {
        var start = Stopwatch.StartNew();
        var back = Find<Button>(batch, "CloseBatch");
        while (!back.IsEnabled && start.Elapsed < TimeSpan.FromSeconds(40)) {
            batch.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            System.Threading.Thread.Sleep(20);
        }
        Check(back.IsEnabled, "Queue finished within time limit");
    }

    [STAThread] static int Main(string[] args)
    {
        try {
            var app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            string root = Path.Combine(Path.GetFullPath(args[1]), Guid.NewGuid().ToString("N").Substring(0, 8));
            fixture = Path.GetFullPath(args[2]);
            sample = Path.GetFullPath(args[3]);
            destination = Path.Combine(root, "music");
            Directory.CreateDirectory(destination);
            // The app keeps frequently replaced JSON on local storage. Avoid
            // competing with sync clients when this checkout is under OneDrive.
            stateFolder = Path.Combine(Path.GetTempPath(), "RipStream-review-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stateFolder);
            string prefs = Path.Combine(stateFolder, "preferences.txt");
            File.WriteAllLines(prefs, new[] { destination, "0", "1", "1" });
            // Startup reads this fresh synthetic index instead of contacting GitHub.
            File.WriteAllText(Path.Combine(stateFolder, "updates-v2.json"), "{\"schema\":1,\"windows\":null}");
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler(delegate(object sender, RoutedEventArgs e) {
                    var window = (Window)sender;
                    window.Opacity = 0;
                    window.ShowInTaskbar = false;
                    window.Left = -9000;
                    window.Top = -9000;
                    if (main != null) return;
                    main = window;
                    main.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                        try {
                            if (args.Length == 5 && args[4] == "--public-song") Review(view => LookupVideos(view, true));
                            else if (args.Length == 5 && args[4] == "--installed-sample") ConvertLocalFile(true);
                            else Exercise();
                        }
                        catch (Exception ex) { failure = ex; }
                        finally { main.Close(); }
                    }));
                }));
            var launch = app.GetType("Cutroom.Program", true).GetMethod("RunWindow", BindingFlags.Static | BindingFlags.NonPublic);
            launch.Invoke(null, new object[] { null, prefs, Path.Combine(Path.GetDirectoryName(app.Location), "tools") });
            if (failure != null) throw failure;
            if (checks == 0) throw new Exception("Missing WPF startup");
            Console.WriteLine("Playlist review UI checks passed " + checks);
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally {
            if (stateFolder != null && Directory.Exists(stateFolder)) {
                try {
                    foreach (string file in new[] { "preferences.txt", "playlist-review-v1.json", "updates-v2.json" })
                        File.Delete(Path.Combine(stateFolder, file));
                    Directory.Delete(stateFolder, false);
                } catch (IOException) { Console.Error.WriteLine("Temporary test state remains in " + stateFolder); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("Temporary test state remains in " + stateFolder); }
            }
        }
    }
}
