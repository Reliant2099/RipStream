using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cutroom
{
    internal static class ToolTests
    {
        static int checks;
        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            checks++;
        }

        sealed class Fake : ApiHttp
        {
            public int Reads, Searches, FailAt;
            public override Task<string> GetAsync(string url, string bearer, CancellationToken cancel)
            {
                Reads++;
                return Task.FromResult(@"{""data"":[{""id"":""pl.u-test"",""type"":""playlists"",
                  ""attributes"":{""name"":""Trial"",""playlistType"":""user-shared""},
                  ""relationships"":{""tracks"":{""data"":[{""type"":""songs"",""attributes"":{
                  ""name"":""Harbor Lights"",""artistName"":""North Lantern""}}]}}}]}");
            }
            public override Task<string> PostAsync(string url, Dictionary<string,string> form, CancellationToken cancel)
            {
                throw new Exception("Unexpected authorization attempt.");
            }
            public override Task<string> YouTubeAsync(string url, string key, CancellationToken cancel)
            {
                if (url.Contains("/videos?"))
                    return Task.FromResult(@"{""items"":[{""id"":""abcdefghijk"",""contentDetails"":{""duration"":""PT3M20S""}}]}");
                if (++Searches == FailAt) throw new InvalidOperationException(ApiHttp.Error(403));
                return Task.FromResult(@"{""items"":[{""id"":{""videoId"":""abcdefghijk""},
                    ""snippet"":{""title"":""Harbor Lights (Official Audio)"",""channelTitle"":""North Lantern""}},
                    {""id"":{""videoId"":""klmnopqrstu""},""snippet"":{""title"":""Harbor Lights (Live)"",""channelTitle"":""Signal House""}}]}");
            }
        }

        static T Find<T>(Window view, string name) where T : FrameworkElement { return (T)view.FindName(name); }
        static void Click(Window view, string name)
        {
            var button = Find<Button>(view, name);
            Check(button.IsEnabled && button.IsVisible, "Inactive " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.UpdateLayout();
        }

        static void Show(Window view)
        {
            view.WindowStartupLocation = WindowStartupLocation.Manual;
            view.Top = view.Left = -10000;
            view.ShowInTaskbar = view.ShowActivated = false;
            view.Show();
            view.UpdateLayout();
        }

        static void Capture(Window view, string path)
        {
            var content = (FrameworkElement)view.Content;
            var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth + content.Margin.Left + content.Margin.Right),
                (int)Math.Ceiling(content.ActualHeight + content.Margin.Top + content.Margin.Bottom), 96, 96, PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen()) {
                context.DrawRectangle(view.Background, null, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
                context.DrawRectangle(new VisualBrush(content), null, new Rect(content.Margin.Left, content.Margin.Top,
                    content.ActualWidth, content.ActualHeight));
            }
            image.Render(drawing);
            var bitmap = new PngBitmapEncoder();
            bitmap.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create(path)) bitmap.Save(file);
        }

        static void RunUi(string fixtures, string output)
        {
            var api = new Fake();
            var reader = new ReaderWindow(api).View;
            Show(reader);
            var input = Find<TextBox>(reader, "Link");
            input.Text = "https://music.apple.com/us/playlist/sample/pl.u-test?ignored=1";
            var token = Find<PasswordBox>(reader, "AppleToken");
            token.Password = "fake.test.only";
            Check(!Find<Button>(reader, "Load").IsEnabled && api.Reads == 0, "Consent required");
            Find<CheckBox>(reader, "Consent").IsChecked = true;
            Click(reader, "Load");
            Check(token.Password.Length == 0 && api.Reads == 1 && Find<TextBlock>(reader, "Result").Text.Contains("Trial") &&
                Find<Button>(reader, "CopyTracks").IsEnabled, "Read Apple Music, forget token");
            Capture(reader, Path.Combine(output, "reader.png"));
            input.Text = "https://open.spotify.com/playlist/1234567890abcdEFGHijkl";
            Check(!Find<Button>(reader, "CopyTracks").IsEnabled && !Find<Button>(reader, "Load").IsEnabled &&
                !Find<CheckBox>(reader, "Consent").IsChecked.Value, "No stale cross-provider actions");
            reader.Close();

            var app = new MatchesWindow(api);
            var view = app.View;
            Show(view);
            Check(!Find<Button>(view, "OpenFile").IsEnabled, "Privacy required");
            Click(view, "Agree");
            app.Import(MusicPlaylist.ReadFile(Path.Combine(fixtures, "apple-music.txt")));
            var songs = Find<ListBox>(view, "Songs");
            var videos = Find<ListBox>(view, "Videos");
            Check(api.Searches == 0 && songs.Items.Count == 3 && !Find<Button>(view, "Search").IsEnabled &&
                Find<Button>(view, "Browser").IsEnabled, "No network on import, browser available without a key");
            Find<PasswordBox>(view, "Key").Password = "synthetic";
            Click(view, "Search");
            Check(api.Searches == 3 && videos.Items.Count == 2 && videos.SelectedIndex < 0 &&
                !Find<Button>(view, "Accept").IsEnabled, "Manual choice required");
            videos.SelectedIndex = 0;
            view.UpdateLayout();
            Capture(view, Path.Combine(output, "matches.png"));
            Click(view, "Accept");
            Click(view, "Skip");
            Check(songs.SelectedIndex == 2 && ((MatchRow)songs.Items[0]).State == "Accepted" &&
                ((MatchRow)songs.Items[1]).State == "Skipped", "Independent choices, auto advance");
            songs.SelectedIndex = 0;
            Check(videos.SelectedIndex == 0, "Remember explicit choice");
            Click(view, "Reset");
            Check(videos.Items.Count == 0 && !Find<Button>(view, "Watch").IsEnabled, "Reset clears selection");
            Click(view, "Search");
            Check(api.Searches == 4 && ((MatchRow)songs.Items[1]).Skipped, "Only pending tracks searched");
            Click(view, "Privacy");
            Check(!Find<Button>(view, "OpenFile").IsEnabled, "Privacy remains accessible");
            Click(view, "Agree");
            view.Close();
        }

        static void OfflineQueue()
        {
            var api = new Fake { FailAt = 2 };
            var queue = new MatchQueue(MusicPlaylist.Parse("A\tB\nA\tB\n" + String.Join("\n",
                Enumerable.Range(1, 12).Select(i => i + "\tTest")))[0]);
            var stop = CancellationToken.None;
            Action changed = delegate { };
            try { queue.SearchAsync(api, "fake", false, stop, changed).GetAwaiter().GetResult(); throw new Exception("Quota not enforced"); }
            catch (InvalidOperationException ex) { Check(ex.Message.Contains("quota"), "Permission error"); }
            Check(queue.Remaining == 12 && queue.Rows[0].Hits == queue.Rows[1].Hits, "Deduplication and partial recovery");
            Check(queue.SearchAsync(api, "fake", false, stop, changed).GetAwaiter().GetResult() == 10 &&
                queue.Remaining == 2, "Ten-search batch boundary");
            Check(queue.SearchAsync(api, "fake", false, stop, changed).GetAwaiter().GetResult() == 2 &&
                api.Searches == 14, "Resume without duplicates");
            var http = new ApiHttp();
            var canceled = new CancellationToken(true);
            // A canceled token also prevents traffic if an endpoint check regresses.
            foreach (Action action in new Action[] {
                () => http.GetAsync("https://api.music.apple.com.evil.test/v1/me", "fake", canceled).GetAwaiter().GetResult(),
                () => http.PostAsync("https://example.org/", null, canceled).GetAwaiter().GetResult(),
                () => http.YouTubeAsync("https://youtube.googleapis.com@evil.test/youtube/v3/search?q=a", "synthetic012345", canceled).GetAwaiter().GetResult()
            })
            {
                try { action(); throw new Exception("Unexpected route allowed"); }
                catch (InvalidOperationException ex) { Check(ex.Message.Contains("destination"), "Allowlist"); }
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                AppleReaderTests.Run();
                SpotifyReaderTests.Run();
                VideoSearchTests.Run();
                Console.WriteLine("PASS Apple Music, Spotify and YouTube fake transports.");
                OfflineQueue();
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                RunUi(args[0], args[1]);
                Console.WriteLine("PASS " + checks + " queue, transport and offline WPF checks.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
