// c.exe - the Windows side of claude-sessions, for WSL users of Windows Terminal.
//
// Press Win+R and type `c <words>`. If the best match is a Claude session
// that's open in a Windows Terminal tab, that tab comes to the front. If a few
// open sessions match about as well, a small list lets you pick one. Anything
// else opens a new terminal window running `c <words>`, to resume an older one.
//
//   c [-a] [words...[!]]   search (-a: skip open sessions, always open a terminal;
//                          a ! at the end: no choosing, take the best match)
//   c restore, c pins, c pin all, c unpin N, c ?
//                          run that command in a new terminal window
//   c -s words             search, even when the first word is one of those
//   c --tray               stay in the tray and keep WSL ready, so searches are instant
//   c --start              start the tray helper in the background (if it isn't running)
//   c --quit               close the tray helper
//   c --focus PID NAME [--windows]
//                          bring the tab running that claude process to the front
//                          (--windows: it's Claude Code for Windows, not WSL)
//   c --raise PID NAME [--windows] [--marker TEXT]
//                          what the copy started as administrator does to switch to
//                          a tab in an administrator window (--marker: the tab's title
//                          was set to TEXT to find it)
//   c --elevated           exit 0 if this runs as administrator, 1 if not
//   c --in-tray ARGS...    have the tray helper handle ARGS (5 if it isn't running)
//   c --live               print the pids of running Claude Code for Windows sessions
//                          ("PID admin" for one running as administrator)
//   c --tabs               list Windows Terminal tabs as "window<TAB>position<TAB>title"
//   c --title PID TEXT     set the title of a Claude Code for Windows session's console
//   c -n [words...]        print what it would do instead (for testing from a terminal)
//
// Settings are read from c.ini next to the exe, which install.sh writes.
// It builds with the C# compiler that ships with Windows (.NET Framework 4):
//   csc /target:winexe /r:<WPF dir>\UIAutomationClient.dll /r:<WPF dir>\UIAutomationTypes.dll c.cs

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("claude-sessions")]
[assembly: System.Reflection.AssemblyProduct("claude-sessions")]

static class Native
{
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] public static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] public static extern bool FreeConsole();
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool SetConsoleTitle(string title);
    [DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll")] public static extern uint GetProcessId(IntPtr process);
    public const int SW_RESTORE = 9;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string lpVerb, lpFile, lpParameters, lpDirectory;
        public int nShow;
        public IntPtr hInstApp, lpIDList;
        public string lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon, hProcess;
    }
}

class Config
{
    public string Dir = "", Distro = "", Shell = "/bin/bash", Script = "", Profile = "";
    public List<string> Env = new List<string>();

    public static Config Load()
    {
        var c = new Config();
        c.Dir = Path.GetDirectoryName(Application.ExecutablePath);
        string file = Path.Combine(c.Dir, "c.ini");
        if (!File.Exists(file)) return c;
        foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
        {
            string line = raw.Trim();
            int eq = line.IndexOf('=');
            if (line.StartsWith("#") || eq < 0) continue;
            string key = line.Substring(0, eq).Trim(), val = line.Substring(eq + 1).Trim();
            if (key == "distro") c.Distro = val;
            else if (key == "shell") c.Shell = val;
            else if (key == "script") c.Script = val;
            else if (key == "profile") c.Profile = val;
            else if (key == "env") c.Env.Add(val);
        }
        return c;
    }
}

static class Cmd
{
    // One argument for a Windows command line (the CommandLineToArgvW rules).
    public static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        var sb = new StringBuilder("\"");
        int slashes = 0;
        foreach (char ch in a)
        {
            if (ch == '\\') { slashes++; continue; }
            sb.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
            slashes = 0;
            sb.Append(ch);
        }
        sb.Append('\\', slashes * 2);
        return sb.Append('"').ToString();
    }

    public static string Join(IEnumerable<string> args) { return string.Join(" ", args.Select(Quote)); }

    // One word for a POSIX shell.
    public static string Sh(string s) { return "'" + s.Replace("'", "'\\''") + "'"; }
}

// Talks to `claude-sessions --serve` running in WSL. Starting wsl.exe takes
// about a second, so the tray helper keeps one running.
class Backend : IDisposable
{
    readonly Config cfg;
    readonly object gate = new object();
    Process proc;
    Stream input;
    StreamReader output;

    public Backend(Config cfg) { this.cfg = cfg; }

