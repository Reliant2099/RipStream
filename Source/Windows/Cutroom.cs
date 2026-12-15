using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;
using Shape = System.Windows.Shapes;
using Path = System.IO.Path;

[assembly: AssemblyTitle("RipStream")]
[assembly: AssemblyDescription("RipStream media converter")]
[assembly: AssemblyProduct("RipStream")]
[assembly: AssemblyVersion("1.6.1.0")]

namespace Cutroom
{
    // Per-user opt-in. Register only the link viewer and never claim another app's scheme.
    public static class BrowserRegistration
    {
        const string Scheme=@"Software\Classes\cutroom";
        const string Marker="Cutroom.LinkViewer.1";
        static string App {get{return Path.GetFullPath(typeof(BrowserRegistration).Assembly.Location);}}
        static string Command {get{return "\""+App+"\" \"%1\"";}}
        public static string Status()
        {
            try {
                using(var local=Registry.CurrentUser.OpenSubKey(Scheme))
                using(var combined=Registry.ClassesRoot.OpenSubKey("cutroom"))
                {
                    if(local==null)return combined==null?"Off":"In use";
                    if((string)local.GetValue("Owner")!=Marker)return "In use";
                    using(var command=local.OpenSubKey(@"shell\open\command"))
                        return command!=null && String.Equals(command.GetValue("") as string,Command,StringComparison.OrdinalIgnoreCase)
                            && local.GetValue("URL Protocol")!=null?"On":"In use";
                }
            } catch(Exception) {return "Unavailable";}
        }
        public static void Enable()
        {
            string state=Status();
            if(state=="On")return;
            if(state!="Off") throw new InvalidOperationException("Another registration is using this name.");
            using(var key=Registry.CurrentUser.CreateSubKey(Scheme))
            {
                if(key.ValueCount>0 || key.SubKeyCount>0)throw new InvalidOperationException("An existing registration was preserved.");
                key.SetValue("Owner",Marker);
                key.SetValue("","URL:Open in RipStream");
                key.SetValue("URL Protocol","");
                using(var icon=key.CreateSubKey("DefaultIcon"))icon.SetValue("","\""+App+"\",0");
                using(var cmd=key.CreateSubKey(@"shell\open\command"))cmd.SetValue("",Command);
            }
        }
        public static void Disable()
        {
            if(Status()!="On")throw new InvalidOperationException("This app doesn't own the registration.");
            using(var key=Registry.CurrentUser.OpenSubKey(Scheme,true))
            {
                if((string)key.GetValue("Owner")!=Marker)throw new InvalidOperationException();
                key.DeleteSubKey(@"shell\open\command");
                key.DeleteSubKey(@"shell\open");
                key.DeleteSubKey("shell");
                key.DeleteSubKey("DefaultIcon",false);
                key.DeleteValue("URL Protocol",false);
                key.DeleteValue("Owner",false);
                key.DeleteValue("",false);
                if(key.ValueCount>0 || key.SubKeyCount>0)return;
            }
            Registry.CurrentUser.DeleteSubKey(Scheme,false);
        }
    }

