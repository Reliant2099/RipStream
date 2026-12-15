# Windows PowerShell 5.1. Verify a local RipStream Setup build on a private
# desktop. Supply the build's SHA256SUMS.txt beside it, or its known test hash.
# .\test_setup_ui.ps1 -InstallerPath C:\QA\RipStream-Setup-1.6.4-x64.exe -OutputPath C:\QA\shots
param(
    [Parameter(Mandatory=$true)][string]$InstallerPath,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedSha256,
    [string]$OutputPath,
    [switch]$Public
)
$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $InstallerPath
$info = $exe.VersionInfo
if ($exe.Name -cnotmatch '^RipStream-Setup-\d+\.\d+\.\d+-x64\.exe$' -or
    $exe.Name -cne "RipStream-Setup-$($info.ProductVersion.Trim())-x64.exe" -or
    $info.ProductName.Trim() -cne 'RipStream' -or $info.FileDescription.Trim() -cne 'RipStream Setup' -or
    $exe.FullName.StartsWith('\\') -or $exe.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Expected a local, versioned RipStream Setup executable.'
}
if (!$ExpectedSha256) {
    $record = Get-Content -Raw -LiteralPath (Join-Path $exe.DirectoryName 'SHA256SUMS.txt')
    if ($record.Trim() -notmatch ('^([0-9a-f]{64})  ' + [regex]::Escape($exe.Name) + '$')) {
        throw 'Expected the checksum file for this Setup build.'
    }
    $ExpectedSha256 = $Matches[1]
}
if ($OutputPath) { $OutputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath) }
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
Add-Type -ReferencedAssemblies 'System.Drawing',"$wpf\UIAutomationClient.dll","$wpf\UIAutomationTypes.dll","$wpf\WindowsBase.dll" -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

