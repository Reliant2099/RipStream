using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Threading;

class QueueView {
    static Window view;
    static FrameworkElement panel;
    static ListBox list;
    static object desk,dialog,index;
    static Assembly app;
    static string work;
    static int passed;
    const string channel = "https://www.youtube.com/@RipStreamExample";
    const BindingFlags members = BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;

    static object Call(object x,string method,params object[] args) {
        return x.GetType().GetMethod(method,members).Invoke(x,args);
    }
    static T Find<T>(string name) where T:class {return (T)panel.FindName(name);}
    static T MainField<T>(string name) where T:class {return (T)view.FindName(name);}
    static void Check(bool ok,string message) {
        if (!ok) throw new Exception("FAILED "+message);
        Console.WriteLine("PASS "+message);
        passed++;
    }
    static void Idle() {
        view.UpdateLayout();
        view.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        view.UpdateLayout();
    }
    static T Child<T>(DependencyObject parent) where T:DependencyObject {
        var item=parent as T;
        if(item!=null)return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++) {
            var result=Child<T>(VisualTreeHelper.GetChild(parent,i));
            if(result!=null)return result;
        }
        return null;
    }
    static void CheckPlaylistLinks() {
        var source=MainField<TextBox>("Source");
        var invalid=(string)app.GetType("Cutroom.SocialLink").GetField("Invalid").GetRawConstantValue();
        Check(view.FindName("PlaylistReview")==null && MainField<Button>("Collections").IsVisible,
            "main window offers video collections only");
        source.Text="https://www.youtube.com/playlist?list=PL0123456789abcdef";
        Check(MainField<TextBlock>("GoText").Text=="Open playlist","video playlist opens the preview page");
        foreach (string url in new[]{"https://open.spotify.com/playlist/1234567890abcdEFGHijkl?si=test",
            "https://music.apple.com/us/playlist/test/pl.u-Fake987"}) {
            source.Text=url;
            Check(!MainField<Border>("SitePill").IsVisible && !MainField<Button>("WatchVideo").IsVisible,
                "unsupported playlist clears the previous site");
            Guard.Click(view,"Go");
            Idle();
            Check(Guard.OneWindow && Guard.Panel()==null && source.Text==url && MainField<TextBlock>("Status").Text==invalid &&
                desk.GetType().GetField("cancel",members).GetValue(desk)==null,
                "unsupported playlist stays editable without starting a job");
        }
        source.Text="https://www.youtube.com/watch?v=clip0000001";
        Check(MainField<Button>("WatchVideo").IsVisible && Guard.OneWindow,"YouTube watch action waits for a click");
    }
    static void CheckSavedLink() {
        var source=MainField<TextBox>("Source");
        string video=source.Text;
        MainField<RadioButton>("FileMode").IsChecked=true;
        string local=source.Text=Path.Combine(work,"local.mp4");
        MainField<RadioButton>("LinkMode").IsChecked=true;
        string path=Path.Combine(work,"saved.mp4");
        // Supply a successful result without contacting any video service.
        Call(desk,"ShowSaved",path,video);
        Idle();
        var status=MainField<TextBlock>("Status");
        Check(source.Text=="" && MainField<Button>("Paste").IsVisible &&
            !MainField<Border>("SitePill").IsVisible && !MainField<Button>("WatchVideo").IsVisible,
            "a completed video clears its link and restores Paste");
        Check(status.Text.Contains("saved.mp4") && (string)status.ToolTip==path &&
            MainField<TextBlock>("RevealText").Text=="Show file","saved filename and Show file remain available");
        MainField<RadioButton>("FileMode").IsChecked=true;
        Check(source.Text==local,"download leaves the local file path alone");
        MainField<RadioButton>("LinkMode").IsChecked=true;
        Check(source.Text=="","switching input modes keeps the downloaded link cleared");
        source.Text=video;
        Check(MainField<TextBlock>("RevealText").Text=="Open folder","new input dismisses the previous result");
    }
    static void OpenBatch() {
        Guard.Click(view,"Collections");
        Idle();
        panel=Guard.Panel();
        Check(Guard.OneWindow && panel!=null && panel.IsVisible && Window.GetWindow(panel)==view,
            "inline collection panel in the original window");
        Check(!MainField<TextBox>("Source").IsVisible,"main source hidden during batch");
        dialog=desk.GetType().GetField("batch",members).GetValue(desk);
        Check(dialog!=null && dialog.GetType().GetField("View",members).GetValue(dialog)==view &&
              dialog.GetType().GetField("Panel",members).GetValue(dialog)==panel,"inline batch instance");
        list=Find<ListBox>("Rows");
        Check(list!=null && list.IsVisible && list.Items.Count==0,"no automatic preview");
        Check(Find<Button>("SignInBatch").IsEnabled && Find<TextBlock>("LoginAction").Text=="Sign in & preview" &&
            Find<Button>("Scan").IsEnabled && Find<Button>("Scan").Content.ToString()=="Preview","separate public and account previews");
        Check(!Find<TextBlock>("BatchStatus").IsVisible && Find<RadioButton>("Keep").ToolTip.ToString().Contains("MKV") &&
            Find<RadioButton>("Compatible").ToolTip.ToString().Contains("H.264"),"empty queue keeps format details in tooltips");
        Find<TextBox>("BatchSource").Text=channel;
        Idle();
    }
    static void CheckSignIn() {
        var link=app.GetType("Cutroom.CollectionLink").GetMethod("Parse").Invoke(null,
            new object[]{"https://www.youtube.com/playlist?list=PL0123456789abcdef"});
        var type=app.GetType("Cutroom.SignInDialog");
        var prompt=Activator.CreateInstance(type,new object[]{view,link});
        foreach (RadioButton option in ((Grid)type.GetField("browsers",members).GetValue(prompt)).Children)
            if (option.Name=="ChooseSeparate") option.IsChecked=true;
        var window=(Window)type.GetField("dialog",members).GetValue(prompt);
        var chrome=WindowChrome.GetWindowChrome(window);
        var close=Child<Button>((DependencyObject)window.Content);
        Check(chrome!=null && chrome.CaptionHeight>0 && !chrome.UseAeroCaptionButtons &&
            window.Background==view.Background && close!=null && close.Style==MainField<Button>("Exit").Style &&
            WindowChrome.GetIsHitTestVisibleInChrome(close) && System.Windows.Automation.AutomationProperties.GetName(close)=="Close sign-in",
            "sign-in uses the app's dark, draggable caption with an accessible close button");
        var session=type.GetField("session",members);
        var proceed=(Button)type.GetField("proceed",members).GetValue(prompt);
        var cancel=(Button)type.GetField("cancel",members).GetValue(prompt);
        // Redirect the built app's session root in this isolated .NET Framework test
        // process before creating any fixtures. Never press the Firefox action.
        var root=session.FieldType.GetField("Root",BindingFlags.NonPublic|BindingFlags.Static);
        var isolated=Path.Combine(work,"test-login","Cutroom","OneTime");
        root.SetValue(null,isolated);
        Check((string)root.GetValue(null)==isolated,"test-only sign-in directory");
        var browsers=(Grid)type.GetField("browsers",members).GetValue(prompt);
        var consent=(TextBlock)type.GetField("consent",members).GetValue(prompt);
        var timer=(DispatcherTimer)type.GetField("poll",members).GetValue(prompt);
        Check(session.GetValue(prompt)==null && browsers.Children.Count==4 && proceed.Content.ToString().StartsWith("Open "),
            "opening the playlist prompt waits for a browser choice");
        var profileType=app.GetType("Cutroom.BrowserProfile");
        var profileList=typeof(System.Collections.Generic.List<>).MakeGenericType(profileType);
        var choice=type.GetField("choice",members);
        foreach (RadioButton button in browsers.Children) {
            button.IsChecked=true;
            string browser=button.Content.ToString();
            if (browser=="Separate Firefox") {
                Check(session.GetValue(prompt)==null && choice.GetValue(prompt)==null &&
                    (string)proceed.Content=="Open Firefox" && consent.Text.Contains("temporary profile"),
                    "separate Firefox has its own one-time confirmation");
                continue;
            }
            Check((string)proceed.Content=="Open "+browser && consent.Text.Contains("all sites") &&
                consent.Text.Contains(browser) && choice.GetValue(prompt)==null && session.GetValue(prompt)==null,
                browser+" selected without opening a tab or retaining the previous profile");
            var items=(System.Collections.IList)Activator.CreateInstance(profileList);
            foreach (string name in new[]{"Sample","Second"}) {
                var profile=Activator.CreateInstance(profileType,members,null,
                    new object[]{button.Tag,Path.Combine(work,name)},null);
                items.Add(profile);
            }
            Check(!(bool)Call(prompt,"OfferProfiles",items) && !proceed.IsEnabled,
                browser+" waits for a profile choice");
            var profiles=(StackPanel)type.GetField("profiles",members).GetValue(prompt);
            ((RadioButton)profiles.Children[1]).IsChecked=true;
            Check(proceed.IsEnabled && choice.GetValue(prompt)==items[1] && session.GetValue(prompt)==null,
                browser+" uses only the selected profile");
            Call(prompt,"ConfirmTab");
            Check(!timer.IsEnabled && (string)proceed.Content=="Preview with account" &&
                !(bool)type.GetField("accepted",members).GetValue(prompt) && profiles.Children.Count==0,
                browser+" waits for confirmation without polling for browser exit");
        }
        using (var missing=(IDisposable)Activator.CreateInstance(session.FieldType,new object[]{link})) {
            session.SetValue(prompt,missing);
            proceed.IsEnabled=false;
            Call(prompt,"CheckWindow");
            Check(session.GetValue(prompt)==null && proceed.IsEnabled && (string)proceed.Content=="Retry sign-in",
                "Firefox closing without a session offers a fresh sign-in");
        }
        using (var ready=(IDisposable)Activator.CreateInstance(session.FieldType,new object[]{link})) {
            var profile=(string)session.FieldType.GetField("profile",members).GetValue(ready);
            File.WriteAllText(Path.Combine(profile,"cookies.sqlite"),"synthetic marker");
            session.SetValue(prompt,ready);
            using (File.Create(Path.Combine(profile,"parent.lock"))) {
                timer.Start();
                Call(prompt,"Advance");
                Check(timer.IsEnabled && (string)proceed.Content=="Check again" &&
                      !(bool)type.GetField("accepted",members).GetValue(prompt),
                      "manual check explains a locked profile and keeps polling");
            }
            Call(prompt,"Advance");
            Check(!timer.IsEnabled,"manual recheck notices Firefox released the temporary profile");
            Check(proceed.IsEnabled && (string)proceed.Content=="Preview with account" &&
                !(bool)type.GetField("accepted",members).GetValue(prompt),
                "a saved session still needs explicit confirmation to preview the playlist");
            Guard.Offscreen(window);
            try {
                window.Loaded+=delegate { cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
                Check(Call(prompt,"Ask")==null && session.GetValue(prompt)==null && !Directory.Exists(profile),
                    "cancel declines access and clears the temporary session");
            } finally { Guard.Offscreen(view); }
        }
        Idle();
        Check(Guard.OneWindow && list.Items.Count==0 && dialog.GetType().GetField("active",members).GetValue(dialog)==null &&
              !Find<Button>("StartBatch").IsEnabled,"cancel leaves the queue idle");
    }
    static void Back() {
        Guard.Click(panel,"CloseBatch");
        Idle();
        Check(Guard.OneWindow && Guard.Panel()==null && MainField<TextBox>("Source").IsVisible,
            "back restores main controls in one window");
        Check(MainField<TextBox>("Source").Text=="https://www.youtube.com/watch?v=clip0000001" &&
              MainField<TextBlock>("Destination").Text==work,"source and destination preserved");
        Check(MainField<RadioButton>("LinkMode").IsChecked==true &&
              MainField<RadioButton>("Video").IsChecked==true &&
              MainField<RadioButton>("Q2").IsChecked==true,"main video and quality preserved");
        Check(MainField<CheckBox>("Trim").IsChecked==true &&
              MainField<TextBox>("StartTime").Text=="0:05" &&
              MainField<TextBox>("EndTime").Text=="1:24","trim values preserved");
    }
    static ListBoxItem Row(int i) {
        return (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(i);
    }
    static void Load(int count) {
        var link=app.GetType("Cutroom.CollectionLink").GetMethod("Parse").Invoke(null,new object[]{channel});
        index=Activator.CreateInstance(app.GetType("Cutroom.BatchIndex"),new object[]{link});
        for (int i=0;i<count;i++)
            Call(index,"Add","{\"id\":\"test"+i.ToString("0000000")+"\",\"title\":\"Production notes "+(i+1)+"\",\"duration\":246,\"playlist_channel\":\"RipStream sample videos\",\"availability\":\""+(i==2?"private":"public")+"\"}");
        Call(dialog,"ShowIndex",index);
        Idle();
    }
    static void Hover(int i) {
        // Synthesize only WPF's internal mouse-over state within this isolated process.
        var element=i<0?null:Row(i);
        typeof(MouseDevice).GetMethod("ChangeMouseOver",members).Invoke(Mouse.PrimaryDevice,new object[]{element,Environment.TickCount});
        if (i>=0) Check(element!=null && element.IsMouseOver,"mouse-over applied inside WPF");
    }
    static void Capture(string name) {
        Idle();
        Check(Guard.OneWindow && panel==Guard.Panel(),"one window during "+name);
        var shell=(FrameworkElement)view.Content;
        int width=(int)Math.Ceiling(shell.ActualWidth+shell.Margin.Left+shell.Margin.Right);
        int height=(int)Math.Ceiling(shell.ActualHeight+shell.Margin.Top+shell.Margin.Bottom);
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        var fill=new DrawingVisual();
        using(var c=fill.RenderOpen())c.DrawRectangle(view.Background,null,new Rect(0,0,width,height));
        bmp.Render(fill);
        bmp.Render(shell);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(work,name+".png")))png.Save(f);
        var p=list.TranslatePoint(new Point(0,0),shell);
        int w=(int)list.ActualWidth-20;
        int h=(int)list.ActualHeight-4;
        byte[] rgb=new byte[w*h*4];
        bmp.CopyPixels(new Int32Rect((int)(p.X+shell.Margin.Left)+2,(int)(p.Y+shell.Margin.Top)+2,w,h),rgb,w*4,0);
        int light=0;
        for(int i=0;i<rgb.Length;i+=4) if(rgb[i]>185 && rgb[i+1]>185 && rgb[i+2]>185) light++;
        double ratio=100.0*light/(w*h);
        Check(ratio<4,name+" area of light pixels "+ratio.ToString("0.00")+"%");
    }
    static void Busy() {
        Call(dialog,"Begin",false);
        for(int i=0;i<list.Items.Count;i++){
            if(i==2)continue;
            Call(list.Items[i],"Set",i==0?"Saved":i==1?"Working":"Queued","Sample status");
        }
        Find<TextBlock>("BatchStatus").Text="2 of "+(list.Items.Count-1)+"  ·  Downloading video  30%  ·  Production notes 2";
        Find<ProgressBar>("BatchBar").IsIndeterminate=false;
        Find<ProgressBar>("BatchBar").Value=30;
        Idle();
        Check(!Find<CheckBox>("PickAll").IsEnabled,"select-all locked");
        Check(!Find<Button>("SignInBatch").IsEnabled,"sign-in unavailable during download");
        Check(!Child<CheckBox>(Row(1)).IsEnabled && Child<CheckBox>(Row(1)).IsChecked==true,"working checkbox locked without changing selection");
        Check(!Child<CheckBox>(Row(2)).IsEnabled && Child<CheckBox>(Row(2)).IsChecked==false,"skipped item stays locked");
    }
    static void EndDownload(int saved,int failed,bool stopped=false,int existing=0) {
        var type=app.GetType("Cutroom.BatchSummary");
        var summary=Activator.CreateInstance(type);
        type.GetField("Saved").SetValue(summary,saved);
        type.GetField("Existing").SetValue(summary,existing);
        type.GetField("Failed").SetValue(summary,failed);
        type.GetField("Stopped").SetValue(summary,stopped);
        Call(dialog,"FinishDownload",summary,list.Items.Count-1); // One private fixture is never eligible.
        Call(dialog,"End");
        Idle();
    }
    static void Finish() {
        for (int i=0;i<list.Items.Count;i++) if(i!=2)
            Call(list.Items[i],"Set",i==3?"Failed":"Saved",i==3?"Sample failure":"Sample status");
        EndDownload(list.Items.Count-2,1);
        Check(Find<TextBox>("BatchSource").Text==channel,"failed items leave the collection link available for retry");
    }
    static void CheckBatchRetry() {
        var source=Find<TextBox>("BatchSource");
        string folder=Find<TextBlock>("BatchFolder").Text;
        Call(dialog,"Begin",false);
        Call(dialog,"Stop");
        EndDownload(2,0,true);
        Check(source.Text==channel,"stopped download retains its collection link");
        Call(dialog,"Begin",false);
        Call(list.Items[3],"Set","Saved","Sample status");
        EndDownload(1,0,false,2);
        Check(source.Text=="" && Find<Button>("PasteBatch").IsVisible && Find<TextBlock>("BatchSite").Text=="" &&
            (string)Find<Button>("Scan").Content=="Preview","successful retry prepares the collection input for the next link");
        Check(list.Items.Count==4 && Find<TextBlock>("BatchFolder").Text==folder &&
            Find<TextBlock>("BatchStatus").Text.Contains("2 already saved"),"finished rows, folder and summary remain visible");
        source.Text="https://www.youtube.com/@AnotherChannel";
        Idle();
        Check(list.Items.Count==0 && !Find<Button>("StartBatch").IsEnabled,
            "a new collection link resets the old rows and requires preview");
    }
    static void CheckInheritedLink(bool fileMode) {
        var source=MainField<TextBox>("Source");
        source.Text=channel;
        if (fileMode) MainField<RadioButton>("FileMode").IsChecked=true;
        OpenBatch();
        Load(4);
        Call(dialog,"Begin",false);
        EndDownload(3,0);
        Guard.Click(panel,"CloseBatch");
        Idle();
        if (fileMode) {
            Check(source.Text==Path.Combine(work,"local.mp4"),"batch download preserves a local file on the main page");
            MainField<RadioButton>("LinkMode").IsChecked=true;
        }
        Check(source.Text=="" && MainField<Button>("Paste").IsVisible,"Back leaves the completed collection link cleared");
    }
    [STAThread] static int Main(string[] args) {
        try {
            var context=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            work=Path.GetFullPath(args[1]);
            Directory.CreateDirectory(work);
            Guard.Start();
            app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
            desk=Activator.CreateInstance(app.GetType("Cutroom.Desk"),new object[]{null,work});
            view=(Window)desk.GetType().GetField("View",members).GetValue(desk);
            Guard.Offscreen(view);
            Check(view.Title=="RipStream","main window title");
            Check(app.GetName().Name=="RipStream" && app.GetName().Version.ToString()=="1.6.5.0","release assembly identity");
            Check(MainField<TextBlock>("Destination").Text.EndsWith(@"\RipStream"),"fresh default destination");
            Check(MainField<Button>("Help").ToolTip.ToString().Contains("RipStream"),"help branding");
            view.Show();
            Idle();
            Check(Guard.OneWindow && Guard.Panel()==null,"single window at launch, no keyboard focus");
            MainField<TextBlock>("Destination").Text=work;
            CheckPlaylistLinks();
            CheckSavedLink();
            MainField<RadioButton>("Q2").IsChecked=true;
            MainField<CheckBox>("Trim").IsChecked=true;
            MainField<TextBox>("StartTime").Text="0:05";
            MainField<TextBox>("EndTime").Text="1:24";
            Idle();
            OpenBatch();
            CheckSignIn();
            Load(4);
            Check(Find<TextBlock>("BatchStatus").IsVisible && Find<TextBlock>("BatchStatus").Text.Contains("Sign in & preview"),
                "private entries surface the account preview action");
            Check(Child<CheckBox>(Row(1)).IsEnabled && !Child<CheckBox>(Row(2)).IsEnabled,"valid preview selection");
            Capture("ready");
            list.SelectedIndex=1;
            Hover(3);
            Capture("hover");
            Hover(-1);
            Busy();
            Capture("active");
            {
                Check(list.IsEnabled && list.IsHitTestVisible,"queue enabled for scrolling and tooltips");
                Hover(1);
                Capture("active-hover");
                Hover(-1);
            }
            Finish();
            Check(Child<CheckBox>(Row(1)).IsEnabled && !Child<CheckBox>(Row(2)).IsEnabled,"selection restored after completion");
            Capture("done");
            CheckBatchRetry();
            Back();
            OpenBatch();
            Load(150);
            Busy();
            Capture("long-active");
            list.ScrollIntoView(list.Items[93]);
            Idle();
            Check(Row(93)!=null && Row(0)==null,"virtualized scrolling");
            Check(!Child<CheckBox>(Row(93)).IsEnabled,"recycled checkbox locked while downloading");
            Capture("long-scroll");
            {
                var scroll=Child<ScrollViewer>(list);
                double start=scroll.VerticalOffset;
                scroll.PageDown();Idle();
                Check(scroll.VerticalOffset>start,"manual page scroll during transfer");
                Capture("page");
            }
            Finish();
            list.ScrollIntoView(list.Items[93]);Idle();
            Check(Child<CheckBox>(Row(93)).IsEnabled,"recycled checkbox unlocked");
            Child<CheckBox>(Row(93)).IsChecked=false;
            Idle();
            Check(Find<TextBlock>("Count").Text.StartsWith("148 of 150"),"checkbox model updates correctly");
            Capture("long-done");
            Find<RadioButton>("BatchAudio").IsChecked=true;
            Find<RadioButton>("Compatible").IsChecked=true;
            Check(Find<RadioButton>("Compatible").Content.ToString()=="MP3" &&
                Find<RadioButton>("Compatible").ToolTip.ToString().Contains("320 kbps") &&
                Find<RadioButton>("Keep").ToolTip.ToString().Contains("Opus"),"audio tooltips follow the selected format");
            Back();
            CheckInheritedLink(false);
            CheckInheritedLink(true);
            view.Close();
            context.Shutdown();
            Console.WriteLine("Queue checks passed "+passed);
            return 0;
        }catch(Exception err) {Console.Error.WriteLine(err);return 1;}
    }
}