    void Start()
    {
        var args = new List<string>();
        if (cfg.Distro != "") { args.Add("-d"); args.Add(cfg.Distro); }
        args.Add("-e");
        if (cfg.Env.Count > 0) { args.Add("env"); args.AddRange(cfg.Env); }
        args.Add(cfg.Script);
        args.Add("--serve");
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsl.exe"), Cmd.Join(args));
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = new UTF8Encoding(false);
        psi.StandardErrorEncoding = new UTF8Encoding(false);
        psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        proc = Process.Start(psi);
        proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Program.Log("wsl: " + e.Data); };
        proc.BeginErrorReadLine();
        input = proc.StandardInput.BaseStream;
        output = proc.StandardOutput;
    }

    public List<string> Ask(params string[] fields)
    {
        lock (gate)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    if (proc == null || proc.HasExited) Start();
                    string line = string.Join("\t", fields.Select(f => f.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')));
                    byte[] bytes = new UTF8Encoding(false).GetBytes(line + "\n");
                    input.Write(bytes, 0, bytes.Length);
                    input.Flush();
                    var read = Task.Run(() => ReadReply());
                    if (read.Wait(TimeSpan.FromSeconds(attempt == 1 ? 15 : 30)) && read.Result != null) return read.Result;
                }
                catch (IOException) { }
                catch (AggregateException) { }
                catch (InvalidOperationException) { }
                Stop();
                if (attempt == 2) throw new Exception("No answer from " + cfg.Script + " in WSL (" + cfg.Distro + ").");
            }
        }
    }

    List<string> ReadReply()
    {
        var lines = new List<string>();
        string line;
        while ((line = output.ReadLine()) != null)
        {
            if (line.Length == 0) return lines;
            lines.Add(line);
        }
        return null;
    }

    void Stop()
    {
        if (proc == null) return;
        try
        {
            input.Close();
            if (!proc.WaitForExit(1500)) proc.Kill();
        }
        catch (Exception) { }
        proc = null;
    }

    public void Dispose() { lock (gate) Stop(); }
}

class Candidate
{
    public int Pid;
    public string Name, Title, Detail, Id;
    public bool Windows;  // Claude Code for Windows, not WSL

    public static Candidate Parse(string line)
    {
        string[] f = line.Split('\t');
        int pid;
        if (f.Length < 5 || !int.TryParse(f[0], out pid)) return null;
        return new Candidate { Pid = pid, Name = f[1], Title = f[2], Detail = f[3], Id = f[4],
                               Windows = f.Length > 5 && f[5] == "w" };
    }
}

// Sessions of Claude Code for Windows (run from PowerShell or cmd). WSL can't
// see Windows processes, so this side says which ones are running.
static class WindowsSessions
{
    static string Dir
    {
        get
        {
            string config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrEmpty(config))
                config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
            return Path.Combine(config, "sessions");
        }
    }

    static readonly System.Text.RegularExpressions.Regex PidField =
        new System.Text.RegularExpressions.Regex("\"pid\"\\s*:\\s*(\\d+)");
    static readonly System.Text.RegularExpressions.Regex StartField =
        new System.Text.RegularExpressions.Regex("\"procStart\"\\s*:\\s*\"(\\d+)\"");

    // A pid file can outlive its process (a crash or a reboot), and pids get
    // reused, so the process's start time has to match the one recorded.
    public static List<int> Running()
    {
        var pids = new List<int>();
        string[] files;
        try { files = Directory.GetFiles(Dir, "*.json"); }
        catch (IOException) { return pids; }
        catch (UnauthorizedAccessException) { return pids; }
        foreach (string f in files)
        {
            try
            {
                string text = File.ReadAllText(f);
                var pid = PidField.Match(text);
                if (!pid.Success) continue;
                int id = int.Parse(pid.Groups[1].Value);
                using (var proc = Process.GetProcessById(id))
                {
                    var start = StartField.Match(text);
                    if (start.Success)
                    {
                        long recorded = long.Parse(start.Groups[1].Value), actual;
                        try { actual = proc.StartTime.ToFileTimeUtc(); }
                        catch (Exception) { actual = recorded; }  // can't read it (elevated): trust the file
                        if (Math.Abs(actual - recorded) > 10000000) continue;  // more than a second apart
                    }
                    pids.Add(id);
                }
            }
            catch (ArgumentException) { }  // no such process
            catch (InvalidOperationException) { }  // it exited
            catch (IOException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
        }
        return pids;
    }

    // True if the process runs as administrator. Windows doesn't let a normal
    // program look at the tabs of an administrator Windows Terminal window or
    // attach to its consoles.
    public static bool Elevated(int pid)
    {
        IntPtr process = Native.OpenProcess(0x1000, false, pid);  // PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return false;
        try
        {
            IntPtr token;
            if (!Native.OpenProcessToken(process, 0x0008, out token)) return false;  // TOKEN_QUERY
            try
            {
                int elevated, returned;
                return Native.GetTokenInformation(token, 20, out elevated, 4, out returned) && elevated != 0;  // TokenElevation
            }
            finally { Native.CloseHandle(token); }
        }
        finally { Native.CloseHandle(process); }
    }

    static readonly object consoleLock = new object();

    // Sets the title of the console a Windows claude process runs in, which
    // Windows Terminal shows on its tab.
    public static bool SetTitle(int pid, string title)
    {
        lock (consoleLock)
        {
            Native.FreeConsole();
            if (!Native.AttachConsole((uint)pid))
            {
                Program.Log("AttachConsole " + pid + ": error " + Marshal.GetLastWin32Error());
                return false;
            }
            try
            {
                Native.SetConsoleCtrlHandler(IntPtr.Zero, true);  // a Ctrl+C there mustn't end us
                return Native.SetConsoleTitle(title);
            }
            finally
            {
                Native.FreeConsole();
                Native.SetConsoleCtrlHandler(IntPtr.Zero, false);
            }
        }
    }
}

