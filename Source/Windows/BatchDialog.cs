using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Cutroom
{
    internal sealed class BatchDialog
    {
        internal readonly Window View;
        internal readonly Grid Panel;
        internal Action Back;
        internal bool Busy { get {return active!=null;} }
        readonly string tools;
        readonly TextBox source;
        readonly Button start,scan;
        readonly ListBox list;
        readonly CheckBox all;
        readonly RadioButton audio, compatible;
        readonly ProgressBar progress;
        BatchIndex index;
        string parent,destination;
        CancellationTokenSource active;
        LoginSession account;
        readonly System.Windows.Threading.DispatcherTimer expiry=new System.Windows.Threading.DispatcherTimer {
            Interval=TimeSpan.FromMinutes(15)
        };
        bool groupChange,closeAfter;
        int selected,eligible;
        bool Local { get { return index!=null && index.Local; } }
        bool NeedsAccount { get { return index!=null && index.Login!=null && account!=index.Login; } }
        readonly bool[] preference = {false,false};
        const string PreviewHint="Preview public videos while signed out. You choose what to download.";
        const string SignInHint="Use your account for one preview and one download of the videos you choose.";

        T Find<T>(string id) where T:class { return (T)Panel.FindName(id); }
        Button ActionButton(string name) { return Find<Button>(name); }
        TextBlock Label(string id) { return Find<TextBlock>(id); }

        public BatchDialog(Window owner,string directory,string toolFolder,string initial)
        {
            tools = toolFolder;
            parent=directory;
            View=owner;
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Cutroom.Batch.xaml"))
                Panel=(Grid)XamlReader.Load(stream);
            Panel.DataContext=this;
            source=Find<TextBox>("BatchSource");
            start=ActionButton("StartBatch");
            scan=ActionButton("Scan");
            all=Find<CheckBox>("PickAll");
            audio=Find<RadioButton>("BatchAudio");
            compatible=Find<RadioButton>("Compatible");
            list=Find<ListBox>("Rows");
            progress=Find<ProgressBar>("BatchBar");
            ActionButton("CloseBatch").Click+=delegate{ if(!Busy && Back!=null)Back(); };
            ActionButton("PasteBatch").Click+=delegate{
                try {
                    string text=Clipboard.GetText().Trim();
                    if (text.Length==0) {Say("Copy a channel or playlist link first.",true);return;}
                    source.Text=text; source.Focus(); source.CaretIndex=source.Text.Length;
                    if (CollectionLink.Parse(text)==null) Say("Paste a channel or playlist link. For one video, go back.",true);
                } catch (System.Runtime.InteropServices.ExternalException) { Say("Couldn’t paste. Try Ctrl+V.",true); }
            };
            source.TextChanged+=delegate{ Reset(); };
            scan.Click+=delegate{ Preview(); };
            ActionButton("SignInBatch").Click+=delegate{
                if (Busy || Local) return;
                if (account==null) Preview(true);
                else { Reset(); Say("Session ended."); }
            };
            expiry.Tick+=delegate{
                if (account!=null && !Busy) { Reset(); Say("The preview expired. Sign in again to continue."); }
            };
            start.Click+=delegate{ if (active!=null) Stop(); else Download(); };
            ActionButton("ChooseBatch").Click+=delegate{ ChooseParent(); };
            ActionButton("OpenBatch").Click+=delegate{
                try {
                    string path=Directory.Exists(destination) ? destination : parent;
                    Directory.CreateDirectory(path);
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                        "\"" + path + "\""){UseShellExecute=false});
                } catch(Exception) { Say("Couldn’t open this folder.",true); }
            };
            all.Click+=delegate{
                if (index==null || active!=null) return;
                bool value=all.IsChecked==true;
                groupChange=true;
                foreach(var item in index.Items) item.Selected=value;
                groupChange=false;
                selected=value?eligible:0;
                RefreshSelection();
            };
            audio.Checked+=delegate { ChangeKind(true); };
            Find<RadioButton>("BatchVideos").Checked+=delegate { ChangeKind(false); };
            compatible.Checked+=delegate { ChangeFormat(); };
            Find<RadioButton>("Keep").Checked+=delegate { ChangeFormat(); };
            Panel.Loaded+=delegate { FocusSource(); };
            ChangeFormat();
            source.Text = CollectionLink.Parse(initial)==null ? "" : initial;
            Reset();
        }

        internal void FocusSource() { if(!Busy){if(Local)list.Focus();else {source.Focus();source.SelectAll();}} }
        internal void OnKey(KeyEventArgs e)
        {
            if(e.Key==Key.Escape) {
                if(Busy) Stop(); else if(Back!=null)Back();
                e.Handled=true;
            } else if(e.Key==Key.Enter && source.IsKeyboardFocused && !Busy) {
                if (account==null) Preview(); else start.Focus();
                e.Handled=true;
            } else if(e.Key==Key.L && Keyboard.Modifiers==ModifierKeys.Control) {
                FocusSource(); e.Handled=true;
            }
        }
        internal bool AllowClose()
        {
            if(!Busy)return true;
            if(closeAfter)return false;
            if(MessageBox.Show(View,"Stop and close RipStream? You’ll keep any files already saved.",
                "RipStream",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes) {
                if(!Busy)return true;
                closeAfter=true;
                Stop();
            }
            return false;
        }
        void Say(string message,bool error=false)
        {
            var block=Label("BatchStatus");
            block.Text=message;
            block.ToolTip=message;
            block.Foreground=error ? new SolidColorBrush(Color.FromRgb(255,165,158)) : (Brush)View.FindResource("Muted");
        }

        void Reset()
        {
            Release();
            index=null;list.ItemsSource=null;eligible=selected=0;
            var link=CollectionLink.Parse(source.Text);
            Label("BatchSite").Text=link==null ? "" : link.Site+"  ·  "+link.Kind;
            scan.Content="Preview";
            Find<StackPanel>("Empty").Visibility=Visibility.Visible;
            Label("EmptyTitle").Text="Preview the list to choose what to save.";
            Label("EmptyHint").Visibility=Visibility.Collapsed;
            Label("ListTitle").Text="Videos";
            Label("ListTitle").ToolTip=null;
            RefreshFolder();
            RefreshSelection();
            Say("");
        }

        internal void Release()
        {
            expiry.Stop();
            ActionButton("SignInBatch").ToolTip=SignInHint;
            scan.ToolTip=PreviewHint;
            if (account==null) return;
            var prior=account;
            account=null;
            Label("LoginAction").Text="Sign in & preview";
            prior.Dispose();
            if (prior.CleanupPending && View.IsVisible) SignInDialog.PendingCleanup(View);
        }

        void ChooseParent()
        {
            if (Busy) return;
            try {
                var chosen=FolderPicker.Pick(View,Local && destination==null ? Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) : parent);
                if (String.IsNullOrWhiteSpace(chosen)) return;
                SetParent(chosen);
            } catch(InvalidOperationException ex) { Say(ex.Message,true); }
            catch(Exception) { Say("Choose a different save folder.",true); }
        }
        internal void SetParent(string folder)
        {
            if (Busy) return;
            parent=Local ? ReviewExport.CheckFolder(folder) : folder;
            RefreshFolder();
            ResetRows();
            ShowPreviewStatus();
        }

        void RefreshFolder()
        {
            try {
                if (Local) ReviewExport.CheckFolder(parent);
                destination=index==null ? parent : index.Folder(parent);
                if (Local) ReviewExport.CheckFolder(destination);
            }
            catch(PathTooLongException) { destination=null; }
            catch(InvalidOperationException) { destination=null; }
            Label("BatchFolder").Text = destination ?? (Local ? "Choose a local save folder" : "Choose a shorter save folder");
            Label("BatchFolder").ToolTip=destination;
            Label("Space").Text="";
            ActionButton("OpenBatch").IsEnabled=!Local || destination!=null;
            if (Local && destination==null) return;
            try {
                var drive = new DriveInfo(Path.GetPathRoot(parent));
                if (drive.IsReady) Label("Space").Text=(drive.AvailableFreeSpace/1073741824.0).ToString("N1")+" GB available";
            } catch(Exception) {}
        }

        BatchFormat Mode
        {
            get {
                if (Local) return BatchFormat.MP3;
                return audio.IsChecked==true ? (compatible.IsChecked==true?BatchFormat.MP3:BatchFormat.Audio)
                    : (compatible.IsChecked==true?BatchFormat.MP4:BatchFormat.Video);
            }
        }

        void ChangeKind(bool isAudio)
        {
            bool encode=preference[isAudio?1:0];
            Find<RadioButton>(encode?"Compatible":"Keep").IsChecked=true;
            ChangeFormat();
        }
        void ChangeFormat()
        {
            bool music=audio.IsChecked==true;
            preference[music?1:0]=compatible.IsChecked==true;
            compatible.Content=music?"MP3":"MP4 for editing";
            compatible.ToolTip=music
                ? "Convert each track to a 320 kbps stereo MP3. Videos without sound are skipped."
                : "Convert each video to MP4 at its original resolution, with H.264 video and AAC audio when available.";
            Find<RadioButton>("Keep").ToolTip=music
                ? "Keep the original audio, usually M4A or Opus."
                : "Save the highest quality video and audio as MP4 or MKV without re-encoding.";
            ResetRows();
            if (index!=null) ShowPreviewStatus();
        }
        void ResetRows()
        {
            if (index!=null) foreach(var item in index.Items) item.Reset();
            RefreshSelection();
        }

        void RefreshSelection()
        {
            Label("Count").Text=index==null?"":selected.ToString("N0")+" of "+index.Items.Count.ToString("N0")+" selected";
            all.IsChecked=eligible>0 && selected==eligible;
            all.IsEnabled=eligible>0 && active==null && !NeedsAccount;
            if (active!=null)return;
            start.IsEnabled=selected>0 && destination!=null && !NeedsAccount;
            bool music=audio.IsChecked==true;
            string quantity=selected==0 ? "" : selected.ToString("N0")+" ";
            start.Content=Local ? "Export "+quantity+"MP3"+(selected==1?"":"s") : "Download "+quantity+(music?"audio track":"video")+(selected==1?"":"s");
            start.ToolTip=Local ? "Save 320 kbps MP3s and an M3U8 playlist in track order."
                : "Save one file per video. RipStream skips files already saved in this folder in the same format.";
        }

        CancellationTokenSource Begin(bool scanning)
        {
            var op = active = new CancellationTokenSource();
            foreach(string key in new[]{"SourcePanel","Modes","ChooseBatch","CloseBatch"})
                Find<FrameworkElement>(key).IsEnabled=false;
            // Lock selection only. Disabling the ListBox applies a light system
            // background and prevents scrolling or reading item details.
            all.IsEnabled=false;
            progress.Visibility=Visibility.Visible;
            progress.Value=0;progress.IsIndeterminate=scanning;
            start.Content=scanning?"Cancel preview":Local?"Stop export":"Stop download";
            start.ToolTip=scanning ? null : "Keep any files already saved.";
            start.Background=new SolidColorBrush(Color.FromRgb(58,66,80));
            start.Foreground=Brushes.White;
            start.IsEnabled=true;
            return op;
        }
        void End()
        {
            active.Dispose();active=null;
            foreach(string key in new[]{"SourcePanel","Modes","ChooseBatch","CloseBatch"})
                Find<FrameworkElement>(key).IsEnabled=true;
            progress.Visibility=Visibility.Collapsed;progress.IsIndeterminate=false;
            start.Foreground=new SolidColorBrush(Color.FromRgb(12,40,33));
            start.Background=(Brush)View.FindResource("Mint");
            RefreshFolder();RefreshSelection();
            if(closeAfter)View.Close();
        }
        void Stop()
        {
            if(active==null)return;
            active.Cancel();start.IsEnabled=false;
            Say("Stopping…");
        }

        internal async void Preview(bool withAccount=false)
        {
            if (active!=null || Local)return;
            var link=CollectionLink.Parse(source.Text);
            if (link==null) {Say("Paste a channel or playlist link. Individual videos and automatic mixes don’t work here.",true);source.Focus();return;}
            Reset();
            if (withAccount)
            {
                try {
                    var prompt=new SignInDialog(View,link);
                    account=prompt.Ask();
                    if (prompt.CleanupPending) SignInDialog.PendingCleanup(View);
                    if (account==null) {
                        Say("Sign-in canceled.");
                        return;
                    }
                    Label("LoginAction").Text="End session";
                    ActionButton("SignInBatch").ToolTip="Close this preview and end RipStream’s access to your account.";
                }
                catch(Exception) { Release(); Say("Couldn’t start sign-in. Check your browser and try again.",true); return; }
            }
            var login=account;
            var pending=Begin(true);
            Label("EmptyTitle").Text="Loading videos from "+link.Site+"…";
            Label("EmptyHint").Visibility=Visibility.Visible;
            try {
                var found=await Task.Run(()=>BatchIndex.Scan(link,tools,pending.Token,count=>{
                    View.Dispatcher.BeginInvoke(new Action(()=>{
                        if(active==pending && !pending.IsCancellationRequested) Label("EmptyTitle").Text="Found "+count.ToString("N0")+(count==1?" video…":" videos…");
                    }));
                },login));
                pending.Token.ThrowIfCancellationRequested();
                ShowIndex(found);
                if (login!=null) expiry.Start();
            }
            catch(OperationCanceledException){ Reset(); Say("Preview canceled."); }
            catch(InvalidOperationException ex) { Reset(); Say(ex.Message,true); }
            catch(Exception) { Reset(); Say("Couldn’t load the videos. Check the link and your connection.",true); }
            finally { End(); }
        }

        internal void ShowLocalExports(ReviewExport[] exports)
        {
            if (Busy) throw new InvalidOperationException("Wait for this batch to finish.");
            var found=BatchIndex.FromLocal(exports);
            Label("PageTitle").Text="Export reviewed tracks";
            Find<FrameworkElement>("SourcePanel").Visibility=Visibility.Collapsed;
            Find<FrameworkElement>("Modes").Visibility=Visibility.Collapsed;
            ShowIndex(found);
        }

        internal void ShowIndex(BatchIndex found)
        {
            index=found;
            eligible=index.Items.Count(i=>i.Eligible);
            selected=index.Items.Count(i=>i.Selected);
            foreach(var item in index.Items)
            {
                var entry=item;
                entry.PropertyChanged+=delegate(object sender,PropertyChangedEventArgs e){
                    if(e.PropertyName!="Selected" || groupChange)return;
                    selected+=entry.Selected?1:-1;
                    RefreshSelection();
                };
            }
            list.ItemsSource=index.Items;
            if(index.Items.Count>0)list.ScrollIntoView(index.Items[0]);
            Find<StackPanel>("Empty").Visibility=Visibility.Collapsed;
            Label("ListTitle").Text=index.Title;
            Label("ListTitle").ToolTip=index.Title;
            scan.Content=account==null?"Refresh":"Preview signed out";
            scan.ToolTip=account==null?PreviewHint:"End this session and preview public videos while signed out.";
            RefreshFolder(); RefreshSelection();
            ShowPreviewStatus();
        }

        void ShowPreviewStatus()
        {
            if(index==null) { Say(""); return; }
            if(NeedsAccount) { Say("Sign in again to download more videos."); return; }
            string note=index.Items.Count>eligible ? (index.Items.Count-eligible)+" unavailable. " : "";
            if(index.Duplicates>0) note+=index.Duplicates+(index.Duplicates==1?" duplicate skipped. ":" duplicates skipped. ");
            if(Local) note+="Includes a playlist in track order.";
            else if(account!=null) note+=(index.Partial ? "Some videos may be missing. " : "")+
                "Start within 15 minutes. Access ends after this download.";
            else if(index.Partial) note+="Some videos may be missing. Refresh to try again.";
            else if(index.Items.Any(i=>i.Access=="Private" || i.Access=="Account" || i.Title.Equals("[Private video]",StringComparison.OrdinalIgnoreCase)))
                note+="Choose Sign in & preview to check for private videos.";
            Say(note.TrimEnd(),index.Partial);
        }

        async void Download()
        {
            if (index==null || active!=null || destination==null || selected==0 || NeedsAccount) return;
            expiry.Stop();
            var entries=index.Items.Where(i=>i.Selected && i.Eligible).ToArray();
            var mode=Mode;
            var path=destination;
            var data=index;
            var pending=Begin(false);
            foreach(var row in data.Items) if(row.Eligible)row.Set(row.Selected?"Queued":"—",row.Title);
            Say("Checking existing files…");
            try
            {
                var summary=await Task.Run(()=>BatchRun.Run(data,entries,path,mode,tools,pending.Token,
                    (item,n,state,detail,percent)=>{
                        View.Dispatcher.BeginInvoke(new Action(()=>{
                            if (active!=pending) return;
                            bool changed=item.Status!=state;
                            item.Set(state,detail);
                            if(changed && state=="Working")list.ScrollIntoView(item);
                            if (pending.IsCancellationRequested)return;
                            progress.Value=(n-(state=="Working"?1:0))*100.0/entries.Length;
                            string count=n.ToString("N0")+" of "+entries.Length.ToString("N0")+"  ·  ";
                            if(state=="Working") Say(count+detail+(percent<0?"":"  "+Math.Floor(percent)+"%")+"  ·  "+item.Title);
                            else Say(count+state+"  ·  "+item.Title);
                        }));
                    }));
                int unavailable = Local ? data.Items.Count - eligible : 0;
                bool partial = Local && (summary.Message != null || summary.Failed > 0 || unavailable > 0);
                string line=summary.Stopped?"Stopped. ":partial?"Incomplete. ":"";
                if (summary.Saved==0 && summary.Existing>0) line+=summary.Existing+" already saved";
                else {
                    line+=summary.Saved+(Local?" exported":" downloaded");
                    if (summary.Existing>0) line+=" · "+summary.Existing+" already saved";
                }
                if (summary.Failed>0) line+=" · "+summary.Failed+" failed";
                if (unavailable>0) line+=" · "+unavailable+" unavailable";
                line+=".";
                if (summary.Playlist!=null)
                    line+=(partial?" Partial playlist · ":" Playlist · ")+summary.Playlist+".";
                if (!String.IsNullOrWhiteSpace(summary.Message)) line+=" "+summary.Message;
                else if (summary.Failed>0) line+=" Hover over Failed for details.";
                if(account!=null) line+=" Session ended. Sign in again to download more.";
                else if(summary.Stopped || summary.Failed>0) line+=Local ? " Export again to retry." : " Download again to retry.";
                Say(line,partial || summary.Failed>0 || summary.Message!=null);
            }
            catch(PathTooLongException){Say("Choose a shorter destination folder.",true);}
            catch(UnauthorizedAccessException){Say("Can’t save here. Choose another folder.",true);}
            catch(IOException ex){Say(ex.Message,true);}
            catch(InvalidOperationException ex){Say(ex.Message,true);}
            catch(Exception){Say("The batch stopped. Check free space and the tools folder, then try again.",true);}
            finally
            {
                foreach (var item in entries) if (item.Status=="Queued" || item.Status=="Working")item.Reset();
                Release();
                End();
            }
        }
    }
}

