using System.Runtime.InteropServices;
using System.Windows.Input;

namespace Teamspeak6Overlay;

internal interface ISettingsHost
{
    Options Prefs { get; }
    Snapshot Data { get; }
    string StatusLabel { get; }
    LinkStatus Status { get; }
    bool KeyProblem { get; }
    bool SaveFailed { get; }
    string Conflicts { get; }
    ulong? Pin { get; }
    string OutputStatus { get; }
    string? BrowserLink { get; }
    (int Width, int Height) BrowserSize { get; }
    void RenewLink();
    event Action? Updated;
    void Change(Options next);
    void Preview();
    void SelectServer(ulong? id);
    void Reconnect();
    void ExitApp();
}

internal partial class SettingsWindow : Window
{
    private readonly ISettingsHost host;
    private bool syncing = true;
    private readonly List<string> devices = [];
    private readonly List<ulong?> servers = [];
    private Options? shown;
    private Room[] rooms = [];
    private ChatLine[]? previous;
    private readonly DispatcherTimer preview = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly DispatcherTimer hint = new() { Interval = TimeSpan.FromSeconds(4) };

    public SettingsWindow(ISettingsHost app)
    {
        host = app;
        L.Select(host.Prefs.Language);
        InitializeComponent();
        LanguageList.Items.Add(L.T("AutoLanguage"));
        foreach (var item in L.Languages) LanguageList.Items.Add(item.Name);
        VoiceXBox.Changed += n => host.Change(host.Prefs with { VoiceX = n });
        VoiceYBox.Changed += n => host.Change(host.Prefs with { VoiceY = n });
        ChatXBox.Changed += n => host.Change(host.Prefs with { ChatX = n });
        ChatYBox.Changed += n => host.Change(host.Prefs with { ChatY = n });
        FineScene.Moved += (voice, x, y) => host.Change(voice
            ? host.Prefs with { VoiceX = x, VoiceY = y }
            : host.Prefs with { ChatX = x, ChatY = y });
        if (SystemParameters.WorkArea.Height < Height + 20)
        {
            var factor = Math.Min(1, (SystemParameters.WorkArea.Height - 20) / Height);
            Width *= factor;
            Height *= factor;
        }
        LoadScreens();
        preview.Tick += (_, _) => { preview.Stop(); PreviewLabel.Text = L.T("PreviewBtn"); };
        hint.Tick += (_, _) => { hint.Stop(); Footer.Text = DefaultFooter(); };
        host.Updated += Sync;
        Closed += (_, _) => { host.Updated -= Sync; preview.Stop(); hint.Stop(); };
        Activated += (_, _) =>
        {
            syncing = true;
            LoadScreens();
            StartupBox.IsChecked = StartupLink.Enabled;
            UpdateRegion();
            syncing = false;
        };
        HudNav.IsChecked = true;
        Sync();
    }

    private void UpdateRegion()
    {
        var p = host.Prefs;
        var target = Desktop.Target(p.Monitor, p.Output == OutputMode.Rtss || p.FullscreenOnly);
        var browser = host.BrowserSize;
        var size = p.Output switch
        {
            OutputMode.Browser => new Size(browser.Width, browser.Height),
            OutputMode.Rtss => new Size(target.Area.Width, target.Area.Height),
            _ => target.Available
        };
        if (FineScene.TargetSize != size)
        {
            DemoScene.TargetSize = FineScene.TargetSize = size;
            DemoScene.InvalidateVisual();
            FineScene.InvalidateVisual();
        }
        string unit = p.Output == OutputMode.Desktop ? "DIP" : "px";
        CoordinateSize.Text = $"{L.T("Sample")}   ·   {size.Width:0} × {size.Height:0} {unit}";
    }