class Tab
{
    public AutomationElement Window, Item;  // Item is null when the window hides its tab row
    public IntPtr Hwnd;
    public string Name;

    public string CurrentName()
    {
        try { return (Item ?? Window).Current.Name; }
        catch (Exception) { return null; }
    }
}

static class Terminal
{
    static readonly Condition WindowCondition =
        new PropertyCondition(AutomationElement.ClassNameProperty, "CASCADIA_HOSTING_WINDOW_CLASS");
    static readonly Condition TabCondition =
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);

    public static List<Tab> Tabs()
    {
        var tabs = new List<Tab>();
        foreach (AutomationElement w in AutomationElement.RootElement.FindAll(TreeScope.Children, WindowCondition))
        {
            try
            {
                var hwnd = new IntPtr(w.Current.NativeWindowHandle);
                var items = w.FindAll(TreeScope.Descendants, TabCondition);
                if (items.Count == 0)
                    tabs.Add(new Tab { Window = w, Hwnd = hwnd, Name = w.Current.Name });
                foreach (AutomationElement t in items)
                    tabs.Add(new Tab { Window = w, Item = t, Hwnd = hwnd, Name = t.Current.Name });
            }
            catch (ElementNotAvailableException) { }
        }
        return tabs;
    }

    // Claude Code titles its tab "<status symbol> <session name>".
    public static string SessionName(string title)
    {
        if (title == null) return "";
        int space = title.IndexOf(' ');
        if (space > 0 && space <= 2 && !title.Substring(0, space).Any(char.IsLetterOrDigit))
            return title.Substring(space + 1);
        return title;
    }

    // Windows doesn't let a normal program bring a window that runs as
    // administrator to the front, or restore it from minimized.
    public static bool OutOfReach(IntPtr hwnd)
    {
        uint pid;
        Native.GetWindowThreadProcessId(hwnd, out pid);
        return pid != 0 && WindowsSessions.Elevated((int)pid) &&
               !WindowsSessions.Elevated(Process.GetCurrentProcess().Id);
    }

    public static void Show(Tab t)
    {
        if (t.Item != null)
        {
            object pattern;
            if (t.Item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
                ((SelectionItemPattern)pattern).Select();
        }
        Activate(t.Hwnd);
    }

    public static void Activate(IntPtr hwnd)
    {
        if (Native.IsIconic(hwnd)) Native.ShowWindow(hwnd, Native.SW_RESTORE);
        if (Native.SetForegroundWindow(hwnd) && Native.GetForegroundWindow() == hwnd) return;
        // Windows only lets the foreground app hand over the foreground. Borrowing
        // its input state usually gets around that.
        uint ignored;
        uint fg = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out ignored);
        uint me = Native.GetCurrentThreadId();
        bool attached = fg != 0 && fg != me && Native.AttachThreadInput(me, fg, true);
        Native.BringWindowToTop(hwnd);
        Native.SetForegroundWindow(hwnd);
        if (attached) Native.AttachThreadInput(me, fg, false);
        if (Native.GetForegroundWindow() != hwnd) Native.SwitchToThisWindow(hwnd, true);
    }
}

class Picker : Form
{
    static readonly Color Back = Color.FromArgb(32, 32, 32), Border = Color.FromArgb(70, 70, 70);
    static readonly Color Selected = Color.FromArgb(55, 55, 61), Fore = Color.FromArgb(236, 236, 236);
    static readonly Color Dim = Color.FromArgb(150, 150, 150), Accent = Color.FromArgb(217, 119, 87);

    readonly List<Candidate> items;
    readonly ListBox list = new ListBox();
    readonly Font titleFont = new Font("Segoe UI", 11f, FontStyle.Bold);
    readonly Font detailFont = new Font("Segoe UI", 9f);
    readonly string heading;
    readonly float scale;
    bool wasActive;
    Point lastMouse;

    public int Choice = -1;  // an index into the candidates, or Count for "search all"

