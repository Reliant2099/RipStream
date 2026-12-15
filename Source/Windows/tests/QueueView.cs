using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;

class QueueView {
    static Window view;
    static FrameworkElement panel;
    static ListBox list;
    static object desk,dialog,index;
    static Assembly app;
    static string work;
    static int passed;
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
        Check(panel.FindName("SignInBatch")==null && panel.FindName("LoginAction")==null &&
            Find<Button>("Scan").IsEnabled && Find<Button>("Scan").Content.ToString()=="Preview","public preview only");
        Find<TextBox>("BatchSource").Text="https://www.youtube.com/@RipStreamExample";
        Idle();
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
        var link=app.GetType("Cutroom.CollectionLink").GetMethod("Parse").Invoke(null,new object[]{"https://www.youtube.com/@RipStreamExample"});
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
        Check(!Child<CheckBox>(Row(1)).IsEnabled && Child<CheckBox>(Row(1)).IsChecked==true,"working checkbox locked without changing selection");
        Check(!Child<CheckBox>(Row(2)).IsEnabled && Child<CheckBox>(Row(2)).IsChecked==false,"skipped item stays locked");
    }
    static void Finish() {
        for (int i=0;i<list.Items.Count;i++) if(i!=2)
            Call(list.Items[i],"Set",i==3?"Failed":"Saved",i==3?"Sample failure":"Sample status");
        Find<TextBlock>("BatchStatus").Text="Finished. Hover over Failed for the reason.";
        Call(dialog,"End");
        Idle();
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
            Check(app.GetName().Name=="RipStream" && app.GetName().Version.ToString()=="1.6.0.0","release assembly identity");
            Check(MainField<TextBlock>("Destination").Text.EndsWith(@"\RipStream"),"fresh default destination");
            Check(MainField<Button>("Help").ToolTip.ToString().Contains("RipStream"),"help branding");
            view.Show();
            Idle();
            Check(Guard.OneWindow && Guard.Panel()==null,"single window at launch, no keyboard focus");
            MainField<TextBox>("Source").Text="https://www.youtube.com/watch?v=clip0000001";
            MainField<TextBlock>("Destination").Text=work;
            MainField<RadioButton>("Q2").IsChecked=true;
            MainField<CheckBox>("Trim").IsChecked=true;
            MainField<TextBox>("StartTime").Text="0:05";
            MainField<TextBox>("EndTime").Text="1:24";
            Idle();
            OpenBatch();
            Load(4);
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
            Back();
            view.Close();
            context.Shutdown();
            Console.WriteLine("Queue checks passed "+passed);
            return 0;
        }catch(Exception err) {Console.Error.WriteLine(err);return 1;}
    }
}