public static class RipStreamWizardTest {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int size;
        public string reserved, desktop, title;
        public int x,y,w,h,cols,rows,fill,flags;
        public short show,bytes;
        public IntPtr ptr,input,output,error;
    }
    struct ProcessInfo { public IntPtr process,thread; public int pid,tid; }
    struct Rect { public int left,top,right,bottom; }
    delegate bool Visit(IntPtr window, IntPtr data);
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,int flags,int access,IntPtr security);
    [DllImport("user32",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr desktop,Visit visit,IntPtr data);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr parent,Visit visit,IntPtr data);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr handle);
    [DllImport("user32",SetLastError=true)] static extern bool PostMessage(IntPtr h,int message,IntPtr w,IntPtr l);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h,int message,int w,StringBuilder l);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int length);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h,IntPtr dc,int flags);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcess(string file,string args,IntPtr p,IntPtr t,bool inherit,int flags,IntPtr env,string dir,ref Startup startup,out ProcessInfo info);
    [DllImport("kernel32",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr security,string name);
    [DllImport("kernel32",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32")] static extern bool TerminateJobObject(IntPtr job,int code);
    [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr process,int code);
    [DllImport("kernel32",SetLastError=true)] static extern int ResumeThread(IntPtr thread);
    [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr handle,int ms);
    [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr handle,out int code);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);

    static Exception Failure(string operation) {
        return new InvalidOperationException(operation + ": " + new Win32Exception().Message);
    }
    static string Class(IntPtr h) {
        var name = new StringBuilder(128);
        GetClassName(h,name,name.Capacity);
        return name.ToString();
    }
    static string Text(IntPtr h) {
        return AutomationElement.FromHandle(h).Current.Name.Replace("&","").Trim().Trim('<','>').Trim();
    }
    const string Destination = @"C:\RipStreamTest\RipStream";
    // Inno exposes the checklist and the Ready summary as single UIA elements.
    // Read the two list rows and the summary directly from their own controls.
    static string ReadControl(IntPtr h, int message, int parameter) {
        var buffer = new StringBuilder(2048);
        SendMessage(h,message,parameter,buffer);
        return buffer.ToString().Replace("&","");
    }
    [ThreadStatic] static int wizardId;
    static void Page(IntPtr desktop,string heading,string button,string action,string screenshot,bool online=false) {
        bool confirm = action == "Yes";
        var timer = Stopwatch.StartNew();
        var seen = new List<string>();
        // Give the loader more time to verify and unpack a full candidate.
        int timeout = wizardId == 0 ? 45000 : 10000;
        while (timer.ElapsedMilliseconds < timeout) {
            IntPtr form = IntPtr.Zero;
            EnumDesktopWindows(desktop,delegate(IntPtr h,IntPtr data) {
                if (IsWindowVisible(h) && IsWindowEnabled(h) &&
                    (confirm ? Class(h) == "TTaskDialogForm" || Class(h) == "#32770" : Class(h) == "TWizardForm")) {
                    int id = AutomationElement.FromHandle(h).Current.ProcessId;
                    if (wizardId == 0) wizardId = id;
                    if (wizardId == id) form = h;
                }
                return true;
            },IntPtr.Zero);
            if (form != IntPtr.Zero) {
                var buttons = new Dictionary<string,IntPtr>();
                seen.Clear();
                seen.Add(Text(form));
                EnumChildWindows(form,delegate(IntPtr h,IntPtr data) {
                    if (!IsWindowVisible(h)) return true;
                    string kind = Class(h), text = Text(h);
                    seen.Add(text);
                    if (kind == "TNewCheckListBox") {
                        int count = SendMessage(h,0x18b,0,null).ToInt32(); // LB_GETCOUNT
                        for (int i=0; i<count; i++) {
                            int length = SendMessage(h,0x18a,i,null).ToInt32(); // LB_GETTEXTLEN
                            if (length > 0 && length < 2048) seen.Add(ReadControl(h,0x189,i)); // LB_GETTEXT
                        }
                    }
                    if (kind == "TRichEditViewer" || kind == "TNewMemo")
                        seen.Add(ReadControl(h,0xd,2048)); // WM_GETTEXT
                    if ((kind == "TNewButton" || kind == "Button") && IsWindowEnabled(h)) buttons[text] = h;
                    return true;
                },IntPtr.Zero);
                if (seen.Contains(heading) && buttons.ContainsKey(button) && buttons.ContainsKey(action)) {
                    if (action == "Next" && buttons.ContainsKey("Install")) throw new Exception("Unexpected Install control");
                    if (heading == "Select Additional Tasks" && (!seen.Contains("Add a RipStream shortcut to my desktop") ||
                        !seen.Contains("Add the sample folder to the Start menu"))) throw new Exception("Missing optional shortcuts");
                    if (heading == "Ready to Install") {
                        string summary = String.Join(" ",seen);
                        if (!summary.Contains(Destination)) throw new Exception("Missing test destination on Ready");
                        if (online && (!summary.Contains("Choose Install") || !summary.Contains("GitHub") ||
                            !summary.Contains("188 MB") || !summary.Contains("FFmpeg") ||
                            !summary.Contains("yt-dlp") || !summary.Contains("Deno")))
                            throw new Exception("Missing download details on Ready");
                        // A fresh install starts unchecked. Upgrades remember each choice.
                        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\RipStream.Desktop_is1";
                        var prior = Microsoft.Win32.Registry.GetValue(key, "Inno Setup: Selected Tasks", "") as string;
                        var selected = new HashSet<string>((prior ?? "").Split(','), StringComparer.OrdinalIgnoreCase);
                        if (summary.Contains("Add a RipStream shortcut") != selected.Contains("desktopicon") ||
                            summary.Contains("Add the sample folder") != selected.Contains("sample"))
                            throw new Exception("Ready summary differs from saved shortcut selections");
                    }
                    if (screenshot != null) Capture(form,screenshot);
                    IntPtr target = buttons[action];
                    if ((action != "Next" && action != "Back" && action != "Cancel" && action != "Yes") ||
                        Text(target) != action || !IsWindowVisible(target) || !IsWindowEnabled(target))
                        throw new Exception("Unexpected wizard action");
                    // Inno's TNewButton lacks UIA InvokePattern. BM_CLICK targets only
                    // the identified control and sends no desktop keyboard or mouse input.
                    if (!PostMessage(target,0xf5,IntPtr.Zero,IntPtr.Zero)) throw Failure("Click " + action);
                    Console.WriteLine("PASS " + heading + " -> " + action);
                    return;
                }
            }
            Thread.Sleep(125);
        }
        throw new Exception("Missing wizard page or navigation controls for " + heading);
    }
    static void Capture(IntPtr h,string path) {
        Rect rect;
        if (!GetWindowRect(h,out rect)) throw new Exception("Wizard bounds unavailable");
        using (var image = new Bitmap(rect.right-rect.left,rect.bottom-rect.top,PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(image)) {
                var dc = g.GetHdc();
                try { if (!PrintWindow(h,dc,2)) throw new Exception("Wizard capture failed"); }
                finally { g.ReleaseHdc(dc); }
            }
            using (var output = new FileStream(path,FileMode.CreateNew)) image.Save(output,ImageFormat.Png);
        }
    }
    public static void Run(string file,string output,bool online) {
        string name = "RipStreamTest-" + Guid.NewGuid().ToString("N");
        if (Directory.Exists(Destination) || File.Exists(Destination)) throw new Exception("Test destination already exists");
        var desktop = CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xc7,IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw Failure("Create private desktop");
        var job = CreateJobObject(IntPtr.Zero,null);
        ProcessInfo pi = new ProcessInfo();
        bool passed = false;
        try {
            if (job == IntPtr.Zero) throw Failure("Create wizard job");
            if (!String.IsNullOrEmpty(output)) Directory.CreateDirectory(output);
            var startup = new Startup { size = Marshal.SizeOf(typeof(Startup)), desktop = name };
            // A synthetic destination keeps personal paths out of Ready and screenshots.
            string command = "\"" + file + "\" /SP- /NORESTART /DIR=\"" + Destination + "\"";
            if (!CreateProcess(file,command,IntPtr.Zero,IntPtr.Zero,false,4,IntPtr.Zero,Path.GetDirectoryName(file),ref startup,out pi))
                throw Failure("Start setup");
            // Keep the loader and extracted wizard together for cleanup even on test failure.
            if (!AssignProcessToJobObject(job,pi.process)) {
                var error = Failure("Assign wizard job");
                TerminateProcess(pi.process,1);
                throw error;
            }
            if (ResumeThread(pi.thread) == -1) throw Failure("Resume wizard");
            Exception failure = null;
            Thread worker = new Thread(delegate() {
                try {
                    if (!SetThreadDesktop(desktop)) throw Failure("Use private desktop");
                    Func<string,string> shot = key => String.IsNullOrEmpty(output) ? null : Path.Combine(output,key+".png");
                    Page(desktop,"Welcome to RipStream","Next","Next",shot("welcome"));
                    Page(desktop,"Select Additional Tasks","Back","Next",shot("tasks"));
                    Page(desktop,"Ready to Install","Install","Back",shot("ready"),online);
                    Page(desktop,"Select Additional Tasks","Next","Cancel",null);
                    Page(desktop,"Exit Setup","No","Yes",null);
                } catch (Exception e) { failure = e; }
            });
            worker.IsBackground = true;
            worker.Start();
            if (!worker.Join(90000)) throw new TimeoutException("Wizard timed out");
            if (failure != null) throw failure;
            int code;
            if (WaitForSingleObject(pi.process,15000) != 0 || !GetExitCodeProcess(pi.process,out code) || code != 2)
                throw new Exception("Expected Setup cancellation before installation (exit 2)");
            if (Directory.Exists(Destination) || File.Exists(Destination)) throw new Exception("Setup created the test destination");
            passed = true;
            Console.WriteLine("PASS Setup canceled before installation");
        } finally {
            if (!passed && job != IntPtr.Zero) TerminateJobObject(job,1);
            CloseHandle(pi.thread);
            CloseHandle(pi.process);
            CloseHandle(job);
            CloseDesktop(desktop);
        }
    }
}
'@
$stream = [IO.File]::OpenRead($exe.FullName)
try {
    if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $ExpectedSha256) {
        throw 'Installer checksum mismatch.'
    }
    [RipStreamWizardTest]::Run($exe.FullName,$OutputPath,$Public.IsPresent)
} finally { $stream.Dispose() }