    public Picker(List<Candidate> items, string query)
    {
        this.items = items;
        heading = query == "" ? "Open Claude sessions" : "Open sessions matching “" + query + "”";
        using (var g = CreateGraphics()) scale = g.DpiX / 96f;
        lastMouse = Cursor.Position;

        Text = "Claude sessions";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = true;
        TopMost = true;
        KeyPreview = true;
        BackColor = Border;
        Padding = new Padding(1);

        var header = new Panel { Dock = DockStyle.Top, Height = S(34), BackColor = Back };
        header.Paint += DrawHeader;

        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.BackColor = Back;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = Math.Min(255, titleFont.Height + detailFont.Height + S(14));
        list.IntegralHeight = false;
        foreach (var c in items) list.Items.Add(c);
        list.Items.Add("search");
        list.SelectedIndex = 0;
        list.DrawItem += DrawItem;
        list.Cursor = Cursors.Hand;
        list.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Pick(list.IndexFromPoint(e.Location)); };
        list.MouseMove += OnMouseMove;

        Controls.Add(list);
        Controls.Add(header);

        int rows = Math.Min(list.Items.Count, 10);
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(S(680), area.Width - S(40)), header.Height + rows * list.ItemHeight + S(8) + 2);
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + Math.Max(0, (area.Height - Height) / 3));

        KeyDown += OnKey;
        Activated += (s, e) => wasActive = true;
        Deactivate += (s, e) => { if (wasActive) Close(); };
        Shown += (s, e) => { Activate(); Terminal.Activate(Handle); list.Focus(); };
    }

    int S(int px) { return (int)Math.Round(px * scale); }

    // The row under the mouse lights up as it moves, but not just because the
    // window opened under it.
    void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (Cursor.Position == lastMouse) return;
        lastMouse = Cursor.Position;
        int i = list.IndexFromPoint(e.Location);
        if (i >= 0 && i != list.SelectedIndex) list.SelectedIndex = i;
    }

    void Pick(int i)
    {
        if (i < 0) return;
        Choice = i;
        Close();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        int n = -1;
        if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9) n = e.KeyCode - Keys.D1;
        else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad9) n = e.KeyCode - Keys.NumPad1;
        if (e.KeyCode == Keys.Escape) Close();
        else if (e.KeyCode == Keys.Enter) Pick(list.SelectedIndex);
        else if (n >= 0 && n < items.Count) Pick(n);
        else return;
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    void DrawHeader(object sender, PaintEventArgs e)
    {
        var r = ((Control)sender).ClientRectangle;
        r.Inflate(-S(14), 0);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(e.Graphics, heading, detailFont, r, Dim, flags | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, "click or enter switch · esc cancel", detailFont, r, Dim, flags | TextFormatFlags.Right);
    }

    void DrawItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var r = e.Bounds;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(selected ? Selected : Back)) e.Graphics.FillRectangle(bg, r);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        int left = r.X + S(14), num = S(22), top = r.Y + S(7);
        if (e.Index < items.Count)
        {
            var c = items[e.Index];
            if (e.Index < 9)
                TextRenderer.DrawText(e.Graphics, (e.Index + 1).ToString(), detailFont,
                    new Rectangle(left, top + S(2), num, titleFont.Height), Dim, flags);
            TextRenderer.DrawText(e.Graphics, c.Title, titleFont,
                new Rectangle(left + num, top, r.Right - left - num - S(14), titleFont.Height), Fore, flags);
            TextRenderer.DrawText(e.Graphics, c.Detail, detailFont,
                new Rectangle(left + num, top + titleFont.Height, r.Right - left - num - S(14), detailFont.Height), Dim, flags);
        }
        else
        {
            TextRenderer.DrawText(e.Graphics, "Search all sessions in a new terminal", titleFont,
                new Rectangle(left + num, r.Y, r.Width - left - num, r.Height), Accent, flags | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { titleFont.Dispose(); detailFont.Dispose(); }
        base.Dispose(disposing);
    }
}

class Tray : ApplicationContext
{
    readonly NotifyIcon icon;
    readonly Backend backend;
    readonly Config cfg;
    readonly Control invoker = new Control();

    public Tray(Config cfg)
    {
        this.cfg = cfg;
        backend = new Backend(cfg);
        invoker.CreateControl();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open sessions", null, (s, e) => RunAsync(new string[0]));
        menu.Items.Add("Search all sessions", null, (s, e) => RunAsync(new[] { "-a" }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (s, e) => ExitThread());
        icon = new NotifyIcon { Icon = MakeIcon(), Text = "Claude sessions (Win+R, c <words>)", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) RunAsync(new string[0]); };
        new Thread(Listen) { IsBackground = true }.Start();
        ThreadPool.QueueUserWorkItem(_ => { try { backend.Ask("ping"); } catch (Exception ex) { Program.Log(ex.Message); } });
    }

