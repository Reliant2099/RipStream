using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// The harness acts only on its own offscreen synthetic WPF controls.
// Never take keyboard focus. Ignore all keyboard and text input dispatched
// by this process, without modifying the desktop or other applications.
static class Guard {
    static Window main;
    static int extras;
    public static void Start() {
        InputManager.Current.PreProcessInput+=delegate(object sender,PreProcessInputEventArgs args){
            var input=args.StagingItem.Input;
            if (input is KeyEventArgs || input is TextCompositionEventArgs) args.Cancel();
        };
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,
            new RoutedEventHandler(delegate(object sender,RoutedEventArgs args){
                var child=(Window)sender;
                if(child==main)return;
                extras++;
                Protect(child);
                child.Dispatcher.BeginInvoke(new Action(child.Close));
            }));
    }
    static void Protect(Window view) {
        view.ShowInTaskbar=false;
        if(!view.IsVisible)view.ShowActivated=false;
        view.Opacity=0;
        view.WindowStartupLocation=WindowStartupLocation.Manual;
        view.Left=-9000;view.Top=-9000;
        Keyboard.AddPreviewGotKeyboardFocusHandler(view,delegate(object s,KeyboardFocusChangedEventArgs e){e.Handled=true;});
    }
    public static void Offscreen(Window view) {
        main=view;
        Protect(main);
    }
    public static bool OneWindow {
        get {
            return extras==0 && main!=null && main.IsVisible && main.IsLoaded && main.IsEnabled &&
                   main.OwnedWindows.Count==0 && Application.Current.Windows.Count==1 &&
                   Application.Current.Windows[0]==main && !main.IsKeyboardFocusWithin;
        }
    }
    public static FrameworkElement Panel() {
        var host=(ContentControl)main.FindName("BatchHost");
        if(host==null)throw new Exception("Missing inline host");
        if(!host.IsVisible)return null;
        return host.Content as FrameworkElement;
    }
    public static void Click(FrameworkElement parent,string key) {
        var b=parent.FindName(key) as Button;
        if(b==null || !b.IsEnabled || !b.IsVisible)throw new Exception("Unavailable button "+key);
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    public static void Idle() {
        main.UpdateLayout();
        main.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        main.UpdateLayout();
    }
}
