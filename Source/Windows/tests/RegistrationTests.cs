using System;
using System.Collections.Generic;
using Microsoft.Win32;
using State = Cutroom.BrowserRegistration.State;

#if !CUTROOM_TESTS
#error Registration tests must use the in-memory registry.
#endif

namespace Cutroom
{
    // BrowserRegistration.cs is compiled against these keys instead of Windows.
    internal static class MemoryRegistry
    {
        internal static MemoryKey CurrentUser = new MemoryKey();
        internal static MemoryKey ClassesRoot = CurrentUser.CreateSubKey(@"Software\Classes");
        internal static int Writes;
    }

    internal sealed class MemoryKey : IDisposable
    {
        readonly Dictionary<string, MemoryKey> children = new Dictionary<string, MemoryKey>();
        readonly Dictionary<string, object> values = new Dictionary<string, object>();
        internal bool DenyWrite;
        internal int SubKeyCount { get { return children.Count; } }
        internal int ValueCount { get { return values.Count; } }

        internal MemoryKey OpenSubKey(string path, bool writable = false)
        {
            MemoryKey result = this;
            foreach (var part in path.Split('\\'))
                if (!result.children.TryGetValue(part, out result)) return null;
            return result;
        }
        internal MemoryKey CreateSubKey(string path)
        {
            MemoryKey result = this;
            foreach (var part in path.Split('\\'))
            {
                if (!result.children.ContainsKey(part))
                {
                    result.children.Add(part, new MemoryKey());
                    MemoryRegistry.Writes++;
                }
                result = result.children[part];
            }
            return result;
        }
        internal void DeleteSubKey(string path, bool required = true)
        {
            int split = path.LastIndexOf('\\');
            var parent = split < 0 ? this : OpenSubKey(path.Substring(0, split));
            if (!parent.children.Remove(path.Substring(split + 1)) && required) throw new Exception("Missing key");
            MemoryRegistry.Writes++;
        }
        internal object GetValue(string name, object missing = null, RegistryValueOptions options = RegistryValueOptions.None)
        {
            object value;
            return values.TryGetValue(name, out value) ? value : missing;
        }
        internal RegistryValueKind GetValueKind(string name) { return RegistryValueKind.String; }
        internal void SetValue(string name, object value)
        {
            if (DenyWrite) throw new UnauthorizedAccessException();
            values[name] = value;
            MemoryRegistry.Writes++;
        }
        internal void DeleteValue(string name) { values.Remove(name); MemoryRegistry.Writes++; }
        public void Dispose() {}
    }

    internal static class RegistrationTests
    {
        const string Old = @"X:\Previous release\RipStream.exe";
        const string New = @"X:\New release\RipStream.exe";
        const string Handler = @"shell\open\command";
        static int checks;
        static MemoryKey Key { get { return MemoryRegistry.ClassesRoot.OpenSubKey("cutroom"); } }

        static void Check(bool ok, string test)
        {
            if (!ok) throw new Exception("Browser registration failed: " + test);
            checks++;
        }

        static void Reject(BrowserRegistration pending)
        {
            int writes = MemoryRegistry.Writes;
            try { pending.Apply((from, to) => true); throw new Exception("Unexpected change"); }
            catch (InvalidOperationException) {}
            Check(MemoryRegistry.Writes == writes, "rejected action left the registration intact");
        }

        static void Main()
        {
            var initial = BrowserRegistration.Read(Old);
            Check(initial.Status == State.Off, "fresh install");
            initial.Apply(null);
            Check(BrowserRegistration.Read(Old).Status == State.On, "enabled");
            Check((string)Key.GetValue("Owner") == "Cutroom.LinkViewer.1" &&
                (string)Key.OpenSubKey(Handler).GetValue("") == "\"" + Old + "\" \"%1\"", "legacy command");
            Reject(initial);

            var move = BrowserRegistration.Read(New);
            Check(move.Status == State.OtherCopy, "missing previous executable still recognized");
            int before = MemoryRegistry.Writes;
            move.Apply((from, to) => {
                Check(from == Old && to == New, "both paths shown");
                return false;
            });
            Check(before == MemoryRegistry.Writes, "decline leaves all values intact");

            var command = Key.OpenSubKey(Handler);
            command.DenyWrite = true;
            try { move.Apply((from, to) => true); throw new Exception("Expected write failure"); }
            catch (UnauthorizedAccessException) {}
            command.DenyWrite = false;
            Check(BrowserRegistration.Read(Old).Status == State.On, "write failure restores old icon and handler");

            var staleDisable = BrowserRegistration.Read(Old);
            move.Apply((from, to) => true);
            Check(BrowserRegistration.Read(New).Status == State.On &&
                (string)command.GetValue("") == "\"" + New + "\" \"%1\"" &&
                (string)Key.OpenSubKey("DefaultIcon").GetValue("") == "\"" + New + "\",0", "switch in place");
            Reject(staleDisable);
            Reject(move);
            BrowserRegistration.Read(Old).Apply((from, to) => true);
            Check(BrowserRegistration.Read(Old).Status == State.On, "rollback");

            foreach (Action<MemoryKey> change in new Action<MemoryKey>[] {
                key => key.SetValue("Owner", "Other"),
                key => key.DeleteValue("URL Protocol"),
                key => key.SetValue("", "Other app"),
                key => key.OpenSubKey(Handler).SetValue("", "\"" + Old + "\" \"%1\" --extra"),
                key => key.OpenSubKey(Handler).SetValue("DelegateExecute", "Other"),
                key => key.OpenSubKey("DefaultIcon").SetValue("", "unrecognized"),
                key => key.CreateSubKey(@"shell\other"),
                key => {
                    key.OpenSubKey(Handler).SetValue("", "\"X:\\Other.exe\" \"%1\"");
                    key.OpenSubKey("DefaultIcon").SetValue("", "\"X:\\Other.exe\",0");
                }
            })
            {
                var staleSwitch = BrowserRegistration.Read(New);
                var disable = BrowserRegistration.Read(Old);
                change(Key);
                Check(BrowserRegistration.Read(New).Status == State.InUse, "unrecognized registration");
                Reject(staleSwitch);
                Reject(disable);
                Reject(BrowserRegistration.Read(New));
                MemoryRegistry.ClassesRoot.DeleteSubKey("cutroom");
                BrowserRegistration.Read(Old).Apply(null);
            }

            BrowserRegistration.Read(Old).Apply(null);
            Check(Key == null, "disabled current copy");
            MemoryRegistry.ClassesRoot = new MemoryKey();
            MemoryRegistry.ClassesRoot.CreateSubKey("cutroom");
            Check(BrowserRegistration.Read(New).Status == State.InUse, "machine registration blocked");
            Reject(BrowserRegistration.Read(New));
            Console.WriteLine("Browser registration checks passed " + checks);
        }
    }
}