    void RunAsync(string[] args)
    {
        ThreadPool.QueueUserWorkItem(_ => Program.RunSta(args, backend, cfg));
    }

    void Listen()
    {
        while (true)
        {
            try
            {
                var security = new PipeSecurity();
                security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
                using (var pipe = new NamedPipeServerStream(Program.PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, security))
                {
                    pipe.WaitForConnection();
                    var reader = new StreamReader(pipe, new UTF8Encoding(false));
                    string line = reader.ReadLine() ?? "";
                    string[] args = line.Split('\u001f').Where(a => a != "").ToArray();
                    int code = 0;
                    bool quit = args.Length > 0 && args[0] == "--quit";
                    if (!quit) code = Program.RunSta(args, backend, cfg);
                    byte[] reply = Encoding.ASCII.GetBytes(code + "\n");
                    pipe.Write(reply, 0, reply.Length);
                    pipe.Flush();
                    pipe.WaitForPipeDrain();
                    if (quit) invoker.BeginInvoke(new Action(ExitThread));
                }
            }
            catch (Exception ex)
            {
                Program.Log("pipe: " + ex.Message);
                Thread.Sleep(250);
            }
        }
    }

    protected override void ExitThreadCore()
    {
        icon.Visible = false;
        icon.Dispose();
        backend.Dispose();
        base.ExitThreadCore();
    }

