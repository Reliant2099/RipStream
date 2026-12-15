using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Exercise the exact browser argument parser and Desk.OpenLink startup sequence.
// No shell protocol launch, real preferences, installed tools, accounts, or media.
class HandoffView
{
    const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Site = "https://www.youtube.com/";
    const string Id = "clip0000001";
    const string Watch = Site+"watch?v="+Id;
    const string List = "PL0123456789abcdef";
    const string WatchList = Watch+"&si=sample&list="+List+"&index=3";
    const string Playlist = Site+"playlist?list="+List;
    const string VideoPrefix = "cutroom://open/?mode=video&url=";
    const string BatchPrefix = "cutroom://open/?mode=batch&url=";
    static string dir, emptyTools, settings, output;
    static Assembly app;
    static MethodInfo parse;
    static Window main;
    static bool touched;
    static int passed, cases, malformed, clicks;

    static void Verify(bool ok, string message)
    {
        if (!ok) throw new Exception("Assertion failed: "+message);
        passed++;
    }
    static T Control<T>(FrameworkElement view, string name) where T:class
    {
        T item=view.FindName(name) as T;
        if(item==null)throw new Exception("Missing "+name);
        return item;
    }
    static object Parse(params string[] argv)
    {
        return parse.Invoke(null,new object[]{argv});
    }
    static void Reject(params string[] argv)
    {
        Verify(Parse(argv)==null,"malformed dispatch "+malformed+" rejected");
        malformed++;
    }
    static void InvalidLinks()
    {
        string video=VideoPrefix+Uri.EscapeDataString(Watch);
        string batch=BatchPrefix+Uri.EscapeDataString(Playlist);
        Reject((string[])null);
        Reject(new string[0]);
        Reject(video,"--preview");
        Reject("--login",batch);
        foreach (string arg in new string[]{null,"","  ",Watch,Playlist,"cutroom://preview/?mode=video&url="+Watch,
            "cutroom://open/?mode=login&url="+Watch,"cutroom://open/?mode=download&url="+Watch,
            "cutroom://open/?url="+Watch+"&mode=video","cutroom://open/?mode=video",
            VideoPrefix,VideoPrefix+"%",BatchPrefix+"%QQ",VideoPrefix+"%00",VideoPrefix+"%22",
            video+"&login=1",batch+"&preview=1",video+"&path=C:",video+"#run",batch+"%0a",video+"%09",
            batch+"%22--run",batch+"%5C",VideoPrefix+new string('x',16385),
            VideoPrefix+Uri.EscapeDataString(Site+"@ReadOnly"),
            VideoPrefix+Uri.EscapeDataString(Playlist),BatchPrefix+Uri.EscapeDataString(Watch)})
            Reject(arg);
        foreach (string raw in new[]{"https://youtube.com.example.test/watch?v="+Id,
            "https://youtube.com@invalid.test/watch?v="+Id,"https://youtube.com:9999/watch?v="+Id,
            "https://www.youtube.com/watch?v="+Id+"#run","http://youtu.be/"+Id,
            "file:///C:/Temp/file.mp4","https://localhost/recording",
            "https://www.youtube.com/watch?v="+Id+"\" --login",
            "https://www.youtube.com/watch?v="+Id+"\\other",
            "https://www.youtube.com/watch?v="+Id+"\r\nflag"})
            Reject(VideoPrefix+Uri.EscapeDataString(raw));
        foreach (string raw in new[]{"https://youtube.com.example.test/@Fake",
            "https://studio.youtube.com/channel/UCshort/videos","https://youtube.com/playlist?list=RDMM",
            "https://youtube.com/@sample/../../feed","https://youtube.com/playlist?list="+List+"&list="+List,
            "file:///C:/Temp/list","http://youtube.com/@sample","https://www.youtube.com/@bad name",
            "https://www.youtube.com/@sample#run"})
            Reject(BatchPrefix+Uri.EscapeDataString(raw));
        Console.WriteLine("PASS "+malformed+" malformed handoffs rejected");
    }
    static void Capture(Window window,string name)
    {
        window.UpdateLayout();
        var body=(FrameworkElement)window.Content;
        int w=(int)Math.Ceiling(body.ActualWidth+body.Margin.Left+body.Margin.Right);
        int h=(int)Math.Ceiling(body.ActualHeight+body.Margin.Top+body.Margin.Bottom);
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        var background=new DrawingVisual();
        using(var g=background.RenderOpen())g.DrawRectangle(window.Background,null,new Rect(0,0,w,h));
        bmp.Render(background);bmp.Render(body);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using(var s=File.Create(Path.Combine(dir,name+".png")))png.Save(s);
    }
    static void Launch(bool batch,string url,string normalized,string expectedSite,string kind,string picture)
    {
        object incoming=Parse((batch?BatchPrefix:VideoPrefix)+Uri.EscapeDataString(url));
        Verify(incoming!=null,"parse "+url);
        Verify((bool)incoming.GetType().GetField("Batch").GetValue(incoming)==batch,"dispatch mode");
        Verify((string)incoming.GetType().GetField("Url").GetValue(incoming)==normalized,"dispatch URL "+normalized);
        object desk=Activator.CreateInstance(app.GetType("Cutroom.Desk"),new object[]{settings,emptyTools});
        main=(Window)desk.GetType().GetField("View",Fields).GetValue(desk);
        Guard.Offscreen(main);
        touched=false;
        var host=Control<ContentControl>(main,"BatchHost");
        host.IsVisibleChanged+=delegate {
            var panel=Guard.Panel();
            if(panel==null)return;
            if (!Control<StackPanel>(panel,"SourcePanel").IsEnabled) touched=true;
            Control<ProgressBar>(panel,"BatchBar").IsVisibleChanged+=delegate(object s,DependencyPropertyChangedEventArgs a){
                if ((bool)a.NewValue)touched=true;
            };
        };
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer(DispatcherPriority.ApplicationIdle,main.Dispatcher);
        timer.Interval=TimeSpan.FromMilliseconds(180);
        Exception error=null;
        int loops=0;
        timer.Tick+=delegate {
            var panel=Guard.Panel();
            if (++loops<10 && ((batch && (panel==null || !panel.IsLoaded)) || !main.IsLoaded))return;
            timer.Stop();
            try {
                Verify(Guard.OneWindow,"exactly one window and no keyboard focus");
                Verify((panel!=null)==batch,"only batch shows the inline collection panel");
                Verify(Control<TextBox>(main,"Source").Text==normalized,"canonical main source");
                Verify(Control<RadioButton>(main,"LinkMode").IsChecked==true,"link mode");
                Verify(!Control<Button>(main,"Paste").IsVisible,"Paste hidden");
                Verify(Control<RadioButton>(main,"Audio").IsChecked==true,"preserved MP3 preference");
                Verify(Control<TextBlock>(main,"GoText").Text==(batch ? "Open "+kind.ToLowerInvariant() : "Download MP3"),"idle action label");
                Verify(Control<TextBlock>(main,"Destination").Text==output,"preserved destination");
                Verify(desk.GetType().GetField("cancel",Fields).GetValue(desk)==null,"no single job");
                Verify(!touched && clicks==0,"no conversion, sign-in, preview, or button clicks");
                if(batch) {
                    Verify(panel.IsVisible && Window.GetWindow(panel)==main,"inline batch in same window");
                    Verify(Control<TextBox>(panel,"BatchSource").Text==normalized,"batch prefilled");
                    Verify(Control<TextBox>(panel,"BatchSource").IsEnabled,"preview inactive");
                    Verify(!Control<Button>(panel,"PasteBatch").IsVisible,"batch Paste hidden");
                    Verify(Control<TextBlock>(panel,"BatchSite").Text==expectedSite+"  ·  "+kind,"batch site and type");
                    Verify(Control<Button>(panel,"Scan").IsEnabled && Control<Button>(panel,"Scan").Content.ToString()=="Preview","preview awaits choice");
                    Verify(Control<Button>(panel,"SignInBatch").IsEnabled && Control<TextBlock>(panel,"LoginAction").Text=="Sign in & preview","sign-in requires a separate action");
                    Verify(Control<ListBox>(panel,"Rows").Items.Count==0,"no batch results");
                    Verify(!Control<Button>(panel,"StartBatch").IsEnabled,"download disabled prior to preview");
                    Verify(!Control<ProgressBar>(panel,"BatchBar").IsVisible,"progress inactive");
                    Verify(Control<TextBlock>(panel,"BatchFolder").Text==output,"preserved batch folder");
                    var manager=desk.GetType().GetField("batch",Fields).GetValue(desk);
                    Verify(manager!=null && manager.GetType().GetField("active",Fields).GetValue(manager)==null,"no active scan or download");
                    Verify(Control<Button>(panel,"Scan").ToolTip.ToString().Contains("signed out"),"public preview guidance");
                    Verify(manager.GetType().GetField("account",Fields).GetValue(manager)==null,"no account from handoff");
                    if(picture!=null)Capture(main,picture);
                    Guard.Click(panel,"CloseBatch");
                    Guard.Idle();
                    Verify(Guard.OneWindow && Guard.Panel()==null,"single window after back");
                    Verify(Control<TextBox>(main,"Source").IsVisible && Control<TextBox>(main,"Source").Text==normalized,"source restored");
                    Verify(Control<RadioButton>(main,"Audio").IsChecked==true && Control<RadioButton>(main,"Q3").IsChecked==true,"audio quality restored");
                    Verify(Control<Button>(main,"SignIn").IsVisible && Control<TextBlock>(main,"SignInText").Text=="Sign in & preview","collection-only link has manual preview shortcut");
                } else {
                    Verify(main.OwnedWindows.Count==0,"single opened no modal");
                    Verify(Control<TextBlock>(main,"SiteName").Text==expectedSite,"platform detection");
                    Verify(Control<TextBlock>(main,"Status").Text.Contains("Link from browser"),"review message");
                    Verify(Control<Button>(main,"Go").IsEnabled && Control<Button>(main,"SignIn").IsVisible && Control<Button>(main,"SignIn").IsEnabled,"single-video manual actions available");
                    if(picture!=null)Capture(main,picture);
                }
            }
            catch(Exception ex){error=ex;}
            finally {
                frame.Continue=false;
            }
        };
        // Match the app entry point by providing the link before the first render.
        main.Dispatcher.Invoke(DispatcherPriority.Normal,new Action(delegate {
            desk.GetType().GetMethod("OpenLink",Fields).Invoke(desk,new object[]{incoming});
            timer.Start();
            main.Show();
        }));
        Dispatcher.PushFrame(frame);
        if(error!=null)throw error;
        Verify(Guard.OneWindow,"main restored");
        main.Close();
        Verify(!Directory.Exists(output) || Directory.GetFileSystemEntries(output).Length==0,"no jobs or media created");
        Verify(Directory.GetFileSystemEntries(emptyTools).Length==0,"no tool access required");
        cases++;
        Console.WriteLine("PASS "+expectedSite+" "+(batch?kind:"Video")+" "+normalized);
    }
    [STAThread] static int Main(string[] args)
    {
        try {
            using(var timer=new System.Threading.Timer(delegate {Console.Error.WriteLine("WPF test watchdog.");Environment.Exit(2);},null,30000,Timeout.Infinite)) {
                app=Assembly.LoadFrom(Path.GetFullPath(args[0]));
                dir=Path.Combine(Path.GetFullPath(args[1]),"browser-"+Guid.NewGuid().ToString("N").Substring(0,8));
                Console.WriteLine(dir);
                emptyTools=Path.Combine(dir,"empty-tools");
                Directory.CreateDirectory(emptyTools);
                output=Path.Combine(dir,"recordings");
                settings=Path.Combine(dir,"pref.txt");
                File.WriteAllLines(settings,new[]{output,"1","2","3"});
                parse=app.GetType("Cutroom.BrowserLink").GetMethod("Parse");
                InvalidLinks();
                var context=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                Guard.Start();
                EventManager.RegisterClassHandler(typeof(ButtonBase),ButtonBase.ClickEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs e) {
                    if(((ButtonBase)sender).Name!="CloseBatch")clicks++;
                }),true);
                Launch(false,WatchList,Watch,"YouTube",null,"video");
                Launch(false,"https://youtu.be/"+Id+"?si=abc",Watch,"YouTube",null,null);
                Launch(false,"https://m.instagram.com/reel/xk532Za?source=share","https://www.instagram.com/reel/xk532Za/","Instagram",null,null);
                Launch(false,"https://m.facebook.com/watch?v=321","https://www.facebook.com/watch/?v=321","Facebook",null,null);
                Launch(false,"https://www.tiktok.com/@sample/video/321?lang=en","https://www.tiktok.com/@sample/video/321","TikTok",null,null);
                Launch(false,"https://twitter.com/test/status/1234","https://x.com/test/status/1234","X",null,null);
                Launch(false,"https://vimeo.com/777/abcd123456","https://player.vimeo.com/video/777?h=abcd123456","Vimeo",null,null);
                Launch(true,WatchList,Playlist,"YouTube","Playlist","playlist");
                Launch(true,Playlist,Playlist,"YouTube","Playlist",null);
                Launch(true,Site+"playlist?list=WL",Site+"playlist?list=WL","YouTube","Playlist",null);
                Launch(true,Site+"playlist?list=LL",Site+"playlist?list=LL","YouTube","Playlist",null);
                Launch(true,Site+"@RipStreamExample/videos?x=test",Site+"@RipStreamExample","YouTube","Channel","channel");
                Launch(true,"https://studio.youtube.com/channel/UC0123456789012345678901/videos/upload",Site+"channel/UC0123456789012345678901","YouTube","Channel",null);
                Launch(true,"https://www.tiktok.com/@sample","https://www.tiktok.com/@sample","TikTok","Channel",null);
                Launch(true,"https://vimeo.com/channels/sample","https://vimeo.com/channels/sample","Vimeo","Channel",null);
                Verify(clicks==0,"no extraneous actions");
                context.Shutdown();
                Console.WriteLine(passed+" checks passed for "+cases+" dispatched links and "+malformed+" rejected inputs.");
                return 0;
            }
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