    private void LanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        int i = LanguageList.SelectedIndex;
        if (syncing || i < 0) return;
        host.Change(host.Prefs with { Language = i == 0 ? "" : L.Languages[i - 1].Code });
    }

    private void OutputChanged(object sender, RoutedEventArgs e)
    {
        if (syncing) return;
        var mode = sender == RtssMode ? OutputMode.Rtss : sender == BrowserMode ? OutputMode.Browser : OutputMode.Desktop;
        host.Change(host.Prefs with { Output = mode });
    }

    private void ResetOffsets(object sender, RoutedEventArgs e)
    {
        host.Change(host.Prefs with { VoiceX = 0, VoiceY = 0, ChatX = 0, ChatY = 0 });
        Hint(L.T("Zeroed"));
    }

    private void CopyLink(object sender, RoutedEventArgs e)
    {
        if (host.BrowserLink is not { } link) return;
        try { Clipboard.SetText(link); Hint(L.T("LinkCopied")); }
        catch (COMException) { Hint(L.T("ClipboardBusy")); }
    }

    private void RotateLink(object sender, RoutedEventArgs e)
    {
        host.RenewLink();
        if (host.BrowserLink != null) Hint(L.T("Rotated"));
    }

    private void LoadScreens()
    {
        var all = Forms.Screen.AllScreens.OrderByDescending(screen => screen.Primary).ToArray();
        Screens.Items.Clear();
        devices.Clear();
        devices.Add("");
        devices.Add(Options.FollowForeground);
        Screens.Items.Add(L.T("Primary"));
        Screens.Items.Add(L.T("Foreground"));
        foreach (var screen in all)
        {
            devices.Add(screen.DeviceName);
            Screens.Items.Add($"{L.T("Monitor")} {screen.DeviceName.Replace(@"\\.\DISPLAY", "")}    {screen.Bounds.Width} × {screen.Bounds.Height}" +
                (screen.Primary ? "  ·  " + L.T("PrimaryTag") : ""));
        }
        Screens.SelectedIndex = Math.Max(0, devices.IndexOf(host.Prefs.Monitor));
    }

    private void Sync()
    {
        syncing = true;
        try
        {
            var p = host.Prefs;
            if (shown != p)
            {
                if (p.Language != shown?.Language)
                {
                    L.Select(p.Language);
                    foreach (var pair in L.Items) Resources["i." + pair.Key] = pair.Value;
                    LanguageList.Items[0] = L.T("AutoLanguage");
                    LanguageList.SelectedIndex = Array.FindIndex(L.Languages, x => x.Code == p.Language) + 1;
                    LoadScreens();
                    ServerList.Items.Clear();
                    DraftHint.Text = L.T("DraftHint");
                    PreviewLabel.Text = L.T(preview.IsEnabled ? "Previewing" : "PreviewBtn");
                    hint.Stop();
                }
                shown = p;
                LaunchRtssBox.IsChecked = p.LaunchRtss;
                LaunchRtssBox.Visibility = p.Output == OutputMode.Rtss ? Visibility.Visible : Visibility.Collapsed;
                TuneBox.IsChecked = p.FineTune;
                Offsets.IsEnabled = p.FineTune;
                Offsets.Opacity = p.FineTune ? 1 : .45;
                VoiceXBox.Assign(p.VoiceX, "X");
                VoiceYBox.Assign(p.VoiceY, "Y");
                ChatXBox.Assign(p.ChatX, "X");
                ChatYBox.Assign(p.ChatY, "Y");
                (p.Output switch { OutputMode.Rtss => RtssMode, OutputMode.Browser => BrowserMode, _ => DesktopMode }).IsChecked = true;
                BrowserActions.Visibility = p.Output == OutputMode.Browser ? Visibility.Visible : Visibility.Collapsed;
                OutputHelp.Text = L.T(p.Output switch { OutputMode.Rtss => "RTSSHint", OutputMode.Browser => "BrowserHint", _ => "DesktopHint" });
                FineScene.Preferences = p;
                UpdateRegion();
                FineScene.InvalidateVisual();
                EnabledBox.IsChecked = p.Visible;
                (p.Mode == VoiceMode.Everyone ? Everyone : Speakers).IsChecked = true;
                IdleBar.Value = p.IdlePercent;
                IdleRow.Opacity = p.Mode == VoiceMode.Speakers ? .47 : 1;
                IdleRow.IsEnabled = p.Mode == VoiceMode.Everyone;
                IdleValue.Text = p.IdlePercent + "%";
                ScaleBar.Value = p.Scale;
                ScaleValue.Text = p.Scale + "%";
                MarginBar.Value = p.Margin;
                MarginValue.Text = p.Margin.ToString();
                MarginRow.ToolTip = L.T("MarginTip");
                SecondsBar.Value = p.ChatSeconds;
                SecondsValue.Text = L.T("Seconds", p.ChatSeconds);
                MovesBox.IsChecked = p.ShowMoves;
                ChatPageToggle.IsChecked = TextBoxToggle.IsChecked = p.ShowChat;
                ((RadioButton)FindName("Voice" + (int)p.VoiceCorner)).IsChecked = true;
                ((RadioButton)FindName("Chat" + (int)p.TextCorner)).IsChecked = true;
                FullscreenBox.IsChecked = p.FullscreenOnly;
                Screens.SelectedIndex = Math.Max(0, devices.IndexOf(p.Monitor));
                HotkeysBox.IsChecked = p.Hotkeys;
                if (!Port.IsKeyboardFocusWithin) Port.Text = p.Port.ToString();
                StartupBox.IsChecked = StartupLink.Enabled;
                DemoScene.Preferences = p;
                DemoScene.InvalidateVisual();
                DisabledBanner.Visibility = p.Visible ? Visibility.Collapsed : Visibility.Visible;
                Shortcuts.Visibility = p.Hotkeys ? Visibility.Visible : Visibility.Collapsed;
                PreviewKey.Visibility = p.Hotkeys ? Visibility.Visible : Visibility.Collapsed;
                KeysOff.Visibility = p.Hotkeys ? Visibility.Collapsed : Visibility.Visible;
                SecondsRow.Opacity = p.ShowChat ? 1 : .47;
                SecondsRow.IsEnabled = p.ShowChat;
            }
            OutputState.Text = host.OutputStatus;
            CopyBrowser.IsEnabled = host.BrowserLink != null;
            if (p.Output == OutputMode.Browser) UpdateRegion();
            if (!hint.IsEnabled) Footer.Text = DefaultFooter();
            StateDot.Fill = host.Status == LinkStatus.Ready ? new SolidColorBrush(Color.FromRgb(85, 229, 176))
                : new SolidColorBrush(Color.FromRgb(250, 185, 111));
            StateText.Text = host.StatusLabel;
            LinkTitle.Text = host.StatusLabel;
            LinkInfo.Text = host.KeyProblem ? L.T("KeyProblem") : host.Status switch
            {
                LinkStatus.Ready when host.Data.Current is { } room => L.T("ReadyDetail", room.Count),
                LinkStatus.Ready => L.T("Authorized"),
                LinkStatus.Authorizing or LinkStatus.Rejected => L.T("Allow"),
                LinkStatus.KeyError => L.T("BadKey"),
                LinkStatus.WrongEndpoint => L.T("WrongPort"),
                _ => L.T("ConnectHint")
            };
            HotkeyHint.Text = !p.Hotkeys ? L.T("HotkeysOff") :
                host.Conflicts.Length > 0 ? L.T("ConflictHint", host.Conflicts) : L.T("HotkeysHint");
            if (!rooms.SequenceEqual(host.Data.Rooms) || ServerList.Items.Count == 0)
            {
                rooms = host.Data.Rooms;
                servers.Clear();
                ServerList.Items.Clear();
                servers.Add(null);
                ServerList.Items.Add(L.T("AutoServer"));
                foreach (var entry in rooms)
                {
                    servers.Add(entry.ConnectionId);
                    ServerList.Items.Add($"{entry.Server}  /  {entry.Channel}");
                }
            }
            ServerList.SelectedIndex = Math.Max(0, servers.IndexOf(host.Pin));
            if (host.Data.Current is { } active)
                ServerList.ToolTip = $"{active.Server}  /  {active.Channel}";
            else ServerList.ToolTip = null;
            UpdateMessages();
        }
        finally { syncing = false; }
    }

    private void UpdateMessages()
    {
        var messages = host.Data.Messages;
        RoomName.Text = host.Data.Current?.Channel ?? L.T("Chat");
        ChatCount.Text = L.T("ChatCount", messages.Length);
        ChatEmptyTitle.Text = !host.Prefs.ShowChat ? L.T("ChatOff") : host.Data.Current == null ? L.T("NoRoom") : L.T("Empty");
        ChatEmptyBody.Text = !host.Prefs.ShowChat ? L.T("ChatOffHint") :
            host.Data.Current == null ? L.T("JoinHint") : L.T("EmptyHint");
        ChatEmpty.Visibility = messages.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (previous != null && previous.SequenceEqual(messages)) return;
        bool bottom = MessagesScroll.ScrollableHeight - MessagesScroll.VerticalOffset < 24;
        int start = 0;
        if (previous != null && messages.Length >= previous.Length && previous.SequenceEqual(messages.Take(previous.Length)))
            start = previous.Length;
        else MessageItems.Children.Clear();
        for (int i = start; i < messages.Length; i++)
        {
            var item = messages[i];
            var meta = new TextBlock { Text = $"{item.Name}     {item.Time.ToLocalTime():HH:mm:ss}", FontSize = 12,
                FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Accent"), Margin = new(0, 5, 0, 3) };
            var content = new TextBlock { Text = item.Text, TextWrapping = TextWrapping.Wrap, LineHeight = 21, Margin = new(0, 0, 0, 9) };
            MessageItems.Children.Add(meta);
            MessageItems.Children.Add(content);
        }
        previous = messages;
        if (bottom) MessagesScroll.ScrollToBottom();
    }

    private string DefaultFooter() => host.SaveFailed ? L.T("SaveFailed") : L.T("AutoSave");

    private void Hint(string text)
    {
        Footer.Text = text;
        hint.Stop();
        hint.Start();
    }

    private void PageChanged(object sender, RoutedEventArgs e)
    {
        HudPage.Visibility = sender == HudNav ? Visibility.Visible : Visibility.Collapsed;
        ChatPage.Visibility = sender == ChatNav ? Visibility.Visible : Visibility.Collapsed;
        AdvancedPage.Visibility = sender == AdvancedNav ? Visibility.Visible : Visibility.Collapsed;
        if (sender == AdvancedNav) UpdateRegion();
        ConnectPage.Visibility = sender == ConnectNav ? Visibility.Visible : Visibility.Collapsed;
        if (sender == ChatNav) MessagesScroll.ScrollToBottom();
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        if (!syncing) host.Change(host.Prefs with { Mode = sender == Speakers ? VoiceMode.Speakers : VoiceMode.Everyone });
    }

    private void ToggleChanged(object sender, RoutedEventArgs e)
    {
        if (syncing) return;
        host.Change(host.Prefs with
        {
            Visible = EnabledBox.IsChecked == true,
            ShowChat = (sender == ChatPageToggle ? ChatPageToggle : TextBoxToggle).IsChecked == true,
            ShowMoves = MovesBox.IsChecked == true,
            FullscreenOnly = FullscreenBox.IsChecked == true,
            FineTune = TuneBox.IsChecked == true,
            LaunchRtss = LaunchRtssBox.IsChecked == true,
            Hotkeys = HotkeysBox.IsChecked == true
        });
    }

    private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (syncing) return;
        host.Change(host.Prefs with { IdlePercent = (int)IdleBar.Value, Scale = (int)ScaleBar.Value,
            Margin = (int)MarginBar.Value, ChatSeconds = (int)SecondsBar.Value });
    }

    private void CornerChanged(object sender, RoutedEventArgs e)
    {
        if (syncing || sender is not RadioButton radio || !int.TryParse(radio.Tag?.ToString(), out var n)) return;
        host.Change(radio.GroupName == "Voice" ? host.Prefs with { VoiceCorner = (Corner)n } :
            host.Prefs with { TextCorner = (Corner)n });
    }

    private void ScreenChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!syncing && Screens.SelectedIndex >= 0) host.Change(host.Prefs with { Monitor = devices[Screens.SelectedIndex] });
    }

    private void ServerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!syncing && ServerList.SelectedIndex >= 0) host.SelectServer(servers[ServerList.SelectedIndex]);
    }

    private void StartupChanged(object sender, RoutedEventArgs e)
    {
        try { StartupLink.Set(StartupBox.IsChecked == true); }
        catch (Exception ex) when (ex is IOException or COMException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            StartupBox.IsChecked = StartupLink.Enabled;
            Hint(L.T("StartupError"));
            MessageBox.Show(this, L.T("StartupDetail"), L.T("StartupError"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ResetLayout(object sender, RoutedEventArgs e)
    {
        var d = new Options();
        host.Change(host.Prefs with { Scale = d.Scale, Margin = d.Margin, IdlePercent = d.IdlePercent,
            FineTune = false, VoiceX = 0, VoiceY = 0, ChatX = 0, ChatY = 0,
            VoiceCorner = d.VoiceCorner, TextCorner = d.TextCorner, Monitor = d.Monitor });
        Hint(L.T("ResetDone"));
    }

    private void Reconnect(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Port.Text, out int port) || port is < 1 or > 65535)
        {
            Hint(L.T("PortError"));
            Port.Focus();
            Port.SelectAll();
            return;
        }
        if (port == host.Prefs.Port) host.Reconnect();
        else host.Change(host.Prefs with { Port = port });
        Hint(L.T("Connecting"));
    }

    private void AuthorizeAgain(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Files.Key))
        {
            if (MessageBox.Show(this, L.T("ReauthBody"),
                    L.T("Reauth"), MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK) return;
            try { File.Delete(Files.Key); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Hint(L.T("KeyUpdateError")); return; }
        }
        host.Reconnect();
    }

    private void PreviewClick(object sender, RoutedEventArgs e)
    {
        host.Preview();
        preview.Stop();
        PreviewLabel.Text = L.T("Previewing");
        preview.Start();
    }

    private void CopyDraft(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Draft.Text)) { Draft.Focus(); Hint(L.T("NoDraft")); return; }
        try
        {
            Clipboard.SetText(Draft.Text);
            DraftHint.Text = StartupLink.OpenTeamSpeak()
                ? L.T("Copied") : L.T("CopiedManual");
        }
        catch (COMException) { DraftHint.Text = L.T("ClipboardBusy"); }
    }

    private void LaunchClient(object sender, RoutedEventArgs e)
    {
        if (!StartupLink.OpenTeamSpeak()) Hint(L.T("MissingTs"));
    }

    private void MoveWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void OpenConnectPage(object sender, RoutedEventArgs e) => ConnectNav.IsChecked = true;
    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void QuitOverlay(object sender, RoutedEventArgs e) => host.ExitApp();
    private void HandleKey(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
}