    static Icon MakeIcon()
    {
        using (var bmp = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(bmp))
            using (var fill = new SolidBrush(Color.FromArgb(217, 119, 87)))
            using (var font = new Font("Segoe UI", 21f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.FillEllipse(fill, 1, 1, 30, 30);
                g.DrawString("c", font, Brushes.White, new RectangleF(0, -2, 32, 32), format);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}

static class Program
{
    public static string PipeName
    {
        get { return "claude-sessions-" + Environment.UserName + "-" + Process.GetCurrentProcess().SessionId; }
    }

    static bool dryRun;

    [STAThread]
    static int Main(string[] args)
    {
        Native.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var cfg = Config.Load();
        string first = args.Length > 0 ? args[0] : "";

        if (first == "--live")
        {
            var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            foreach (int pid in WindowsSessions.Running())
                stdout.Write(pid + (WindowsSessions.Elevated(pid) ? " admin" : "") + "\n");
            stdout.Flush();
            return 0;
        }
        if (first == "--tabs")
        {
            // Every Windows Terminal tab as "window<TAB>position<TAB>title", in
            // tab order. Position is "-" for a window whose tabs can't be read
            // (one running as administrator); its title is then the current tab's.
            var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            foreach (var window in Terminal.Tabs().GroupBy(t => t.Hwnd))
            {
                int position = 0;
                foreach (var t in window)
                    stdout.Write(t.Hwnd.ToInt64() + "\t" + (t.Item != null ? (position++).ToString() : "-") + "\t" +
                                 System.Text.RegularExpressions.Regex.Replace(t.Name ?? "", "[\\t\\r\\n]+", " ") + "\n");
            }
            stdout.Flush();
            return 0;
        }
        if (first == "--title")
        {
            // Sets a Claude Code for Windows session's console title.
            int pid;
            if (args.Length < 3 || !int.TryParse(args[1], out pid)) return 2;
            return WindowsSessions.SetTitle(pid, args[2]) ? 0 : 1;
        }
        if (first == "--elevated")
            return WindowsSessions.Elevated(Process.GetCurrentProcess().Id) ? 0 : 1;
        if (first == "--raise")
            return Raise(args);
        if (first == "--in-tray")
        {
            // Have the tray helper do it, not this process: the helper doesn't
            // run as administrator, so the windows it opens don't either.
            // 5: it isn't running.
            int code = Forward(args.Skip(1).ToArray());
            return code >= 0 ? code : 5;
        }
        if (first == "--start")
        {
            if (Forward(new[] { "--ping" }) < 0)
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--tray") { UseShellExecute = true });
            return 0;
        }
        if (cfg.Script == "")
        {
            MessageBox.Show("c.ini is missing. Run install.sh from WSL to set this up.", "Claude sessions");
            return 1;
        }
        if (first == "--tray")
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\claude-sessions-tray", out created))
            {
                if (!created) return 0;
                Application.Run(new Tray(cfg));
            }
            return 0;
        }

        dryRun = args.Contains("-n") || args.Contains("--dry-run");
        if (dryRun)
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        else
        {
            int code = Forward(args);
            if (code >= 0) return code;
        }
        if (first == "--quit") return 0;  // the tray helper wasn't running
        using (var backend = new Backend(cfg))
            return RunSta(args, backend, cfg);
    }

    // Hands the request to the tray helper. -1 if it isn't running.
    static int Forward(string[] args)
    {
        try
        {
            using (var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
            {
                pipe.Connect(300);
                if (args.Length > 0 && args[0] == "--ping") return 0;
                uint server;
                if (Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out server))
                    Native.AllowSetForegroundWindow(server);  // so it can bring a terminal to the front
                byte[] request = new UTF8Encoding(false).GetBytes(string.Join("\u001f", args) + "\n");
                pipe.Write(request, 0, request.Length);
                pipe.Flush();
                string reply = new StreamReader(pipe, Encoding.ASCII).ReadLine();
                int code;
                return int.TryParse(reply, out code) ? code : 1;
            }
        }
        catch (TimeoutException) { return -1; }
        catch (IOException) { return -1; }
    }

    // UI Automation and the picker both want a single-threaded apartment.
    public static int RunSta(string[] args, Backend backend, Config cfg)
    {
        int code = 1;
        var t = new Thread(() =>
        {
            try { code = Handle(args, backend, cfg); }
            catch (Exception ex)
            {
                Log(ex.ToString());
                Tell(ex.Message);
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        return code;
    }

    static int Handle(string[] args, Backend backend, Config cfg)
    {
        if (args.Length > 0 && args[0] == "--focus")
        {
            int pid;
            if (args.Length < 3 || !int.TryParse(args[1], out pid)) return 2;
            bool windows = args.Skip(3).Contains("--windows");
            if (Focus(backend, pid, args[2], windows)) return 0;
            if (!adminWindow) return 1;
            int code = RaiseAsAdmin(backend, pid, args[2], windows);
            return code == 0 || code == 1 ? code : 4;  // 4: it's in an administrator window, and that didn't work
        }
        bool all = false;
        var words = new List<string>();
        foreach (string a in args)
        {
            if (a == "-a" || a == "--all") all = true;
            else if (a != "-n" && a != "--dry-run" && a.Trim() != "") words.Add(a);
        }
        if (words.Count > 0 && Commands.Contains(words[0].ToLowerInvariant()))
        {
            // c restore, c pins and the like run in a terminal window, where
            // their output shows (and restore opens its tabs).
            string c = "c" + string.Concat(words.Select(w => " " + Cmd.Sh(w)));
            if (dryRun)
            {
                Console.WriteLine("would open a terminal running: " + c);
                return 0;
            }
            OpenTerminal(cfg, c + " || true && exec " + Cmd.Sh(cfg.Shell));
            return 0;
        }
        if (words.Count > 0 && words[0] == "-s") words.RemoveAt(0);  // search, even for a command word
        if (!all)
        {
            backend.Ask("live", string.Join(",", WindowsSessions.Running()));
            var reply = backend.Ask(new[] { "run" }.Concat(words).ToArray());
            if (dryRun) foreach (string l in reply) Console.WriteLine("< " + l);
            string action = reply.Count > 0 ? reply[0] : "search";
            if (action.StartsWith("error")) throw new Exception(action.Substring(5).Trim());
            var found = reply.Skip(1).Select(Candidate.Parse).Where(c => c != null).ToList();
            if (found.Count > 0 && (action == "focus" || action == "choose"))
            {
                Candidate pick = found[0];
                if (action == "choose")
                {
                    if (dryRun)
                    {
                        Console.WriteLine("would ask which one:");
                        foreach (var c in found)
                            Console.WriteLine("  " + c.Title + "  (" + c.Detail + ", " + (c.Windows ? "Windows " : "") + "pid " + c.Pid + ")");
                        return 0;
                    }
                    using (var picker = new Picker(found, string.Join(" ", words)))
                    {
                        picker.ShowDialog();
                        if (picker.Choice < 0) return 130;
                        pick = picker.Choice < found.Count ? found[picker.Choice] : null;
                    }
                }
                if (pick != null)
                {
                    if (Focus(backend, pick.Pid, pick.Name, pick.Windows)) return 0;
                    int code = adminWindow ? RaiseAsAdmin(backend, pick.Pid, pick.Name, pick.Windows) : 1;
                    if (code == 0 || code == 130) return code;  // 130: you said no to the administrator prompt
                    if (code == 4)
                        Tell("“" + pick.Title + "” is open in a Windows Terminal window running as administrator, " +
                             "and switching to it needs a yes on the Windows administrator prompt.");
                    else
                        Tell("“" + pick.Title + "” is open, but its Windows Terminal tab couldn't be found. " +
                             "It may be in a split pane or another terminal app.");
                    return 1;
                }
            }
        }
        if (dryRun)
        {
            Console.WriteLine("would open a terminal searching: c --window " + string.Join(" ", words.Select(Cmd.Sh)));
            return 0;
        }
        OpenSearch(cfg, words);
        return 0;
    }

    // Set by Focus when the tab is in an administrator window it can't reach.
    [ThreadStatic] static bool adminWindow;

    static bool Focus(Backend backend, int pid, string name, bool windows)
    {
        adminWindow = false;
        var tabs = Terminal.Tabs();
        if (tabs.Select(t => t.Hwnd).Distinct().Any(Terminal.OutOfReach))
        {
            // There's a window running as administrator, whose tabs can't be
            // seen from here. A session running as administrator is in one.
            bool? elevated = windows ? WindowsSessions.Elevated(pid) : SessionElevated(backend, pid);
            if (elevated == true)
            {
                adminWindow = true;
                if (dryRun) Console.WriteLine("pid " + pid + " runs as administrator, so its tab is in an administrator window");
                return false;
            }
            if (elevated == false) tabs = tabs.Where(t => !Terminal.OutOfReach(t.Hwnd)).ToList();
        }
        var named = tabs.Where(t => Terminal.SessionName(t.Name) == name).ToList();
        if (named.Count == 1) return Show(named[0], "the tab titled " + named[0].Name);
        if (dryRun)
            Console.WriteLine(named.Count + " tabs are titled " + name + "; marking pid " + pid + "'s terminal to find it");
        // Not sure which tab it is: give the session's terminal a unique title
        // for a moment, and see which tab takes it.
        if (windows && WindowsSessions.Elevated(pid))
        {
            if (dryRun) Console.WriteLine("it runs as administrator, so its tab can't be marked");
            return false;  // its console can't be reached from here
        }
        string marker = NewMarker();
        if (!SetTitle(backend, pid, windows, marker)) return false;
        Tab hit = WaitForTitle(tabs, marker, 3000);
        string found = hit != null ? hit.Name : null;
        SetTitle(backend, pid, windows, found ?? "\u2733 " + name);  // put it back
        if (hit == null)
        {
            if (dryRun) Console.WriteLine("no tab took the marker");
            return false;
        }
        return Show(hit, "the tab that took the marker: " + found);
    }

    static bool Show(Tab tab, string what)
    {
        if (Terminal.OutOfReach(tab.Hwnd))
        {
            adminWindow = true;
            if (dryRun) Console.WriteLine("found " + what + ", but its window runs as administrator, so it can't be brought to the front");
            return false;
        }
        if (dryRun) Console.WriteLine("would switch to " + what);
        else Terminal.Show(tab);
        return true;
    }

    static string NewMarker() { return "c-" + Guid.NewGuid().ToString("N").Substring(0, 12); }

    static Tab WaitForTitle(List<Tab> tabs, string title, int ms)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            Tab hit = tabs.FirstOrDefault(t => t.CurrentName() == title);
            if (hit != null || clock.ElapsedMilliseconds >= ms) return hit;
            Thread.Sleep(50);
        }
    }

    // Whether a WSL session's terminal runs as administrator, which the WSL
    // side can tell. Null if it can't.
    static bool? SessionElevated(Backend backend, int pid)
    {
        var reply = backend.Ask("elevated", pid.ToString());
        string answer = reply.Count > 0 ? reply[0] : "";
        if (dryRun) Console.WriteLine("pid " + pid + " runs as administrator: " + answer);
        return answer == "yes" ? true : answer == "no" ? (bool?)false : null;
    }

    // Windows keeps a program from switching to a window that runs as
    // administrator, unless the program runs as administrator too. So start a
    // copy of this one that does, which shows the Windows administrator prompt.
    // 0: switched, 1: the tab wasn't found, 130: no to the prompt, 4: it failed.
    static int RaiseAsAdmin(Backend backend, int pid, string name, bool windows)
    {
        var args = new List<string> { "--raise", pid.ToString(), name };
        if (windows) args.Add("--windows");
        if (dryRun)
        {
            Console.WriteLine("would ask Windows to run as administrator: c " + Cmd.Join(args));
            return 0;
        }
        // A WSL session's title is set from the WSL side, which the copy can't
        // reach. Mark its tab from here for the copy to look for.
        string marker = null;
        if (!windows)
        {
            marker = NewMarker();
            if (SetTitle(backend, pid, false, marker)) args.AddRange(new[] { "--marker", marker });
            else marker = null;
        }
        try { return RunAsAdmin(Cmd.Join(args)); }
        finally { if (marker != null) SetTitle(backend, pid, false, "\u2733 " + name); }
    }

    static int RunAsAdmin(string parameters)
    {
        // Windows only puts its administrator prompt in front for the program
        // that's in front; otherwise it just flashes on the taskbar. So first
        // bring an invisible window of this one to the front.
        using (var anchor = new Form
        {
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, Opacity = 0,
            StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(1, 1),
        })
        {
            anchor.Show();
            Terminal.Activate(anchor.Handle);
            var info = new Native.SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf(typeof(Native.SHELLEXECUTEINFO)),
                fMask = 0x40 | 0x400,  // SEE_MASK_NOCLOSEPROCESS | SEE_MASK_FLAG_NO_UI
                hwnd = anchor.Handle,
                lpVerb = "runas",
                lpFile = Application.ExecutablePath,
                lpParameters = parameters,
                nShow = 1,  // SW_SHOWNORMAL
            };
            if (!Native.ShellExecuteEx(ref info))
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 1223) return 130;  // ERROR_CANCELLED: no to the prompt
                Log("run as administrator: error " + error);
                return 4;
            }
            try
            {
                Native.AllowSetForegroundWindow(Native.GetProcessId(info.hProcess));
                var clock = Stopwatch.StartNew();
                while (Native.WaitForSingleObject(info.hProcess, 50) == 0x102)  // WAIT_TIMEOUT
                {
                    Application.DoEvents();
                    if (clock.ElapsedMilliseconds > 30000) return 4;
                }
                uint code;
                return Native.GetExitCodeProcess(info.hProcess, out code) && code <= 1 ? (int)code : 4;
            }
            finally { Native.CloseHandle(info.hProcess); }
        }
    }