    internal class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
                AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
                BrowserLink incoming=BrowserLink.Parse(args);
                if (args.Length!=0 && incoming==null) return;
                if(incoming!=null && LinkWindow.Forward(args[0]))return;
                Task.Run((Action)LoginSession.CleanStale);
                RunWindow(incoming, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Cutroom", "preferences.txt"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools"));
            }
            catch (Exception e)
            {
                MessageBox.Show("RipStream couldn’t start.\n\n" + e.GetBaseException().Message,
                    "RipStream", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal static void RunWindow(BrowserLink incoming, string preferencesPath, string toolsPath)
        {
            var app = new Application();
            var converter = new Desk(preferencesPath, toolsPath);
            new UpdateBar(converter.View, Path.Combine(Path.GetDirectoryName(preferencesPath), "updates-v1.json"),
                ReleaseCheck.Fetch, url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }));
            converter.View.SourceInitialized += delegate { LinkWindow.Listen(converter); };
            if (incoming != null) converter.OpenLink(incoming);
            app.Run(converter.View);
        }
    }

    // Route a subsequent browser click to the matching local executable, without
    // opening a network service or accepting arbitrary commands.
    internal static class LinkWindow
    {
        const string Tag="Cutroom.BrowserLink.1501";
        const int CopyData=0x004a;
        [StructLayout(LayoutKind.Sequential)]
        struct Payload {public IntPtr kind; public int size; public IntPtr data;}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool SetProp(IntPtr window,string name,IntPtr id);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetProp(IntPtr window,string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr window,int msg,IntPtr sender,ref Payload data,uint flags,uint ms,out IntPtr result);
        [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int process);
        internal static bool Forward(string raw)
        {
            using(var me=Process.GetCurrentProcess()) {
                foreach(var candidate in Process.GetProcessesByName(me.ProcessName))using(candidate) {
                    try {
                        if(candidate.Id==me.Id || candidate.SessionId!=me.SessionId)continue;
                        var wnd=candidate.MainWindowHandle;
                        if(wnd==IntPtr.Zero || GetProp(wnd,Tag)!=new IntPtr(1) ||
                            !String.Equals(candidate.MainModule.FileName,me.MainModule.FileName,StringComparison.OrdinalIgnoreCase))continue;
                        var block=new Payload {kind=new IntPtr(1501),size=raw.Length*2,data=Marshal.StringToHGlobalUni(raw)};
                        try {
                            IntPtr result;
                            AllowSetForegroundWindow(candidate.Id);
                            if(SendMessageTimeout(wnd,CopyData,IntPtr.Zero,ref block,2,1800,out result)!=IntPtr.Zero && result==new IntPtr(1))return true;
                        } finally {Marshal.FreeHGlobal(block.data);}
                    } catch(Win32Exception){} catch(InvalidOperationException){}
                }
            }
            return false;
        }

        internal static void Listen(Desk desk)
        {
            var h=new WindowInteropHelper(desk.View).Handle;
            var source=HwndSource.FromHwnd(h);
            source.AddHook(delegate(IntPtr window,int msg,IntPtr wParam,IntPtr lParam,ref bool handled) {
                if(msg!=CopyData || lParam==IntPtr.Zero)return IntPtr.Zero;
                var block=(Payload)Marshal.PtrToStructure(lParam,typeof(Payload));
                if(block.kind!=new IntPtr(1501) || block.size<=0 || block.size>32768 || block.size%2!=0 || block.data==IntPtr.Zero)return IntPtr.Zero;
                string text=Marshal.PtrToStringUni(block.data,block.size/2);
                BrowserLink page=BrowserLink.Parse(new[]{text});
                if(page==null)return IntPtr.Zero;
                desk.View.Dispatcher.BeginInvoke(new Action(()=>desk.Receive(page)));
                handled=true;
                return new IntPtr(1);
            });
            SetProp(h,Tag,new IntPtr(1));
        }
    }

    internal sealed class Desk
    {
        public readonly Window View;
        readonly string preferences, tools;
        readonly TextBox source, start, end;
        readonly TextBlock status, destination, goText;
        readonly RadioButton video, audio, link, file;
        readonly RadioButton[] quality = new RadioButton[4];
        readonly CheckBox trim;
        readonly Button go;
        readonly System.Windows.Media.Geometry linkIcon;
        static readonly Brush Accent = Paint("#79F2C2"), Ink = Paint("#0C2821"), Muted = Paint("#A3AEBD"), Error = Paint("#FFA59E");
        static readonly int[][] Choices = { new [] { 720, 1080, 2160, 0 }, new [] { 128, 192, 256, 320 } };
        static readonly string[][] Labels = { new [] { "720p", "1080p", "4K", "Original" }, new [] { "128 kbps", "192 kbps", "256 kbps", "320 kbps" }};
        static readonly string[] VideoHints = { "Up to 720p", "Up to 1080p", "Up to 2160p", "Highest available resolution" };
        static readonly string[] AudioHints = { "Compact file", "Good for speech and music", "High bitrate", "Largest MP3 file" };
        readonly int[] indices = { 1, 1 };
        bool online = true, changing, closeAfter;
        string linkText = "", fileText = "", saved;
        string normalDestination;
        MusicPlaylistLink musicLink;
        int mode;
        double heightBeforeTrim, heightWithTrim;
        CancellationTokenSource cancel;
        BatchDialog batch;
        BrowserLink pending;
        const string DefaultMessage = "Use media you own or have permission to download.";

        public T Find<T>(string name) where T : class { return (T)View.FindName(name); }
        static SolidColorBrush Paint(string hex)
        {
            var result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            result.Freeze();
            return result;
        }

        public Desk(string settingsPath, string toolsPath)
        {
            preferences = settingsPath;
            tools = toolsPath;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cutroom.Main.xaml"))
                View = (Window)XamlReader.Load(s);
            View.DataContext = this;
            View.Height = Math.Min(View.Height, Math.Max(View.MinHeight, SystemParameters.WorkArea.Height - 16));
            View.Width = Math.Min(View.Width, Math.Max(View.MinWidth, SystemParameters.WorkArea.Width - 16));
            View.TaskbarItemInfo = new TaskbarItemInfo();
            source = Find<TextBox>("Source");
            start = Find<TextBox>("StartTime");
            end = Find<TextBox>("EndTime");
            linkIcon = Find<Shape.Path>("SourceIcon").Data;
            status = Find<TextBlock>("Status");
            destination = Find<TextBlock>("Destination");
            goText = Find<TextBlock>("GoText");
            video = Find<RadioButton>("Video");
            audio = Find<RadioButton>("Audio");
            link = Find<RadioButton>("LinkMode");
            file = Find<RadioButton>("FileMode");
            trim = Find<CheckBox>("Trim");
            go = Find<Button>("Go");
            for (int i = 0; i < 4; i++) quality[i] = Find<RadioButton>("Q" + i);
            DrawWave(Find<Canvas>("Wave"));
            LoadSettings();
            audio.IsChecked = mode == 1;
            video.IsChecked = mode == 0;
            SetFormat();
            video.Checked += delegate { SetFormat(); };
            audio.Checked += delegate { SetFormat(); };
            foreach (var item in quality) item.Checked += delegate {
                if (!changing) {
                    indices[mode] = Array.FindIndex(quality, q => q.IsChecked == true);
                    ResetStatus();
                }
            };
            link.Checked += delegate { SwitchSource(true); };
            file.Checked += delegate { SwitchSource(false); };
            source.TextChanged += delegate { RestoreDestination(); ResetStatus(); IdentifySite(); };
            start.TextChanged += delegate { ResetStatus(); };
            end.TextChanged += delegate { ResetStatus(); };
            trim.Checked += delegate { ToggleTrim(true); };
            trim.Unchecked += delegate { ToggleTrim(false); };
            Find<Button>("Minimize").Click += delegate { View.WindowState = WindowState.Minimized; };
            Find<Button>("Maximize").Click += delegate { View.WindowState = View.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
            Find<Button>("Exit").Click += delegate { View.Close(); };
            View.StateChanged += delegate
            {
                if (View.WindowState == WindowState.Minimized) return;
                bool large = View.WindowState == WindowState.Maximized;
                Find<Grid>("Shell").Margin = new Thickness(large ? 8 : 0);
                var max = Find<Button>("Maximize");
                max.Content = large ? "\uE923" : "\uE922";
                max.ToolTip = large ? "Restore" : "Maximize";
                AutomationProperties.SetName(max, max.ToolTip.ToString());
            };
            Find<Button>("Paste").Click += delegate { Paste(); };
            Find<Button>("Browse").Click += delegate { Browse(); };
            Find<Button>("Change").Click += delegate { ChangeFolder(); };
            Find<Button>("Reveal").Click += delegate { Reveal(); };
            Find<Button>("Help").Click += delegate { ShowHelp(); };
            Find<Button>("Collections").Click += delegate { ShowBatch(); };
            Find<Button>("PlaylistReview").Click += delegate { ShowPlaylistReview(); };
            Find<Button>("WatchVideo").Click += delegate { WatchNow.Show(View, source.Text); };
            Find<Button>("KeepLocal").Click += delegate {
                if (normalDestination == null) ChangeFolder(true);
                else { RestoreDestination(); ResetStatus(); }
            };
            Find<Button>("PendingLink").Click += delegate {
                if(pending==null || cancel!=null || (batch!=null && batch.Busy))return;
                if(batch!=null)batch.Back();
                DisplayBrowserLink(pending);
            };
            Find<Button>("SignIn").Click += delegate { if (online && cancel == null) StartOrCancel(true); };
            go.Click += delegate { StartOrCancel(); };
            View.PreviewKeyDown += Key;
            View.PreviewDragOver += Drag;
            View.PreviewDragLeave += delegate { Find<Border>("DropHint").Visibility = Visibility.Collapsed; };
            View.PreviewDrop += Drop;
            View.Closing += Closing;
            View.Loaded += delegate { if(batch==null)source.Focus(); };
        }

        static void DrawWave(Canvas canvas)
        {
            // A decorative waveform. Its envelope is drawn at the display resolution.
            var random = new Random(412);
            var green = Color.FromRgb(110,240,194);
            var blue = Color.FromRgb(103,192,230);
            var violet = Color.FromRgb(179,149,246);
            for (int i = 0; i < 99; i++)
            {
                double t = i / 98.0;
                double strength = 0.07 + 0.32 * Bell(t, .16, .048) + .62 * Bell(t, .31, .071)
                    + .25 * Bell(t, .45, .03) + .97 * Bell(t, .585, .083) + .4 * Bell(t, .749, .059)
                    + .65 * Bell(t, .855, .045) + .14 * Bell(t, .965, .026);
                double h = Math.Max(2.6, 78 * strength * (.37 + random.NextDouble() * .63));
                Color c = t < .61 ? Blend(green, blue, Math.Pow(t/.61,2.3)) : Blend(blue, violet, (t-.61)/.39);
                var bar = new Shape.Rectangle {
                    Width = 2.6, Height = h, RadiusX = 1.3, RadiusY = 1.3,
                    Fill = new SolidColorBrush(c), Opacity = Math.Min(1, t*5+.1) * Math.Min(1,(1-t)*6+.22)
                };
                Canvas.SetLeft(bar, i * 4);
                Canvas.SetTop(bar, 41 - h/2);
                canvas.Children.Add(bar);
            }
        }

        static double Bell(double t, double center, double width) { return Math.Exp(-Math.Pow((t-center)/width,2)); }
        static Color Blend(Color a, Color b, double n)
        {
            return Color.FromRgb((byte)(a.R+(b.R-a.R)*n), (byte)(a.G+(b.G-a.G)*n), (byte)(a.B+(b.B-a.B)*n));
        }

        void LoadSettings()
        {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (String.IsNullOrEmpty(root)) root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
            destination.Text = Path.Combine(root, "RipStream");
            try
            {
                if (!String.IsNullOrEmpty(preferences) && File.Exists(preferences))
                {
                    string[] rows = File.ReadAllLines(preferences);
                    if (rows.Length == 4)
                    {
                        if (Path.IsPathRooted(rows[0]) && !rows[0].Contains("\"")) destination.Text = Path.GetFullPath(rows[0]);
                        mode = rows[1] == "1" ? 1 : 0;
                        int index;
                        for (int m = 0; m < 2; m++)
                            if (int.TryParse(rows[m+2], out index) && index >= 0 && index < 4) indices[m] = index;
                    }
                }
            }
            catch (Exception) { /* Keep default settings if the file isn't usable. */ }
            destination.ToolTip = destination.Text;
        }

        void SaveSettings()
        {
            if (String.IsNullOrEmpty(preferences)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(preferences));
                File.WriteAllLines(preferences, new[] { normalDestination ?? destination.Text, mode.ToString(), indices[0].ToString(), indices[1].ToString() });
            }
            catch (Exception) { /* A read-only profile must not prevent a conversion. */ }
        }

        void SetFormat()
        {
            changing = true;
            mode = audio.IsChecked == true ? 1 : 0;
            for (int i = 0; i < 4; i++)
            {
                quality[i].Content = Labels[mode][i];
                quality[i].ToolTip = mode == 0 ? VideoHints[i] : AudioHints[i];
            }
            quality[indices[mode]].IsChecked = true;
            Find<TextBlock>("QualityLabel").Text = mode == 0 ? "Video quality" : "Audio bitrate";
            UpdateGoLabel();
            changing = false;
            ResetStatus();
        }

        internal void OpenLink(BrowserLink incoming)
        {
            // Browser input can only populate the same fields as a paste action.
            // No network access, credentials or output options come from this URI.
            source.Text=incoming.Url;
            source.CaretIndex=source.Text.Length;
            if(incoming.Batch) ShowBatch();
            else Message("Link from browser. Review the format and save folder before converting.", Accent);
        }

        internal void Receive(BrowserLink incoming)
        {
            if(!View.IsVisible)return;
            if(View.WindowState==WindowState.Minimized)View.WindowState=WindowState.Normal;
            View.Activate();
            if(cancel!=null || batch!=null || View.OwnedWindows.Count>0 || (!incoming.Batch && source.Text.Length>0)) {
                pending=incoming;
                var action=Find<Button>("PendingLink");
                action.ToolTip="After the current job, click to replace this page with "+incoming.Url;
                action.Visibility=Visibility.Visible;
                return;
            }
            DisplayBrowserLink(incoming);
        }

        void DisplayBrowserLink(BrowserLink incoming)
        {
            pending=null;
            Find<Button>("PendingLink").Visibility=Visibility.Collapsed;
            if(incoming.Batch)ShowBatch(incoming.Url);
            else { link.IsChecked=true; OpenLink(incoming); }
        }

        void ShowPlaylistReview()
        {
            if (cancel != null || batch != null) return;
            try
            {
                string folder = Path.GetDirectoryName(preferences);
                var review = new PlaylistReviewDialog(View, folder, musicLink);
                review.View.ShowDialog();
                if (review.Exports != null && review.Exports.Length > 0)
                    ShowBatch(exports: review.Exports);
            }
            catch (Exception ex)
            {
                Message("Couldn’t open playlist review. " + ex.GetBaseException().Message, Error);
            }
        }

        void ShowBatch(string incoming=null,ReviewExport[] exports=null)
        {
            if (cancel!=null || batch!=null) return;
            var page=new BatchDialog(View,normalDestination ?? destination.Text,tools,incoming??(online?source.Text:linkText));
            if (exports != null) page.ShowLocalExports(exports);
            batch=page;
            var host=Find<ContentControl>("BatchHost");
            var screen=Find<ScrollViewer>("BatchScroll");
            var main=Find<ScrollViewer>("Scroll");
            page.Back=delegate {
                if(batch!=page || page.Busy)return;
                batch=null;
                screen.Visibility=Visibility.Collapsed;
                host.Content=null;
                main.Visibility=Visibility.Visible;
                Find<Button>(exports == null ? "Collections" : "PlaylistReview").Focus();
            };
            main.Visibility=Visibility.Collapsed;
            host.Content=page.Panel;
            screen.Visibility=Visibility.Visible;
            screen.ScrollToTop();
        }

        void IdentifySite()
        {
            var info = online ? SocialLink.Parse(source.Text) : null;
            var batch=online ? CollectionLink.Parse(source.Text) : null;
            musicLink = online ? MusicPlaylist.ParseLink(source.Text) : null;
            Find<TextBlock>("SiteName").Text = musicLink != null ? musicLink.Provider : info!=null ? info.Site : batch!=null ? batch.Kind : "";
            Find<Border>("SitePill").Visibility = info==null && batch==null && musicLink==null ? Visibility.Collapsed : Visibility.Visible;
            Find<Button>("WatchVideo").Visibility = online && MediaNames.YouTube(source.Text) != null ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("SignIn").Visibility = online && musicLink == null && (batch == null || info != null) ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("KeepLocal").Visibility = !online && !String.IsNullOrWhiteSpace(source.Text) ? Visibility.Visible : Visibility.Collapsed;
            UpdateGoLabel();
            if (musicLink != null)
                Message("Review your " + musicLink.Provider + " playlist to open a saved copy or import its tracks.", Accent);
            if (batch!=null)
                Message(info==null ? "Choose Channels & playlists to preview this collection." : "Convert saves one video. Choose Channels & playlists for the full list.", Accent);
        }

        void SwitchSource(bool web)
        {
            if (online == web) return;
            RestoreDestination();
            if (online) linkText = source.Text; else fileText = source.Text;
            online = web;
            source.Text = web ? linkText : fileText;
            source.Tag = web ? "Video link or Spotify / Apple Music playlist" : "Drop a file here or browse this PC";
            AutomationProperties.SetName(source, web ? "Video or music playlist link" : "Local media file");
            ResetStatus();
            IdentifySite();
            Find<Button>("Paste").Visibility = web ? Visibility.Visible : Visibility.Collapsed;
            Find<Button>("Browse").Visibility = web ? Visibility.Collapsed : Visibility.Visible;
            Find<Shape.Path>("SourceIcon").Data = web ? linkIcon : Geometry.Parse("M5,2 H14 L20,8 V22 H5 Z M14,2 V8 H20 M9,13 H16 M9,17 H14");
            source.Focus();
            source.SelectAll();
        }

        void ToggleTrim(bool on)
        {
            Find<Grid>("Times").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (View.WindowState == WindowState.Normal)
            {
                if (on) {
                    heightBeforeTrim = View.Height;
                    heightWithTrim = Math.Max(View.Height, Math.Min(793, SystemParameters.WorkArea.Bottom - (Double.IsNaN(View.Top) ? 0 : View.Top) - 6));
                    View.Height = heightWithTrim;
                }
                else if (heightBeforeTrim > 0 && Math.Abs(View.Height - heightWithTrim) < 1) View.Height = heightBeforeTrim;
            }
            ResetStatus();
            if (on) start.Focus();
        }

        void Key(object sender, KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.F1) { ShowHelp(); e.Handled = true; }
            else if (batch!=null) { batch.OnKey(e); return; }
            else if (e.Key == System.Windows.Input.Key.Escape && cancel != null) { RequestStop(); e.Handled = true; }
            else if (cancel == null && e.Key == System.Windows.Input.Key.Enter && (Keyboard.FocusedElement is TextBox || Keyboard.Modifiers == ModifierKeys.Control))
            { StartOrCancel(); e.Handled = true; }
            else if (cancel == null && e.Key == System.Windows.Input.Key.O && Keyboard.Modifiers == ModifierKeys.Control)
            { Browse(); e.Handled = true; }
            else if (cancel == null && e.Key == System.Windows.Input.Key.L && Keyboard.Modifiers == ModifierKeys.Control)
            { link.IsChecked = true; source.Focus(); source.SelectAll(); e.Handled = true; }
        }

        void Paste()
        {
            try
            {
                string value = Clipboard.GetText().Trim();
                if (value.Length == 0) { Message("Copy a video link first, then click Paste.", Error); return; }
                source.Text = value;
                source.Focus();
                source.CaretIndex = value.Length;
                if (musicLink == null && SocialLink.Parse(value) == null && CollectionLink.Parse(value)==null) Message(SocialLink.Invalid, Error);
            }
            catch (System.Runtime.InteropServices.ExternalException) { Message("Can’t read the clipboard. Try Ctrl+V.", Error); }
        }

        void Browse()
        {
            var pick = new OpenFileDialog {
                Title = "Choose a video or audio file", CheckFileExists = true, Multiselect = false,
                Filter = "Video and audio|*.mp4;*.mov;*.webm;*.mkv;*.m4v;*.avi;*.mts;*.m2ts;*.ts;*.wmv;*.flv;*.mpg;*.mpeg;*.3gp;*.wav;*.flac;*.aac;*.m4a;*.mp3;*.ogg;*.opus;*.aif;*.aiff;*.wma|All files|*.*"
            };
            if (pick.ShowDialog(View) == true) AcceptFile(pick.FileName);
        }

        void AcceptFile(string filename)
        {
            file.IsChecked = true;
            source.Text = filename;
            source.CaretIndex = filename.Length;
            string ext = Path.GetExtension(filename).ToLowerInvariant();
            if (Array.IndexOf(new[] {".wav",".flac",".aac",".m4a",".mp3",".ogg",".opus",".aif",".aiff",".wma"},ext) >= 0)
                audio.IsChecked = true;
        }

        void Drag(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            bool allow = cancel == null && batch==null;
            e.Effects = allow ? DragDropEffects.Copy : DragDropEffects.None;
            Find<Border>("DropHint").Visibility = allow ? Visibility.Visible : Visibility.Collapsed;
            e.Handled = true;
        }

        void Drop(object sender, DragEventArgs e)
        {
            Find<Border>("DropHint").Visibility = Visibility.Collapsed;
            if (batch!=null || cancel != null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Handled = true;
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (paths == null || paths.Length != 1 || !File.Exists(paths[0]))
            { Message("Drop one video or audio file at a time.", Error); return; }
            AcceptFile(paths[0]);
        }

        void RestoreDestination()
        {
            if (normalDestination == null) return;
            destination.Text = normalDestination;
            destination.ToolTip = normalDestination;
            normalDestination = null;
            Find<TextBlock>("SaveLabel").Text = "Save to";
            Find<Button>("KeepLocal").Content = "Keep in Jellyfin…";
            UpdateGoLabel();
        }

        internal void SetJellyfinDestination(string folder)
        {
            if (online || cancel != null || batch != null) return;
            ReviewExport.CheckFile(source.Text.Trim().Trim('"'));
            string selected = ReviewExport.CheckFolder(folder);
            if (normalDestination == null) normalDestination = destination.Text;
            destination.Text = selected;
            destination.ToolTip = selected;
            Find<TextBlock>("SaveLabel").Text = "Jellyfin staging folder";
            Find<Button>("KeepLocal").Content = "Use normal folder";
            UpdateGoLabel();
            saved = null;
            Message("Export a local copy here for Jellyfin to scan. Check the format and folder first.", Accent);
        }

        void ChangeFolder(bool forJellyfin = false)
        {
            try
            {
                string folder = FolderPicker.Pick(View, destination.Text);
                if (String.IsNullOrWhiteSpace(folder)) return;
                if (forJellyfin || normalDestination != null) { SetJellyfinDestination(folder); return; }
                destination.Text = folder;
                destination.ToolTip = folder;
                SaveSettings();
                ResetStatus();
            }
            catch (InvalidOperationException ex) { Message(ex.Message, Error); }
            catch (Exception) { Message("Couldn’t choose that folder. Try another location.", Error); }
        }

        void Reveal()
        {
            try
            {
                string folder = destination.Text;
                Directory.CreateDirectory(folder);
                string args = saved != null && File.Exists(saved) ? "/select,\"" + saved + "\"" : "\"" + folder + "\"";
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), args) { UseShellExecute=false });
            }
            catch (Exception) { Message("Couldn’t open the folder. Check that you have access to it.", Error); }
        }

        void Message(string text, Brush color)
        {
            status.Text = text;
            status.Foreground = color;
            status.ToolTip = saved == null ? null : saved;
            Find<TextBlock>("RevealText").Text = saved == null ? "Open folder" : "Show file";
            AutomationProperties.SetName(Find<Button>("Reveal"), saved == null ? "Open output folder" : "Show file in Explorer");
            if (View.IsLoaded && text != DefaultMessage)
                View.Dispatcher.BeginInvoke(new Action(() => status.BringIntoView()));
        }

        void ResetStatus()
        {
            saved = null;
            Message(DefaultMessage, Muted);
        }

        void UpdateGoLabel()
        {
            string format = mode == 0 ? "MP4" : "MP3";
            goText.Text = cancel != null ? "Cancel" : musicLink != null ? "Review " + musicLink.Provider + " playlist" :
                normalDestination != null ? "Export " + format + " for Jellyfin" : "Convert to " + format;
            AutomationProperties.SetName(go, goText.Text);
        }

        void SetBusy(bool busy)
        {
            var form = Find<StackPanel>("Form");
            form.IsEnabled = !busy;
            form.Opacity = busy ? .66 : 1;
            go.IsEnabled = true;
            go.Background = busy ? Paint("#37414E") : Accent;
            go.Foreground = busy ? Brushes.White : Ink;
            UpdateGoLabel();
            Find<Shape.Path>("GoIcon").Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            Find<Grid>("Rest").Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            Find<StackPanel>("Running").Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            if (!busy) {
                View.TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;
                Find<ProgressBar>("Bar").IsIndeterminate = false;
            }
            else
            {
                Report("Preparing…",-1);
                View.Dispatcher.BeginInvoke(new Action(() => Find<StackPanel>("Running").BringIntoView()));
            }
        }

        void Report(string text, double progress)
        {
            var bar = Find<ProgressBar>("Bar");
            bar.IsIndeterminate = progress < 0;
            bar.Value = Math.Max(0, Math.Min(100,progress));
            Find<TextBlock>("Phase").Text = text;
            Find<TextBlock>("Percent").Text = progress < 0 ? "" : Math.Floor(bar.Value).ToString("0") + "%";
            View.TaskbarItemInfo.ProgressState = progress < 0 ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;
            View.TaskbarItemInfo.ProgressValue = bar.Value / 100;
        }

        void RequestStop()
        {
            if (cancel == null) return;
            cancel.Cancel();
            go.IsEnabled = false;
            Report("Canceling and removing temporary files…", -1);
        }

        async void StartOrCancel(bool withLogin = false)
        {
            if (cancel != null) { RequestStop(); return; }
            if (musicLink != null) { ShowPlaylistReview(); return; }
            ResetStatus();
            Request request;
            try
            {
                request = new Request {
                    Online = online, Source = online ? source.Text.Trim() : source.Text.Trim().Trim('"'),
                    Folder = destination.Text, Mp3 = mode == 1, Quality = Choices[mode][indices[mode]],
                    JellyfinLocal = normalDestination != null,
                    Start = trim.IsChecked == true ? Request.ReadTime(start.Text) ?? 0 : 0,
                    End = trim.IsChecked == true ? Request.ReadTime(end.Text) : null
                };
            }
            catch (InvalidOperationException ex) { Message(ex.Message, Error); return; }
            if (online && SocialLink.Parse(request.Source) == null)
            {
                if (CollectionLink.Parse(request.Source)!=null)
                {
                    ShowBatch();
                    return;
                }
                Message(SocialLink.Invalid, Error);
                source.Focus();
                source.SelectAll();
                return;
            }
            if (!online && String.IsNullOrEmpty(request.Source)) { Browse(); return; }
            if (request.End.HasValue && request.End.Value <= request.Start)
            {
                Message("End time must come after the start time.", Error);
                return;
            }
            if (withLogin)
            {
                if (!online) return;
                try
                {
                    var prompt = new SignInDialog(View,SocialLink.Parse(request.Source),request.Format);
                    request.Login = prompt.Ask();
                    if (request.Login == null)
                    {
                        if (prompt.CleanupPending) PendingCleanup();
                        else Message("Sign-in canceled. No conversion started.", Muted);
                        return;
                    }
                }
                catch (Exception) { Message("Couldn’t open sign-in. Your normal conversion options are still available.", Error); return; }
            }
            SaveSettings();
            var token = cancel = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                var task = new Conversion(request, token.Token, (text, n) =>
                {
                    View.Dispatcher.BeginInvoke(new Action(() => {
                        if (cancel == token && !token.IsCancellationRequested) Report(text,n);
                    }));
                }, tools);
                saved = await Task.Run(() => {
                    try { return task.Run(); }
                    finally { if (request.Login != null) request.Login.Dispose(); }
                });
                string name = Path.GetFileName(saved);
                if (name.Length > 51) name = name.Substring(0,41).TrimEnd() + "…" + Path.GetExtension(name);
                Message((request.JellyfinLocal ? "Staged for Jellyfin  " : "Saved  ") + name, Accent);
            }
            catch (OperationCanceledException) { Message("Conversion canceled.", Muted); }
            catch (InvalidOperationException ex) { Message(ex.Message, Error); }
            catch (PathTooLongException) { Message("The path is too long. Choose a shorter folder or file name.", Error); }
            catch (UnauthorizedAccessException) { Message("Can’t write to this location. Choose a different folder.", Error); }
            catch (IOException e) {
                Message((e.HResult & 65535) == 112 || e.Message.Contains("disk space") ?
                    "Not enough disk space. Try a different folder." : "Couldn’t read or save the file. Check your folders and free disk space.", Error);
            }
            catch (Win32Exception) { Message("Couldn’t start a conversion tool. Check the tools folder beside RipStream.exe.", Error); }
            catch (Exception) { Message("Conversion failed. Check the source and try a different folder.", Error); }
            finally
            {
                cancel = null;
                token.Dispose();
                SetBusy(false);
                if (request.Login != null)
                {
                    request.Login.Dispose();
                    if (request.Login.CleanupPending) PendingCleanup();
                }
                if (closeAfter) View.Close();
            }
        }

        void PendingCleanup()
        {
            MessageBox.Show(View, "Close the separate Firefox window to clear the temporary sign-in. If it’s already closed, restart RipStream to retry cleanup. Until then the temporary profile may remain on this PC.", "RipStream", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        void Closing(object sender, CancelEventArgs args)
        {
            if(batch!=null && !batch.AllowClose()) {args.Cancel=true;return;}
            if (cancel != null)
            {
                args.Cancel = true;
                if (closeAfter || MessageBox.Show(View, "Cancel the conversion and close RipStream?", "RipStream",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    if (cancel == null) { args.Cancel = false; SaveSettings(); return; }
                    closeAfter = true;
                    RequestStop();
                }
                return;
            }
            SaveSettings();
        }

        void ShowHelp()
        {
            var stack = new StackPanel { Margin = new Thickness(28,22,28,22) };
            var help = new Window {
                Owner = View, Title = "Using RipStream", ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Width = Math.Min(530, View.ActualWidth), SizeToContent = SizeToContent.Height,
                MaxHeight = SystemParameters.WorkArea.Height - 20, Background = View.Background,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Foreground = Brushes.White,
                Content = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            Action<string,string> section = (label, text) => {
                stack.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, FontSize=16, Foreground=Accent });
                stack.Children.Add(new TextBlock { Text=text, FontSize=14, Foreground=Paint("#D5DBE5"),
                    TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,5,0,16), LineHeight=21 });
            };
            section("Choose one source", "Paste a link from " + SocialLink.Platforms + ", or drop a file onto RipStream. Use videos you own or have permission to download.");
            section("Browser extension", "The Open in RipStream extension can send links to this PC through the cutroom:// address type. Any site can ask to open a supported link. Review it here before starting a preview or download. Sign-in stays separate.");
            var browser = new Button { Name="LinkHandling", HorizontalAlignment=HorizontalAlignment.Left,
                Style=(Style)View.FindResource(typeof(Button)), Margin=new Thickness(0,0,0,18) };
            Action state=delegate {
                string result=BrowserRegistration.Status();
                browser.IsEnabled=result=="On" || result=="Off";
                browser.Content=result=="On"?"Disable browser links":result=="Off"?"Enable browser links":"Browser links unavailable";
            };
            state();
            browser.Click+=delegate {
                try {
                    if(BrowserRegistration.Status()=="On")BrowserRegistration.Disable();
                    else BrowserRegistration.Enable();
                } catch(Exception){MessageBox.Show(help,"Couldn’t change this Windows setting. You can still use Copy link in the extension.","RipStream");}
                state();
            };
            stack.Children.Add(browser);
            section("Video links", "Choose one public video, Reel, Short or video post. The site name confirms the link format. RipStream checks access when you convert. If a share link fails, open the video and paste its full address. For multi-video posts, RipStream requests the first item.");
            section("Channels & playlists", "Paste a public link and choose Preview. Select the recordings you want to save. Private and account-restricted items are unavailable. Use the same folder and format to skip finished files.");
            section("Playlist review", "Paste a Spotify or Apple Music link to resume a local copy or import your track list. Find videos sends song titles and artists to MusicBrainz to look for YouTube links. You can also search in your browser. Accept or skip each match. Attach local recordings you have permission to convert, then review the MP3 queue and ordered M3U8 playlist.");
            section("Watch now and Keep in Jellyfin", "Watch now opens YouTube for playback. Use Open on YouTube if playback is restricted. To keep a recording, choose Local file or review your attached tracks, select Keep in Jellyfin and choose a local staging folder. Check the output and click Export. Jellyfin can index the files when its library has access to that folder.");
            section("Choose an output", "Single videos use H.264 MP4 with AAC sound when present. Select a resolution cap or Original for the highest available resolution. MP3 saves stereo audio. Both single-file formats are re-encoded.");
            section("Keep only a section", "Turn on Trim clip. Enter 1:15 and 2:00 to keep 45 seconds. Leave the end blank to keep the rest. Online videos download in full before trimming.");
            section("Sign in for one video", "Try Convert first. If a site requires an account, set your options and choose Sign in & convert. Sign in on the site in a separate Firefox window, close that window and confirm. Only that temporary session is used. Signing in doesn’t guarantee access. If needed, save your own copy on the site and choose Local file.");
            section("Shortcuts", "Ctrl+L selects the link. Ctrl+O opens a local file. Ctrl+Enter converts. Esc cancels a conversion.");
            var done = new Button { Content="Done", IsCancel=true, IsDefault=true, HorizontalAlignment=HorizontalAlignment.Right,
                Width=100, Style=(Style)View.FindResource(typeof(Button)), Background=Accent, Foreground=Ink };
            done.Click += delegate { help.Close(); };
            stack.Children.Add(done);
            help.ShowDialog();
        }
    }
}


