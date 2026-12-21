using System.Text;

namespace Teamspeak6Overlay;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
        {
            if (ev.ExceptionObject is Exception ex) Diagnostics.Record(ex);
        };
        if (args is ["--preview"]) return Shortcuts.Signal(TeamSpeakProcess.ShowPreview) ? 0 : 1;
        bool follow = args.Contains("--follow");
        if (args.Contains("--stop"))
        {
            Shortcuts.Signal(TeamSpeakProcess.StopWatcher);
            Shortcuts.Signal(TeamSpeakProcess.StopHud);
            return 0;
        }
        using var single = new Mutex(true, TeamSpeakProcess.HudLock, out bool first);
        if (!first)
        {
            if (!follow) Shortcuts.Signal(TeamSpeakProcess.ShowSettings);
            return 0;
        }
        if (follow && TeamSpeakProcess.Find() == null) return 0;
        RtssFiles.CleanUp(Files.Home);
        return new HudApplication(follow).Run();
    }
}

internal static class Diagnostics
{
    public static void Record(Exception e)
    {
        try
        {
            var info = e.GetBaseException();
            string path = Path.Combine(Files.Home, "last-error.txt");
            Files.AtomicWrite(path, Encoding.UTF8.GetBytes($"{DateTimeOffset.Now:u} {info.GetType().Name}\n{info.StackTrace}"));
        }
        catch { /* Logging must never block shutdown. */ }
    }
}

internal sealed class HudApplication(bool follow) : Application, ISettingsHost
{
    private readonly EventWaitHandle stop = new(false, EventResetMode.AutoReset, TeamSpeakProcess.StopHud);
    private readonly EventWaitHandle preview = new(false, EventResetMode.AutoReset, TeamSpeakProcess.ShowPreview);
    private readonly EventWaitHandle show = new(false, EventResetMode.AutoReset, TeamSpeakProcess.ShowSettings);
    private readonly DispatcherTimer lifetime = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly RemoteSession session = new(System.Windows.Threading.Dispatcher.CurrentDispatcher);
    private RegisteredWaitHandle? stopListener, showListener, previewListener;
    private Forms.NotifyIcon tray = null!;
    private Hotkeys keys = null!;
    private Overlay overlay = null!;
    private SettingsWindow? settings;
    private bool hadClient;
    private bool alertShown;
    private bool exiting;
    private int? clientPid;