    // c --raise PID NAME [--windows] [--marker TEXT], in the copy RunAsAdmin
    // starts. Running as administrator, it can see every tab and switch to it.
    static int Raise(string[] args)
    {
        int pid;
        if (args.Length < 3 || !int.TryParse(args[1], out pid)) return 2;
        string name = args[2];
        bool windows = args.Contains("--windows");
        int at = Array.IndexOf(args, "--marker");
        string marker = at > 0 && at + 1 < args.Length ? args[at + 1] : null;
        var tabs = Terminal.Tabs();
        Tab hit = marker != null ? WaitForTitle(tabs, marker, 1000) : null;
        if (hit == null)
        {
            var named = tabs.Where(t => Terminal.SessionName(t.Name) == name).ToList();
            if (named.Count == 1) hit = named[0];
            else if (windows && WindowsSessions.SetTitle(pid, marker = NewMarker()))
            {
                hit = WaitForTitle(tabs, marker, 3000);
                WindowsSessions.SetTitle(pid, hit != null ? hit.Name : "\u2733 " + name);  // put it back
            }
        }
        if (hit == null) return 1;
        Terminal.Show(hit);
        return 0;
    }

    // WSL sessions get their title from the WSL side, which writes to the
    // session's terminal. Windows ones get it through the Windows console.
    static bool SetTitle(Backend backend, int pid, bool windows, string title)
    {
        if (windows)
        {
            if (WindowsSessions.SetTitle(pid, title)) return true;
            Log("title " + pid + ": couldn't attach to its console");
            return false;
        }
        var reply = backend.Ask("title", pid.ToString(), title);
        if (reply.Count > 0 && reply[0] == "ok") return true;
        Log("title " + pid + ": " + string.Join(" ", reply));
        return false;
    }

