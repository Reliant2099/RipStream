using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cutroom;

internal static class Inspect
{
    static string dir;
    [STAThread] static int Main(string[] args)
    {
        try
        {
            dir = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(dir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var desk = new Desk(null,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools"));
            desk.Find<TextBlock>("Destination").Text=@"C:\Media\RipStream";
            var root = desk.Find<Grid>("Shell");
            int w = (int)desk.View.Width, h = (int)desk.View.Height;
            Render(root,w,h,"main");
            var brand = desk.Find<Viewbox>("Brand");
            MakeIcon((FrameworkElement)brand.Child);
            desk.Find<RadioButton>("FileMode").IsChecked=true;
            desk.Find<TextBox>("Source").Text=@"C:\Media\Walking the Tide Pools.mp4";
            desk.Find<RadioButton>("Audio").IsChecked=true;
            desk.Find<RadioButton>("Q3").IsChecked=true;
            desk.Find<CheckBox>("Trim").IsChecked=true;
            desk.Find<TextBox>("StartTime").Text="1:15";
            desk.Find<TextBox>("EndTime").Text="2:00";
            Render(root,w,h+59,"trim");
            Render(root,590,530,"small");
            app.Shutdown();
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    static void Render(FrameworkElement root, int w, int h, string name)
    {
        ((Grid)root).Background=new SolidColorBrush(Color.FromRgb(20,23,28));
        root.Measure(new Size(w,h));
        root.Arrange(new Rect(0,0,w,h));
        root.UpdateLayout();
        root.Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(delegate{}));
        File.WriteAllBytes(Path.Combine(dir,name+".png"),Png(root,w,h,2));
        var scroller=(ScrollViewer)root.FindName("Scroll");
        Console.WriteLine(name + " " + w+"x"+h + " scroll=" + scroller.ScrollableHeight + " width=" + root.ActualWidth);
    }

    static byte[] Png(Visual target, int width, int height, int scale=1)
    {
        var pixels=new RenderTargetBitmap(width*scale,height*scale,96*scale,96*scale,PixelFormats.Pbgra32);
        pixels.Render(target);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(pixels));
        using(var stream=new MemoryStream()) {encoder.Save(stream);return stream.ToArray();}
    }

    static void MakeIcon(FrameworkElement brand)
    {
        int[] sizes = {16,20,24,32,40,48,64,96,128,256};
        using(var writer=new BinaryWriter(File.Create(Path.Combine(dir,"RipStream.ico")))) {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var images = new List<byte[]>();
            foreach(int size in sizes) {
                var drawing=new DrawingVisual();
                using(var dc = drawing.RenderOpen()) dc.DrawRectangle(new VisualBrush(brand),null,new Rect(0,0,size,size));
                var image=Png(drawing,size,size);
                images.Add(image);
                writer.Write((byte)size);writer.Write((byte)size);writer.Write((short)0);writer.Write((short)1);writer.Write((short)32);
                writer.Write(image.Length);writer.Write(offset);offset+=image.Length;
            }
            foreach(byte[] img in images)writer.Write(img);
        }
    }
}

