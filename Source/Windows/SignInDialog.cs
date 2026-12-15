using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Cutroom
{
    internal sealed class SignInDialog
    {
        readonly SocialLink link;
        readonly CollectionLink collection;
        readonly string site;
        readonly Window dialog;
        readonly Button proceed, cancel;
        readonly TextBlock heading, note, scope, consent;
        readonly Grid browsers;
        readonly Border browserBar;
        readonly StackPanel profiles;
        SignInBrowser browser;
        BrowserProfile choice;
        readonly string format;
        readonly DispatcherTimer poll;
        LoginSession session;
        bool accepted;
        public bool CleanupPending { get; private set; }

        static Brush BrushOf(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        static TextBlock Copy(string text, int margin)
        {
            return new TextBlock {
                Text = text, Margin = new Thickness(0,margin,0,0), FontSize = 14, LineHeight = 21,
                TextWrapping = TextWrapping.Wrap, Foreground = BrushOf("#CFD7E4")
            };
        }

        // Give the summary the same native drag behavior as the main window.
        // Keep the close button reachable even when the body needs to scroll.
        void SetChrome(Window main, TextBlock summary, StackPanel body)
        {
            const double height = 43;
            WindowChrome.SetWindowChrome(dialog, new WindowChrome {
                CaptionHeight=height, ResizeBorderThickness=new Thickness(0),
                CornerRadius=new CornerRadius(0), GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false
            });
            var exit = (Button)main.FindName("Exit");
            var close = new Button {
                Name="CloseLogin", Content=exit.Content, Style=exit.Style, ToolTip="Close",
                VerticalAlignment=VerticalAlignment.Top, HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,2,2,0)
            };
            AutomationProperties.SetName(close,"Close sign-in");
            WindowChrome.SetIsHitTestVisibleInChrome(close,true);
            close.Click += delegate { dialog.Close(); };
            var caption = new Grid { Height=height };
            summary.Margin = new Thickness(26,0,54,0);
            summary.VerticalAlignment = VerticalAlignment.Bottom;
            caption.Children.Add(summary);
            caption.Children.Add(close);
            DockPanel.SetDock(caption,Dock.Top);
            var frame = new DockPanel();
            frame.Children.Add(caption);
            frame.Children.Add(new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            dialog.Resources.Add(typeof(ScrollBar),main.FindResource(typeof(ScrollBar)));
            dialog.Content = frame;
        }

        public SignInDialog(Window main, SocialLink target, string output) : this(main,target,output,null) {}
        public SignInDialog(Window main, CollectionLink group) : this(main,null,null,group) {}

        SignInDialog(Window main, SocialLink target, string output, CollectionLink group)
        {
            link = target;
            collection=group;
            bool batch=group!=null;
            site=batch ? group.Site : link.Site;
            format = output;
            var body = new StackPanel { Margin = new Thickness(26,0,26,24) };
            dialog = new Window {
                Owner = main, Title = "Sign in to " + site, Width = 505,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 24,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Background = main.Background, Foreground = Brushes.White, FontFamily = main.FontFamily,
                UseLayoutRounding = true
            };
            var accent = (Brush)main.FindResource("Mint");
            var summary = Copy(site + "  ·  " + (batch ? group.Kind : format),0);
            summary.Foreground = accent;
            summary.FontWeight = FontWeights.SemiBold;
            SetChrome(main,summary,body);
            heading = new TextBlock { FontSize=23, FontWeight=FontWeights.SemiBold,
                Margin=new Thickness(0,5,0,0), TextWrapping=TextWrapping.Wrap };
            body.Children.Add(heading);
            if (batch) {
                var where=Copy(group.Url,4);
                where.TextWrapping=TextWrapping.NoWrap;
                where.TextTrimming=TextTrimming.CharacterEllipsis;
                where.ToolTip=group.Url;
                body.Children.Add(where);
            }
            browsers=new Grid();
            browserBar=new Border { Child=browsers, Background=BrushOf("#20242C"), Padding=new Thickness(4),
                CornerRadius=new CornerRadius(9), Margin=new Thickness(0,15,0,0) };
            body.Children.Add(browserBar);
            foreach (SignInBrowser item in Enum.GetValues(typeof(SignInBrowser)))
            {
                var select=new RadioButton { Name="Choose"+item, GroupName="Browser", Height=35,
                    Content=item==SignInBrowser.Separate ? "Separate Firefox" : item.ToString(),
                    ToolTip=item==SignInBrowser.Separate ? "Sign in without using your regular Firefox profile." :
                        item==SignInBrowser.Firefox ? "Use a regular Firefox tab outside containers." :
                        "Use your "+item+" sign-in. If access is blocked, try Separate Firefox.",
                    Style=(Style)main.FindResource("Quality"), FontSize=14, Tag=item };
                Grid.SetColumn(select,browsers.ColumnDefinitions.Count);
                browsers.ColumnDefinitions.Add(new ColumnDefinition {
                    Width=new GridLength(item==SignInBrowser.Separate ? 1.65 : 1,GridUnitType.Star)
                });
                select.Checked+=delegate(object sender,RoutedEventArgs e) {
                    SelectBrowser((SignInBrowser)((RadioButton)sender).Tag);
                };
                browsers.Children.Add(select);
            }
            note = Copy("",12);
            body.Children.Add(note);
            profiles=new StackPanel();
            body.Children.Add(profiles);
            var box = new StackPanel();
            scope = Copy(batch ? "One preview and one download" : "One video",0);
            scope.Foreground = accent;
            scope.FontWeight = FontWeights.SemiBold;
            if (batch) scope.ToolTip="Choose videos after the preview. Access expires after 15 minutes if you haven’t started the download.";
            box.Children.Add(scope);
            consent=Copy("",3);
            box.Children.Add(consent);
            body.Children.Add(new Border { Child=box, Background=BrushOf("#1E272C"), Padding=new Thickness(15,12,15,14), CornerRadius=new CornerRadius(10), Margin=new Thickness(0,16,0,0) });
            var actions = new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,22,0,0) };
            var style = (Style)main.FindResource(typeof(Button));
            cancel = new Button { Name="CancelLogin", Content="Cancel", Height=40, MinWidth=90, Style=style, Margin=new Thickness(0,0,10,0) };
            proceed = new Button { Name="OpenLogin", Content="Open Firefox", Foreground=BrushOf("#0C2821"), Background=accent, Height=40, MinWidth=150, Style=style };
            actions.Children.Add(cancel);
            actions.Children.Add(proceed);
            body.Children.Add(actions);
            poll = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
            poll.Tick += delegate { CheckWindow(); };
            cancel.Click += delegate { dialog.Close(); };
            dialog.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
                if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; dialog.Close(); }
            };
            // Opening a tab and authorizing the job are two distinct actions.
            proceed.PreviewMouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e) {
                if (e.ClickCount>1) e.Handled=true;
            };
            proceed.Click += delegate { Advance(); };
            var initial=(RadioButton)browsers.Children[0];
            foreach (RadioButton option in browsers.Children)
                if (BrowserProfile.Executable((SignInBrowser)option.Tag)!=null) { initial=option; break; }
            initial.IsChecked=true;
        }

        void SelectBrowser(SignInBrowser selected)
        {
            poll.Stop();
            DiscardSession();
            browser=selected;
            choice=null;
            profiles.Children.Clear();
            bool separate=selected==SignInBrowser.Separate;
            heading.Text="Choose a browser";
            note.Foreground=BrushOf("#CFD7E4");
            note.Text=separate
                ? "Sign in, then close the new window without signing out."
                : "Check your "+site+" account, then come back here.";
            consent.Text=separate
                ? "RipStream deletes the temporary profile and its cookies afterward."
                : "If you confirm, RipStream can read cookies for all sites in this "+browser+" profile.";
            proceed.Content="Open "+(separate ? "Firefox" : browser.ToString());
            proceed.IsEnabled=true;
        }

        bool ChooseProfile()
        {
            if (choice!=null) return true;
            if (BrowserProfile.Executable(browser)==null)
                throw new InvalidOperationException("Couldn’t find "+browser+". Choose another installed browser.");
            return OfferProfiles(BrowserProfile.Find(browser));
        }

        bool OfferProfiles(System.Collections.Generic.List<BrowserProfile> found)
        {
            if (found.Count==0)
                throw new InvalidOperationException("No regular "+browser+" profile found. Open "+browser+" first or choose Separate Firefox.");
            if (found.Count==1) { choice=found[0]; return true; }
            heading.Text="Choose a "+browser+" profile";
            note.Foreground=BrushOf("#CFD7E4");
            note.Text="Select the one you use for "+site+".";
            profiles.Children.Clear();
            foreach (var profile in found)
            {
                var name=new TextBlock { Text=profile.Name, TextTrimming=TextTrimming.CharacterEllipsis, MaxWidth=385 };
                var item=new RadioButton { Content=name, GroupName="Profile", Height=34, Tag=profile, FontSize=14,
                    ToolTip=profile.Name, Margin=new Thickness(0,4,0,0), Style=(Style)dialog.Owner.FindResource("Quality") };
                AutomationProperties.SetName(item,profile.Name);
                item.Checked+=delegate(object sender,RoutedEventArgs e) {
                    choice=(BrowserProfile)((RadioButton)sender).Tag;
                    proceed.IsEnabled=true;
                };
                profiles.Children.Add(item);
            }
            proceed.IsEnabled=false;
            return false;
        }

        void ConfirmTab()
        {
            profiles.Children.Clear();
            ConfirmAccount("Check your "+(site=="YouTube" ? "channel" : "account")+" in "+browser+" ("+choice.Name+").");
        }

        void ConfirmAccount(string instruction)
        {
            heading.Text="Use this "+site+" account?";
            note.Text=instruction;
            note.Foreground=BrushOf("#CFD7E4");
            proceed.Content=collection==null ? "Download "+format : "Preview with account";
            proceed.IsEnabled=true;
        }

        void CheckWindow()
        {
            if (session == null || session.IsOpen) return;
            poll.Stop();
            if (!session.Ready())
            {
                ShowError("Sign in again. Wait for "+site+" to load before closing Firefox.");
                return;
            }
            ConfirmAccount(collection!=null ? "You’ll choose which videos to download after the preview."
                : "If you didn’t finish signing in, cancel and try again.");
            dialog.Activate();
        }

        void Advance()
        {
            try
            {
                if (session == null)
                {
                    if (browser!=SignInBrowser.Separate && !ChooseProfile()) return;
                    session = collection==null?new LoginSession(link,choice):new LoginSession(collection,choice);
                    session.Launch();
                    if (choice!=null) { ConfirmTab(); return; }
                    browserBar.Visibility=Visibility.Collapsed;
                    heading.Text = "Finish signing in to "+site;
                    note.Text = (site=="YouTube" ? "Check your channel, then close" : "Once you’re signed in, close")
                        + " the new Firefox window without signing out.";
                    proceed.Content = "Check again";
                    poll.Start();
                    return;
                }
                if (poll.IsEnabled)
                {
                    CheckWindow();
                    if (poll.IsEnabled) {
                        heading.Text = "Waiting for Firefox to close";
                        note.Text = "Close the sign-in window and its pop-ups. Your regular windows can stay open.";
                        proceed.Content = "Check again";
                    }
                    return;
                }
                session.Approve();
                accepted = true;
                dialog.DialogResult = true;
            }
            catch (InvalidOperationException ex) { ShowError(ex.Message); }
            catch (Exception) { ShowError("Couldn’t open this browser profile. Check the installation or choose another browser."); }
        }

        void ShowError(string text)
        {
            poll.Stop();
            DiscardSession();
            browserBar.Visibility=Visibility.Visible;
            profiles.Children.Clear();
            choice=null;
            heading.Text = "Sign-in didn’t finish";
            note.Text = text;
            note.Foreground = BrushOf("#FFA59E");
            proceed.Content = "Retry sign-in";
            proceed.IsEnabled = true;
        }

        void DiscardSession()
        {
            if (session == null) return;
            session.Dispose();
            CleanupPending |= session.CleanupPending;
            session = null;
        }

        public LoginSession Ask()
        {
            try
            {
                if (dialog.ShowDialog() == true && accepted) return session;
                return null;
            }
            finally
            {
                poll.Stop();
                if (!accepted) DiscardSession();
            }
        }

        internal static void PendingCleanup(Window owner)
        {
            MessageBox.Show(owner, "Your temporary sign-in may still be on this PC. Close the separate Firefox window. If it’s already closed, restart RipStream to clear it.", "RipStream", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

