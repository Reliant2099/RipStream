using System;
using System.IO;
using Microsoft.Win32;
#if CUTROOM_TESTS
using Registry = Cutroom.MemoryRegistry;
using RegistryKey = Cutroom.MemoryKey;
#endif

namespace Cutroom
{
    // An F1 action is bound to the exact registration shown to the user.
    internal sealed class BrowserRegistration
    {
        internal enum State { Off, On, OtherCopy, InUse, Unavailable }
        const string Scheme = @"Software\Classes\cutroom";
        const string Marker = "Cutroom.LinkViewer.1";
        const string Description = "URL:Open in RipStream";
        const string Handler = @"shell\open\command";
        const string Argument = "\" \"%1\"";
        internal readonly State Status;
        readonly string app, previous;

        BrowserRegistration(string current, State status, string registered = null)
        {
            app = current;
            Status = status;
            previous = registered;
        }

        static string Command(string path) { return "\"" + path + Argument; }
        static string Icon(string path) { return "\"" + path + "\",0"; }

        static string Text(RegistryKey key, string name)
        {
            var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            return value != null && key.GetValueKind(name) == RegistryValueKind.String ? value : null;
        }

        // Older portable releases wrote exactly this layout. Never execute or even
        // probe the previous path. It can be gone, and it came from the registry.
        static string OwnedPath(RegistryKey key, string current)
        {
            if (key == null || key.ValueCount != 3 || key.SubKeyCount != 2 ||
                Text(key, "Owner") != Marker || Text(key, "") != Description || Text(key, "URL Protocol") != "")
                return null;
            using (var shell = key.OpenSubKey("shell"))
            using (var open = key.OpenSubKey(@"shell\open"))
            using (var command = key.OpenSubKey(Handler))
            using (var icon = key.OpenSubKey("DefaultIcon"))
            {
                if (shell == null || shell.ValueCount != 0 || shell.SubKeyCount != 1 ||
                    open == null || open.ValueCount != 0 || open.SubKeyCount != 1 ||
                    command == null || command.ValueCount != 1 || command.SubKeyCount != 0 ||
                    icon == null || icon.ValueCount != 1 || icon.SubKeyCount != 0) return null;
                string line = Text(command, "");
                if (String.IsNullOrEmpty(line) || line.Length <= Argument.Length + 1 ||
                    line[0] != '"' || !line.EndsWith(Argument, StringComparison.Ordinal)) return null;
                string path = line.Substring(1, line.Length - 1 - Argument.Length);
                if (path.IndexOf('"') >= 0 || !Path.IsPathRooted(path) || Path.GetFullPath(path) != path ||
                    Text(icon, "") != Icon(path)) return null;
                if (!String.Equals(path, current, StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(Path.GetFileName(path), "RipStream.exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                return path;
            }
        }

        internal static BrowserRegistration Read(string current = null)
        {
            try {
                if (current == null) current = Path.GetFullPath(typeof(BrowserRegistration).Assembly.Location);
                using (var local = Registry.CurrentUser.OpenSubKey(Scheme))
                using (var combined = Registry.ClassesRoot.OpenSubKey("cutroom"))
                {
                    if (local == null) return new BrowserRegistration(current, combined == null ? State.Off : State.InUse);
                    string path = OwnedPath(local, current);
                    if (path == null || OwnedPath(combined, current) != path)
                        return new BrowserRegistration(current, State.InUse);
                    return new BrowserRegistration(current,
                        String.Equals(path, current, StringComparison.OrdinalIgnoreCase) ? State.On : State.OtherCopy, path);
                }
            } catch (Exception) { return new BrowserRegistration(current, State.Unavailable); }
        }

        internal void Apply(Func<string, string, bool> confirmSwitch)
        {
            if (Status == State.OtherCopy && !confirmSwitch(previous, app)) return;
            var latest = Read(app);
            if (latest.Status != Status || latest.previous != previous || Status == State.InUse || Status == State.Unavailable)
                throw new InvalidOperationException("The browser link setting changed or is unavailable.");
            if (Status == State.Off)
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Scheme))
                {
                    if (key.ValueCount != 0 || key.SubKeyCount != 0) throw new InvalidOperationException();
                    key.SetValue("Owner", Marker);
                    key.SetValue("", Description);
                    key.SetValue("URL Protocol", "");
                    using (var icon = key.CreateSubKey("DefaultIcon")) icon.SetValue("", Icon(app));
                    using (var command = key.CreateSubKey(Handler)) command.SetValue("", Command(app));
                }
                return;
            }
            using (var key = Registry.CurrentUser.OpenSubKey(Scheme, true))
            {
                if (OwnedPath(key, app) != previous) throw new InvalidOperationException();
                if (Status == State.OtherCopy)
                {
                    // Keep the existing handler until the icon is written. Open both
                    // keys first so a read-only command cannot cause a partial switch.
                    using (var icon = key.OpenSubKey("DefaultIcon", true))
                    using (var command = key.OpenSubKey(Handler, true))
                    {
                        if (icon == null || command == null || Text(icon, "") != Icon(previous) ||
                            Text(command, "") != Command(previous)) throw new InvalidOperationException();
                        icon.SetValue("", Icon(app));
                        try { command.SetValue("", Command(app)); }
                        catch {
                            if (Text(icon, "") == Icon(app)) icon.SetValue("", Icon(previous));
                            throw;
                        }
                    }
                    return;
                }
                key.DeleteSubKey(Handler);
                key.DeleteSubKey(@"shell\open");
                key.DeleteSubKey("shell");
                key.DeleteSubKey("DefaultIcon");
                key.DeleteValue("URL Protocol");
                key.DeleteValue("Owner");
                key.DeleteValue("");
                if (key.ValueCount != 0 || key.SubKeyCount != 0) return;
            }
            Registry.CurrentUser.DeleteSubKey(Scheme, false);
        }
    }
}
