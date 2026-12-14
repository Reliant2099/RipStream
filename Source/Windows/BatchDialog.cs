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
        readonly bool[] preference = {false,false};
        const string Intro="Preview runs signed out. For your private or unlisted recordings, choose Sign in & preview.";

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
                    if (CollectionLink.Parse(text)==null) Say("Paste a public channel or playlist link, or use Video link for one video.",true);
                } catch (System.Runtime.InteropServices.ExternalException) { Say("Couldn’t read the clipboard. Try Ctrl+V.",true); }
            };
            source.TextChanged+=delegate{ Reset(); };
            scan.Click+=delegate{ Preview(); };
            ActionButton("SignInBatch").Click+=delegate{
                if(account==null) Preview(true);
                else { Reset();Say("Session ended. Preview a public link or sign in again."); }
            };
            expiry.Tick+=delegate{
                if (account!=null && active==null) { Reset(); Say("The preview session timed out. Sign in again to continue."); }
            };
            start.Click+=delegate{ if (active!=null) Stop(); else Download(); };
            ActionButton("ChooseBatch").Click+=delegate{
                try {
                    string chosen=FolderPicker.Pick(View,parent);
                    if (!String.IsNullOrWhiteSpace(chosen)) {
                        parent=chosen;
                        RefreshFolder();
                        ResetRows();
                        Say("A separate folder is created for each channel or playlist.");
                    }
                } catch(Exception) { Say("Choose a different save folder.",true); }
            };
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

        internal void FocusSource() { if(!Busy){source.Focus();source.SelectAll();} }
        internal void OnKey(KeyEventArgs e)
        {
            if(e.Key==Key.Escape) {
                if(Busy) Stop(); else if(Back!=null)Back();
                e.Handled=true;
            } else if(e.Key==Key.Enter && source.IsKeyboardFocused && !Busy) {
                if(account==null)Preview();else start.Focus();
                e.Handled=true;
            } else if(e.Key==Key.L && Keyboard.Modifiers==ModifierKeys.Control) {
                FocusSource(); e.Handled=true;
            }
        }
        internal bool AllowClose()
        {
            if(!Busy)return true;
            if(closeAfter)return false;
            if(MessageBox.Show(View,"Stop this job and close RipStream? Completed files will stay in the save folder.",
                "RipStream",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes) {
                if(!Busy)return true;
                closeAfter=true;
                Stop();
            }
            return false;
        }
        internal void Release() { EndAccount(); Back=null; }

        void Say(string message,bool error=false)
        {
            var block=Label("BatchStatus");
            block.Text=message;
            block.ToolTip=message;
            block.Foreground=error ? new SolidColorBrush(Color.FromRgb(255,165,158)) : (Brush)View.FindResource("Muted");
        }

        void Reset()
        {
            EndAccount();
            index=null;list.ItemsSource=null;eligible=selected=0;
            var link=CollectionLink.Parse(source.Text);
            Label("BatchSite").Text=link==null ? "" : link.Site+"  ·  "+link.Kind;
            scan.Content="Preview";
            Find<StackPanel>("Empty").Visibility=Visibility.Visible;
            Label("EmptyTitle").Text="Preview before downloading";
            Label("EmptyHint").Text="YouTube channels and playlists, Vimeo channels and showcases,\nand TikTok profiles and collections.";
            Label("ListTitle").Text="Recordings";
            Label("ListTitle").ToolTip=null;
            RefreshFolder();
            RefreshSelection();
            Say(Intro);
        }

        void EndAccount()
        {
            expiry.Stop();
            var prior=account;
            account=null;
            Label("LoginAction").Text="Sign in & preview";
            ActionButton("SignInBatch").ToolTip="Use a temporary Firefox sign-in for one preview and download";
            if(prior!=null) prior.Dispose();
        }

        bool NeedsAccount {get {return index!=null && index.Login!=null && account!=index.Login;}}

        void RefreshFolder()
        {
            try { destination=index==null ? parent : index.Folder(parent); }
            catch(PathTooLongException) { destination=null; }
            Label("BatchFolder").Text = destination ?? "Choose a shorter save folder";
            Label("BatchFolder").ToolTip=destination;
            Label("Space").Text="";
            try {
                var drive = new DriveInfo(Path.GetPathRoot(parent));
                if (drive.IsReady) Label("Space").Text=(drive.AvailableFreeSpace/1073741824.0).ToString("N1")+" GB available";
            } catch(Exception) {}
        }

        BatchFormat Mode
        {
            get {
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
            compatible.Content=music?"MP3 · 320 kbps":"MP4 for editing";
            Label("FormatHint").Text=Mode==BatchFormat.Video ?
                "Highest available resolution and sound, without re-encoding. Each title becomes an MP4 or MKV file."
                : Mode==BatchFormat.MP4 ?
                "One MP4 per title. Re-encodes at source resolution with H.264 video and AAC audio when present."
                : Mode==BatchFormat.Audio ?
                "One original audio stream per title, without re-encoding. Usually M4A or Opus."
                : "One stereo MP3 per title, encoded at 320 kbps. Recordings without sound are skipped.";
            ResetRows();
            if (index!=null) Say(NeedsAccount ? "Sign in and preview again to run another batch." : "Run again in the same folder and format to skip finished files.");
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
            all.IsEnabled=eligible>0 && active==null;
            if (active!=null)return;
            start.IsEnabled=selected>0 && destination!=null && !NeedsAccount;
            bool music=audio.IsChecked==true;
            string quantity=selected==0 ? "" : selected.ToString("N0")+" ";
            start.Content="Download "+quantity+(music?"audio track":"video")+(selected==1?"":"s");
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
            start.Content=scanning?"Cancel preview":"Stop download";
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
            Say("Stopping… Completed files will stay in the folder.");
        }

        internal async void Preview(bool withAccount=false)
        {
            if (active!=null)return;
            var link=CollectionLink.Parse(source.Text);
            if (link==null) {Say("Paste a channel or playlist link. Individual videos and automatic mixes don’t work here.",true);source.Focus();return;}
            Reset();
            if (withAccount)
            {
                try {
                    var prompt=new SignInDialog(View,link);
                    account=prompt.Ask();
                    if (account==null) {
                        Say(prompt.CleanupPending ? "Close the temporary Firefox window so RipStream can clean up." : "Sign-in canceled. No preview started.");
                        return;
                    }
                    Label("LoginAction").Text="End session";
                    ActionButton("SignInBatch").ToolTip="Remove this temporary profile and close the preview";
                }
                catch(Exception) { EndAccount();Say("Couldn’t start sign-in. Check Firefox and try again.",true);return; }
            }
            var pending=Begin(true);
            Label("EmptyTitle").Text="Reading "+link.Site+"…";
            Label("EmptyHint").Text="Large channels can take a few minutes.";
            Say("Looking up titles. Nothing will download until you choose Download.");
            try {
                var found=await Task.Run(()=>BatchIndex.Scan(link,tools,pending.Token,count=>{
                    View.Dispatcher.BeginInvoke(new Action(()=>{
                        if(active==pending && !pending.IsCancellationRequested) Label("EmptyTitle").Text="Found "+count.ToString("N0")+" recordings…";
                    }));
                },account));
                pending.Token.ThrowIfCancellationRequested();
                ShowIndex(found);
                if (account!=null) expiry.Start();
            }
            catch(OperationCanceledException){ Reset(); Say("Preview canceled."); }
            catch(InvalidOperationException ex) { Reset(); Say(ex.Message,true); }
            catch(Exception) { Reset(); Say("Couldn’t read this collection. Check the address, internet connection and tools folder.",true); }
            finally { End(); }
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
            scan.Content=account==null?"Refresh":"Public preview";
            RefreshFolder(); RefreshSelection();
            string counts=index.Items.Count>eligible ? (index.Items.Count-eligible)+" unavailable. " : "";
            if(index.Duplicates>0) counts+=index.Duplicates+" repeats removed. ";
            if(account!=null) {
                string note=index.Partial ? "The list may be incomplete. " : index.CheckedUploads ? "Also checked the channel’s uploads. " : "Account preview. ";
                Say(note+counts+"Review the titles. If anything is missing, check your account or try a private playlist link.",index.Partial);
            }
            else if(index.Partial) Say("The site returned a partial list. Refresh to retry or download the listed items. "+counts,true);
            else Say(counts+"One file per title. Repeat downloads in this folder skip completed files in the same format.");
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
            Say("Checking for completed files…");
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
                string line=(summary.Stopped?"Stopped. ":"Finished. ")+summary.Saved+" saved, "+summary.Existing+" already on disk, "+summary.Failed+" failed.";
                if (!String.IsNullOrWhiteSpace(summary.Message)) line+=" "+summary.Message;
                else if (summary.Failed>0) line+=" Hover over Failed for the reason.";
                if(account!=null) line+=" Session ended. Sign in again for another run.";
                else if(summary.Stopped || summary.Failed>0) line+=" Download again to resume.";
                Say(line,summary.Failed>0 || summary.Message!=null);
            }
            catch(PathTooLongException){Say("Choose a shorter destination folder.",true);}
            catch(UnauthorizedAccessException){Say("Can’t write to this location. Choose a different folder.",true);}
            catch(IOException ex){Say(ex.Message,true);}
            catch(InvalidOperationException ex){Say(ex.Message,true);}
            catch(Exception){Say("The batch stopped. Check free space and the tools folder, then try again.",true);}
            finally
            {
                foreach (var item in entries) if (item.Status=="Queued" || item.Status=="Working")item.Reset();
                EndAccount();
                if (data.Login!=null && data.Login.CleanupPending)
                    Say(Label("BatchStatus").Text+" Restart RipStream to retry clearing the temporary profile.",true);
                End();
            }
        }
    }
}