    public Options Prefs { get; private set; } = Options.Load(Files.Settings);
    public LinkStatus Status { get; private set; } = LinkStatus.Connecting;
    public Snapshot Data { get; private set; } = Snapshot.Empty;
    public bool KeyProblem => session.KeyProblem;
    public ulong? Pin => session.Pinned;
    public string Conflicts { get; private set; } = "";
    public bool SaveFailed { get; private set; }
    public event Action? Updated;
    public string OutputStatus => overlay.Output.Status;
    public string? BrowserLink => overlay.Output.Link;
    public (int Width, int Height) BrowserSize => overlay.Output.BrowserSize;
    public void RenewLink() { overlay.Output.StartBrowser(true); Refresh(); }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        stopListener = ThreadPool.RegisterWaitForSingleObject(stop, (_, _) => Dispatcher.BeginInvoke(ExitApp), null, -1, false);
        showListener = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Dispatcher.BeginInvoke(ShowSettings), null, -1, false);
        previewListener = ThreadPool.RegisterWaitForSingleObject(preview, (_, _) => Dispatcher.BeginInvoke(Preview), null, -1, false);
        L.Select(Prefs.Language);
        keys = new();
        keys.Pressed += ShortcutPressed;
        Conflicts = keys.Configure(Prefs.Hotkeys);
        RtssLauncher.StartIfRequested(Prefs);
        overlay = new();
        overlay.Output.StatusChanged += () => Dispatcher.BeginInvoke(() => Updated?.Invoke());
        tray = MakeTray();
        session.Changed += OnState;
        session.Start(Prefs);
        save.Tick += (_, _) => Save();
        clientPid = TeamSpeakProcess.Find();
        hadClient = follow || clientPid != null;
        lifetime.Tick += (_, _) => CheckLifetime();
        lifetime.Start();
        if (!follow) ShowSettings();
        else if (Conflicts.Length > 0) Notify(L.T("Conflict"), L.T("ConflictHint", Conflicts));
    }

    private void CheckLifetime()
    {
        if (clientPid is int pid && TeamSpeakProcess.IsClientId(pid)) return;
        clientPid = TeamSpeakProcess.Find();
        if (clientPid == null && hadClient) { ExitApp(); return; }
        if (!hadClient && clientPid != null) { hadClient = true; Reconnect(); }
    }

    private Forms.NotifyIcon MakeTray()
    {
        var menu = new Forms.ContextMenuStrip();
        var prefs = menu.Items.Add(L.T("OpenSettings"), null, (_, _) => ShowSettings())!;
        prefs.Font = new System.Drawing.Font(prefs.Font, System.Drawing.FontStyle.Bold);
        menu.Items.Add(new Forms.ToolStripSeparator());
        var visible = menu.Items.Add(L.T("Visible"), null, (_, _) => ShortcutPressed(Shortcut.Visibility))!;
        var speakers = menu.Items.Add("1   " + L.T("Speakers"), null, (_, _) => Change(Prefs with { Mode = VoiceMode.Speakers }))!;
        var everyone = menu.Items.Add("2   " + L.T("Everyone"), null, (_, _) => Change(Prefs with { Mode = VoiceMode.Everyone }))!;
        var chat = menu.Items.Add(L.T("Chat"), null, (_, _) => Change(Prefs with { ShowChat = !Prefs.ShowChat }))!;
        menu.Items.Add(L.T("Review"), null, (_, _) => ShortcutPressed(Shortcut.History));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(L.T("PreviewBtn"), null, (_, _) => Preview());
        menu.Items.Add(L.T("Reconnect"), null, (_, _) => Reconnect());
        menu.Items.Add(L.T("Exit"), null, (_, _) => ExitApp());
        menu.Opening += (_, _) =>
        {
            ((Forms.ToolStripMenuItem)visible).Checked = Prefs.Visible;
            ((Forms.ToolStripMenuItem)speakers).Checked = Prefs.Mode == VoiceMode.Speakers;
            ((Forms.ToolStripMenuItem)everyone).Checked = Prefs.Mode == VoiceMode.Everyone;
            ((Forms.ToolStripMenuItem)chat).Checked = Prefs.ShowChat;
        };
        var icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            ContextMenuStrip = menu,
            Text = "Teamspeak6Overlay",
            Visible = true
        };
        icon.MouseClick += (_, ev) => { if (ev.Button == Forms.MouseButtons.Left) ShowSettings(); };
        icon.BalloonTipClicked += (_, _) => ShowSettings();
        return icon;
    }

    private void Notify(string heading, string body) => tray.ShowBalloonTip(3500, heading, body, Forms.ToolTipIcon.Info);

    public void ShowSettings()
    {
        if (exiting) return;
        if (settings == null)
        {
            settings = new SettingsWindow(this);
            settings.Closed += (_, _) => settings = null;
        }
        if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
        settings.Show();
        settings.Activate();
    }

    private void ShortcutPressed(Shortcut shortcut)
    {
        switch (shortcut)
        {
            case Shortcut.Preview:
                Preview();
                break;
            case Shortcut.Visibility:
                overlay.CancelPreview();
                Change(Prefs with { Visible = !Prefs.Visible });
                break;
            case Shortcut.Mode:
                Change(Prefs with { Mode = Prefs.Mode == VoiceMode.Speakers ? VoiceMode.Everyone : VoiceMode.Speakers });
                break;
            case Shortcut.History:
                if (!Prefs.Visible || !Prefs.ShowChat) Change(Prefs with { Visible = true, ShowChat = true });
                if (Data.Current != null) overlay.ToggleHistory();
                else ShowSettings();
                break;
            case Shortcut.Settings:
                if (settings?.IsActive == true) settings.Close();
                else ShowSettings();
                break;
        }
    }

    public void Change(Options value)
    {
        var before = Prefs;
        var next = value.Normalize();
        if (before == next) return;
        RtssLauncher.StartIfRequested(next, before);
        Prefs = next;
        if (next.Language != before.Language)
        {
            L.Select(next.Language);
            DisposeTray();
            tray = MakeTray();
        }
        if (before.ShowChat != next.ShowChat)
        {
            session.SetCapture(next.ShowChat);
            if (!next.ShowChat) Data = Data with { Messages = [] };
        }
        if (before.Hotkeys != next.Hotkeys) Conflicts = keys.Configure(next.Hotkeys);
        if (before.Visible && !next.Visible) overlay.CancelPreview();
        save.Stop();
        save.Start();
        if (before.Port != next.Port) Reconnect();
        else Refresh();
    }

    private void Save()
    {
        save.Stop();
        bool previous = SaveFailed;
        try { Prefs.Save(Files.Settings); SaveFailed = false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveFailed = true;
            if (!previous) Notify(L.T("SaveFailed"), L.T("SaveHint"));
        }
        if (previous != SaveFailed) Updated?.Invoke();
    }

    public void Reconnect() => session.Start(Prefs);
    public void Preview() => overlay.Preview();

    public void SelectServer(ulong? id)
    {
        Data = session.Select(id);
        Refresh();
    }

    private void OnState(LinkStatus status, Snapshot state)
    {
        Status = status;
        Data = Prefs.ShowChat ? state : state with { Messages = [] };
        if (!alertShown && (status == LinkStatus.Authorizing && !File.Exists(Files.Key) ||
            status == LinkStatus.Rejected || status == LinkStatus.KeyError))
        {
            alertShown = true;
            Notify(L.T("Rejected"), L.T("Allow"));
        }
        Refresh();
    }

    public string StatusLabel => Status switch
    {
        LinkStatus.Connecting => L.T("Connecting"),
        LinkStatus.Authorizing => L.T("Authorizing"),
        LinkStatus.Ready when Data.Current == null => L.T("NoRoom"),
        LinkStatus.Ready => L.T("Ready"),
        LinkStatus.KeyError => L.T("KeyError"),
        LinkStatus.Rejected => L.T("Rejected"),
        LinkStatus.WrongEndpoint => L.T("WrongEndpoint"),
        _ => L.T("Disconnected")
    };

    private void Refresh()
    {
        if (exiting) return;
        tray.Text = $"Teamspeak6Overlay · {StatusLabel} · " +
            (!Prefs.Visible ? L.T("Hidden") : Prefs.Mode == VoiceMode.Speakers ? L.T("Speakers") : L.T("Everyone"));
        overlay.Update(Prefs, Data);
        Updated?.Invoke();
    }

    public void ExitApp()
    {
        if (exiting) return;
        exiting = true;
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (save.IsEnabled) Save();
        lifetime.Stop();
        session.Dispose();
        stopListener?.Unregister(null);
        showListener?.Unregister(null);
        previewListener?.Unregister(null);
        preview.Dispose();
        stop.Dispose();
        show.Dispose();
        DisposeTray();
        keys.Dispose();
        overlay.Dispose();
        RtssFiles.CleanUp(Files.Home);
        base.OnExit(e);
    }

    private void DisposeTray()
    {
        tray.Visible = false;
        var icon = tray.Icon;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        if (icon != System.Drawing.SystemIcons.Application) icon?.Dispose();
    }
}