    static readonly string[] Commands = { "restore", "pins", "pin", "unpin", "-h", "--help", "?" };

    static void OpenSearch(Config cfg, List<string> words)
    {
        // c --window exits 3 after switching to an open session's tab, and 130
        // when cancelled: close the window then. Otherwise leave a shell open.
        string sh = Cmd.Sh(cfg.Shell);
        string c = "c --window" + string.Concat(words.Select(w => " " + Cmd.Sh(w)));
        OpenTerminal(cfg, c + " && exec " + sh + " || [ $? -eq 3 -o $? -eq 130 ] || exec " + sh);
    }

    // A new Windows Terminal window running a command in the WSL shell.
    static void OpenTerminal(Config cfg, string command)
    {
        var args = new List<string> { "-w", "new", "new-tab" };
        if (cfg.Profile != "") { args.Add("-p"); args.Add(cfg.Profile); }
        args.AddRange(new[] { "--title", "Claude sessions", "wsl.exe" });
        if (cfg.Distro != "") { args.Add("-d"); args.Add(cfg.Distro); }
        args.AddRange(new[] { "--cd", "~", "-e", cfg.Shell, "-ic", command });
        // Windows Terminal reads ; as its own command separator unless it's escaped.
        string line = Cmd.Join(args.Select(a => a.Replace(";", "\\;")));
        string wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                 "Microsoft", "WindowsApps", "wt.exe");
        Process.Start(new ProcessStartInfo(File.Exists(wt) ? wt : "wt.exe", line) { UseShellExecute = false });
    }

    static void Tell(string message)
    {
        if (dryRun) Console.WriteLine(message);
        else MessageBox.Show(message, "Claude sessions", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    static readonly object logLock = new object();

    public static void Log(string message)
    {
        try
        {
            lock (logLock)
            {
                string file = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "c.log");
                if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
        }
        catch (Exception) { }
    }
}
