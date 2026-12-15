using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cutroom
{
    internal sealed class SignInDialog
    {
        readonly SocialLink link;
        readonly string site;
        readonly Window dialog;
        readonly Button proceed, cancel;
        readonly TextBlock heading, note, hint;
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

        public SignInDialog(Window main, SocialLink target, string output)
        {
            link = target;
            site = link.Site;
            format = output;
            var body = new StackPanel { Margin = new Thickness(26,22,26,24) };
            dialog = new Window {
                Owner = main, Title = "Sign in to " + site, Width = 505,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height - 24,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Background = main.Background, Foreground = Brushes.White, FontFamily = main.FontFamily,
                Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
            };
            var accent = (Brush)main.FindResource("Mint");
            var summary = Copy(site + "   /   " + format + "   /   One video",0);
            summary.Foreground = accent;
            summary.FontWeight = FontWeights.SemiBold;
            body.Children.Add(summary);
            heading = new TextBlock { Text="Sign in for this conversion", FontSize=23, FontWeight=FontWeights.SemiBold,
                Margin=new Thickness(0,5,0,0), TextWrapping=TextWrapping.Wrap };
            body.Children.Add(heading);
            note = Copy("A separate Firefox window will open " + new Uri(LoginSession.LoginUrl(site)).Host
                + ". Sign in there, complete any verification and close that window.",12);
            body.Children.Add(note);
            var box = new StackPanel();
            var label = Copy("One-time access",0);
            label.Foreground = accent;
            label.FontWeight = FontWeights.SemiBold;
            box.Children.Add(label);
            box.Children.Add(Copy(
                "If you confirm, RipStream’s downloader uses the sign-in cookies from this temporary window for one video. RipStream then deletes the temporary profile. Your regular Firefox profile stays separate.",5));
            body.Children.Add(new Border { Child=box, Background=BrushOf("#1E272C"), Padding=new Thickness(15,12,15,14), CornerRadius=new CornerRadius(10), Margin=new Thickness(0,16,0,0) });
            hint = Copy("Use this only for authorized downloads. Sites can restrict accounts for automated downloads. Protected media stays unavailable.",14);
            hint.Foreground = BrushOf("#BFC9D6");
            body.Children.Add(hint);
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
            proceed.Click += delegate { Advance(); };
        }

        void CheckWindow()
        {
            if (session == null || session.IsOpen) return;
            poll.Stop();
            heading.Text = "Use this sign-in once?";
            note.Text = "If you finished signing in to " + site + ", continue to convert the selected video to " + format
                + ". If you didn’t finish, choose Cancel and start again.";
            hint.Text = "Closing Firefox does not verify your account. The site will check access when you convert.";
            hint.Foreground = BrushOf("#BFC9D6");
            proceed.Content = "Convert to " + format;
            proceed.IsEnabled = true;
            dialog.Activate();
        }

        void Advance()
        {
            try
            {
                if (session == null)
                {
                    if (LoginSession.Firefox == null)
                    {
                        ShowError("Firefox is required for sign-in. Public links and local files still work without it.");
                        return;
                    }
                    session = new LoginSession(link);
                    session.Launch();
                    heading.Text = "Finish in Firefox";
                    note.Text = "Use only this sign-in window for " + site + ". Enter any password or verification code on the site itself. Close that window when you’re done.";
                    proceed.Content = "Waiting for Firefox…";
                    proceed.IsEnabled = false;
                    hint.Text = "Keep RipStream open. Close the separate Firefox window to continue or cancel.";
                    poll.Start();
                    return;
                }
                session.Approve();
                accepted = true;
                dialog.DialogResult = true;
            }
            catch (InvalidOperationException ex) { ShowError(ex.Message); }
            catch (Exception) { ShowError("Couldn’t open the temporary Firefox session. Cancel and try again, or use Local file."); }
        }

        void ShowError(string text)
        {
            hint.Text = text;
            hint.Foreground = BrushOf("#FFA59E");
            proceed.IsEnabled = false;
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
                if (!accepted && session != null) {
                    session.Dispose();
                    CleanupPending = session.CleanupPending;
                }
            }
        }
    }
}

