using SteambirdsLauncher.Core;
using SteambirdsShared;

namespace SteambirdsLauncher.UI;

// "Discord" tab of Server > Deaths: post every death on this server to a Discord channel, "John Doe died in the Bomb Factory at level 12", with the GIF of the
// death when there is one and as plain text when there is not. The steps to get the webhook address are on the page itself, the address is kept
// masked, and a test message shows the connection and the look of the sentence before anything is saved. The page edits discord.json
// (Shared\Discord\DiscordSettings.cs; the server reads it again by itself, so a saved change applies at once) and shows how the last post went
// (discord-status.json, written by the server). Nothing here ever shows or logs the address unmasked unless the host presses Show.
// docs\discord-deaths.md.
internal sealed class DiscordFeedPage : UserControl
{
    // Each section is a card this wide; on a window wide enough for two, the second sits beside the first.
    private const int ContentWidth = 700;
    private const int TextWidth = 650;
    private const string GuideUrl = "https://support.discord.com/hc/en-us/articles/228383668-Intro-to-Webhooks";
    private static readonly TimeSpan NoticeLife = TimeSpan.FromSeconds(8);
    private static readonly HttpClient http = DiscordWebhook.CreateClient();

    private readonly LauncherContext context;
    private readonly ToolTip tip;
    private readonly StatusPill pill = new StatusPill { Margin = new Padding(3, 5, 8, 3) };
    private readonly Label stateLabel;
    private readonly Label lastLabel;
    private readonly ThemedButton saveButton;
    private readonly ThemedButton undoButton;
    private readonly Label savedLabel;
    private readonly Panel body;
    private readonly System.Windows.Forms.Timer timer;

    private DiscordSettings saved = new DiscordSettings();
    private string stamp = "\0";
    private bool dirty;
    private bool loading;
    private bool testing;
    private bool built;
    private string notice = "";
    private DateTime noticeUntil = DateTime.MinValue;
    private DateTime? testedAt;

    // Built again by every Reload.
    private ThemedCheckBox enabledBox = null!;
    private ThemedTextBox urlBox = null!;
    private ThemedButton showButton = null!;
    private ThemedButton testButton = null!;
    private Label urlHint = null!;
    private Label testResult = null!;
    private ThemedTextBox messageBox = null!;
    private Label previewLabel = null!;
    private ThemedCheckBox lostBox = null!;
    private ThemedTextBox lostMessageBox = null!;
    private ThemedTextBox nameBox = null!;
    private ThemedCheckBox gifBox = null!;
    private NumberBox waitBox = null!;
    private NumberBox sizeBox = null!;
    private Label clipsWarning = null!;
    private ThemedCheckBox ownBox = null!;
    private ThemedCheckBox simBox = null!;
    private ThemedCheckBox tutorialBox = null!;

    public DiscordFeedPage(LauncherContext context)
    {
        this.context = context;
        tip = context.ToolTip;

        stateLabel = Ui.Text("");
        stateLabel.Margin = new Padding(3, 6, 3, 3);
        var stateRow = Ui.Flow(pill, stateLabel);
        stateRow.Dock = DockStyle.Top;
        lastLabel = Ui.Note("");
        lastLabel.Dock = DockStyle.Top;
        lastLabel.AutoSize = true;
        lastLabel.Margin = new Padding(3, 0, 3, 6);

        saveButton = Ui.Primary(L.T("Save"), (_, _) => Save());
        undoButton = Ui.Button(L.T("Undo changes"), (_, _) => Reload());
        savedLabel = Ui.Note("");
        ThemedButton resetButton = Ui.Button(ServerDefaultsPrompt.ButtonText, (_, _) => ResetToDefaults());
        tip.SetToolTip(resetButton, L.T("Puts the default message, items line, bot name and limits in the form. The channel address and the on/off switch stay, and nothing is saved until you click Save."));
        var toolbar = Ui.WrapFlow(saveButton, undoButton, resetButton, savedLabel);
        toolbar.Dock = DockStyle.Top;

        body = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

        Controls.Add(body);
        Controls.Add(toolbar);
        Controls.Add(lastLabel);
        Controls.Add(stateRow);

        // The two lines under the header can carry a whole sentence from Discord or from the disk: wrapped inside the page, never past its edge.
        Resize += (_, _) => FitHeaderLabels();
        FitHeaderLabels();

        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        timer.Tick += (_, _) =>
        {
            if (!Visible) return;
            // Changed by someone else (the file edited by hand): shown again, unless this page has unsaved changes of its own.
            if (!dirty && !testing && DiscordFeedFile.Stamp() != stamp) Reload();
            else
            {
                UpdateHeader();
                RefreshClipsWarning();
            }
        };
        timer.Start();
        VisibleChanged += (_, _) =>
        {
            if (!Visible) return;
            if (!dirty && !testing && DiscordFeedFile.Stamp() != stamp) Reload();
            else RefreshClipsWarning();
        };

        Reload();
    }

    private void FitHeaderLabels()
    {
        int width = Math.Max(260, ClientSize.Width - 16);
        lastLabel.MaximumSize = new Size(width, 0);
        savedLabel.MaximumSize = new Size(width, 0);
    }

    // ------------------------------------------------------------------ loading

    private void Reload()
    {
        body.Controls.Clear();
        built = false;
        dirty = false;
        stamp = DiscordFeedFile.Stamp();

        try
        {
            saved = DiscordFeedFile.Load();
        }
        catch (Exception e)
        {
            saved = new DiscordSettings();
            UpdateButtons();
            UpdateHeader();
            Label error = Ui.Wrapping(L.F("Could not read discord.json: {0}\n\nFix the file, or delete it to start again. The server keeps the Discord feed off while it cannot read the file.", e.Message), TextWidth, gray: false);
            error.Location = new Point(3, 8);
            Ui.SetRole(error, TextRole.Bad);
            var open = Ui.Button(L.T("Open discord.json"), (_, _) => Ui.OpenFile(FindForm(), DiscordFeedFile.FilePath));
            open.Location = new Point(3, error.Bottom + 8);
            body.Controls.Add(error);
            body.Controls.Add(open);
            return;
        }

        BuildBody();
        built = true;
        FillForm(saved);
        UpdateButtons();
        UpdateHeader();
    }

    // ------------------------------------------------------------------ layout

    private void BuildBody()
    {
        loading = true;

        // ---- 1. connect
        Control steps = Steps(
            L.T("In Discord, open the server and the channel where the deaths should appear (for example #deaths). You need the Manage Webhooks permission there."),
            L.T("Open the channel's settings (the gear next to its name) > Integrations > Webhooks > New Webhook. Pick the channel. The name you give the webhook does not matter: the bot name below is used."),
            L.T("Click Copy Webhook URL."),
            L.T("Paste the address in the box below (the Paste button does it) and press Send a test message. A message should show up in the channel."),
            L.T("Turn on Post every death to Discord, in the second box, and press Save."));

        ThemedButton guideButton = Ui.Button(L.T("Open Discord's own guide"), (_, _) => Ui.OpenUrl(FindForm(), GuideUrl));
        tip.SetToolTip(guideButton, L.T("Opens Discord's help page about webhooks in your browser."));

        urlBox = new ThemedTextBox { Width = 440, UseSystemPasswordChar = true, MaxLength = 300, Margin = new Padding(3, 4, 3, 3), PlaceholderText = "https://discord.com/api/webhooks/..." };
        tip.SetToolTip(urlBox, L.T("The webhook address from Discord (Copy Webhook URL). It is hidden here; press Show to see it."));
        showButton = Ui.Button(L.T("Show"), (_, _) => ToggleShown());
        tip.SetToolTip(showButton, L.T("Shows or hides the address. Hide it while you stream or share your screen."));
        ThemedButton pasteButton = Ui.Button(L.T("Paste"), (_, _) => PasteAddress());
        tip.SetToolTip(pasteButton, L.T("Puts the address you copied in Discord into the box."));
        urlHint = Ui.Note("");
        urlHint.Margin = new Padding(3, 0, 3, 6);

        testButton = Ui.Button(L.T("Send a test message"), (_, _) => SendTest());
        tip.SetToolTip(testButton, L.T("Posts one message to the channel with the address above, showing how a death will look. It does not need the server to be running or the changes to be saved."));
        // Under the button, wrapping: Discord's refusal can be a whole sentence and must not run past the card.
        testResult = Ui.Note("");
        testResult.MaximumSize = new Size(TextWidth, 0);
        testResult.Margin = new Padding(3, 2, 3, 6);

        Label secret = Ui.Wrapping(L.T("The address is a password for that channel: anyone who has it can post there. It is saved only in discord.json on this PC. It is never sent to players, and it is never part of a release or of the backups of your saves. If it leaks, delete the webhook in Discord and make a new one."), TextWidth, gray: true);
        secret.Margin = new Padding(3, 4, 3, 0);

        var connect = Vertical(steps, guideButton, Ui.Bold(L.T("Webhook address")), Ui.Flow(urlBox, showButton, pasteButton), urlHint,
            testButton, testResult, secret);
        Card connectCard = HelpIds.Mark(Section(L.T("1. Connect a Discord channel"), connect), "connect");

        // ---- 2. what is posted
        enabledBox = new ThemedCheckBox
        {
            Text = L.T("Post every death to Discord"),
            OffText = L.T("Posting deaths to Discord is off"),
            Switch = true,
            Margin = new Padding(3, 2, 3, 8)
        };
        tip.SetToolTip(enabledBox, L.T("Off: nothing is posted, but the address stays saved. Turning it on needs a valid address."));

        messageBox = new ThemedTextBox { Width = 380, MaxLength = 300, Margin = new Padding(3, 4, 3, 3) };
        tip.SetToolTip(messageBox, L.T("The sentence posted for a death. Write it in your own language."));
        HelpButton messageHelp = Ui.Help(L.T("Words in curly brackets are replaced by what happened:\n- `{player}` the pilot's name\n- `{theplace}` where, as it reads after \"in\": the Bomb Factory, Rebel City\n- `{place}` the same without the article: Bomb Factory\n- `{plane}` the plane's name\n- `{level}` the plane's level\n- `{pilot}` the pilot's level\n- `{reason}` how the plane was lost\n% Star Put text between two `**` to make it bold. Names of players cannot add formatting, links or mentions."), L.T("The message"));
        ThemedButton defaultMessage = Ui.Quiet(L.T("Default"), (_, _) => messageBox.Text = DiscordSettings.DefaultMessage);
        previewLabel = Ui.Note("");
        previewLabel.MaximumSize = new Size(470, 0);
        previewLabel.Margin = new Padding(3, 0, 3, 8);

        lostBox = new ThemedCheckBox { Text = L.T("Say which items the player lost"), Margin = new Padding(3, 6, 3, 3) };
        tip.SetToolTip(lostBox, L.T("When a plane is lost and items go with it (the equipped items and the cargo that the storage did not save, as items.json decides), a second line lists them. Nothing is added when no item was lost. The starter gear is not listed, and item names are in English."));
        lostMessageBox = new ThemedTextBox { Width = 380, MaxLength = 300, Margin = new Padding(3, 4, 3, 3) };
        tip.SetToolTip(lostMessageBox, L.T("The line that lists the lost items, under the sentence."));
        HelpButton lostHelp = Ui.Help(L.T("`{items}` the items the death cost, each name once with its count: Heavy Cannon, Repair Kit x2\n% Info The line is only posted when the plane was lost and items went with it.\n% Star Put text between two `**` to make it bold."), L.T("The items line"));
        ThemedButton defaultLost = Ui.Quiet(L.T("Default"), (_, _) => lostMessageBox.Text = DiscordSettings.DefaultLostItemsMessage);

        nameBox = new ThemedTextBox { Width = 240, MaxLength = 80, Margin = new Padding(3, 4, 3, 3), PlaceholderText = DiscordSettings.DefaultBotName };
        tip.SetToolTip(nameBox, L.T("The name the messages come from in the channel. Discord refuses a name with \"discord\" or \"clyde\" in it: then the webhook's own name is used."));

        gifBox = new ThemedCheckBox { Text = L.T("Attach the GIF of the death when there is one"), Margin = new Padding(3, 6, 3, 3) };
        tip.SetToolTip(gifBox, L.T("A death with no GIF (the player's game does not record one, or it did not arrive in time) is posted as text only. Off: always text only."));
        waitBox = new NumberBox { Minimum = 0, Maximum = 120, Width = 70, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        tip.SetToolTip(waitBox, L.T("A death is posted when its GIF arrives, or after this wait as text only. The GIF takes a few seconds to be saved and sent. 0 = do not wait."));
        sizeBox = new NumberBox { Minimum = 1, Maximum = 100, Width = 70, TextAlign = HorizontalAlignment.Right, Margin = new Padding(3, 4, 3, 3) };
        tip.SetToolTip(sizeBox, L.T("A bigger GIF is not attached (the text is posted). Discord takes up to 10 MB on a server without boosts."));
        clipsWarning = Ui.Wrapping(L.T("Death clips are off on this server (death-clips.json), so a player on another PC has no GIF here: those deaths are posted as text only."), 470, gray: false);
        Ui.SetRole(clipsWarning, TextRole.Warn);
        clipsWarning.Visible = false;

        ownBox = new ThemedCheckBox { Text = L.T("Include the deaths of my own game"), Margin = new Padding(3, 6, 3, 3) };
        tip.SetToolTip(ownBox, L.T("The game on this PC. Its GIF is read from the game's folder, nothing is copied."));
        simBox = new ThemedCheckBox { Text = L.T("Combat Sim"), Margin = new Padding(3, 6, 12, 3) };
        tutorialBox = new ThemedCheckBox { Text = L.T("Training Grounds"), Margin = new Padding(3, 6, 3, 3) };
        tip.SetToolTip(simBox, L.T("Practice rooms are left out unless you turn them on."));
        tip.SetToolTip(tutorialBox, L.T("Practice rooms are left out unless you turn them on."));

        var options = Ui.Table(2);
        options.Dock = DockStyle.Top;
        Ui.AddRow(options, Ui.Text(L.T("Message:")), Ui.Flow(messageBox, messageHelp, defaultMessage));
        Ui.AddRow(options, null, previewLabel);
        Ui.AddRow(options, null, lostBox);
        Ui.AddRow(options, Ui.Text(L.T("Items line:")), Ui.Flow(lostMessageBox, lostHelp, defaultLost));
        Ui.AddRow(options, Ui.Text(L.T("Bot name:")), nameBox);
        Ui.AddRow(options, null, gifBox);
        Ui.AddRow(options, Ui.Text(L.T("Wait for the GIF:")), Ui.Flow(waitBox, Ui.Note(L.T("seconds"))));
        Ui.AddRow(options, Ui.Text(L.T("GIF size limit:")), Ui.Flow(sizeBox, Ui.Note(L.T("MB"))));
        Ui.AddRow(options, null, clipsWarning);
        Ui.AddRow(options, null, ownBox);
        Ui.AddRow(options, Ui.Text(L.T("Also post deaths in:")), Ui.Flow(simBox, tutorialBox));

        var posted = Vertical(enabledBox, options);
        Card postedCard = HelpIds.Mark(Section(L.T("2. What is posted"), posted), "posted");

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(0, 6, 0, 0)
        };
        flow.Controls.Add(connectCard);
        flow.Controls.Add(postedCard);
        body.Controls.Add(flow);

        urlBox.TextChanged += (_, _) => { OnEdit(); UpdateAddressHint(); };
        messageBox.TextChanged += (_, _) => { OnEdit(); UpdatePreview(); };
        lostBox.CheckedChanged += (_, _) => { OnEdit(); UpdatePreview(); };
        lostMessageBox.TextChanged += (_, _) => { OnEdit(); UpdatePreview(); };
        nameBox.TextChanged += (_, _) => OnEdit();
        enabledBox.CheckedChanged += (_, _) => OnEdit();
        gifBox.CheckedChanged += (_, _) => { OnEdit(); UpdateGifRows(); };
        waitBox.ValueChanged += (_, _) => OnEdit();
        sizeBox.ValueChanged += (_, _) => OnEdit();
        ownBox.CheckedChanged += (_, _) => OnEdit();
        simBox.CheckedChanged += (_, _) => OnEdit();
        tutorialBox.CheckedChanged += (_, _) => OnEdit();

        loading = false;
    }

    // The steps of the guide, one per row: the number on the left, the text wrapping beside it (a long step does not run under its number).
    private static Control Steps(params string[] steps)
    {
        TableLayoutPanel table = Ui.Table(2);
        table.Dock = DockStyle.None;
        table.Margin = new Padding(0, 0, 0, 6);
        for (int i = 0; i < steps.Length; i++)
        {
            Label number = Ui.Bold((i + 1) + ".");
            number.Margin = new Padding(3, 2, 6, 6);
            Ui.AddRow(table, number, Ui.Wrapping(steps[i], TextWidth - 30, gray: false));
        }
        return table;
    }

    private static FlowLayoutPanel Vertical(params Control[] controls)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Margin = Padding.Empty
        };
        panel.Controls.AddRange(controls);
        return panel;
    }

    private static Card Section(string title, Control content)
    {
        Card card = Ui.Group(title, content);
        card.Dock = DockStyle.None;
        card.MinimumSize = new Size(ContentWidth, 0);
        card.Margin = new Padding(0, 0, 14, 12);
        return card;
    }

    // ------------------------------------------------------------------ the form

    private void FillForm(DiscordSettings s)
    {
        loading = true;
        enabledBox.Checked = s.Enabled;
        urlBox.Text = s.WebhookUrl;
        messageBox.Text = s.Message;
        lostBox.Checked = s.ShowLostItems;
        lostMessageBox.Text = s.LostItemsMessage;
        nameBox.Text = s.BotName;
        gifBox.Checked = s.SendGif;
        waitBox.Value = Math.Clamp(s.GifWaitSeconds, 0, 120);
        sizeBox.Value = Math.Clamp(s.MaxUploadMegabytes, 1, 100);
        ownBox.Checked = s.OwnDeaths;
        simBox.Checked = s.CombatSim;
        tutorialBox.Checked = s.Tutorial;
        loading = false;
        UpdateAddressHint();
        UpdatePreview();
        UpdateGifRows();
    }

    // The look and the limits go back to the defaults. The channel address (a password) and the switch are the host's own and stay;
    // the form is only filled, so nothing is written (and no copy of discord.json is made) until Save.
    private void ResetToDefaults()
    {
        if (!Ui.Confirm(FindForm(), L.T("Put the default message, items line, bot name and limits in the form? The channel address and the on/off switch stay. Nothing is saved until you click Save."))) return;
        FillForm(new DiscordSettings { Enabled = enabledBox.Checked, WebhookUrl = urlBox.Text.Trim() });
        dirty = true;
        UpdateButtons();
    }

    private DiscordSettings Collect() => new DiscordSettings
    {
        Enabled = enabledBox.Checked,
        WebhookUrl = urlBox.Text.Trim(),
        BotName = nameBox.Text.Trim(),
        Message = messageBox.Text.Trim(),
        ShowLostItems = lostBox.Checked,
        LostItemsMessage = lostMessageBox.Text.Trim(),
        SendGif = gifBox.Checked,
        GifWaitSeconds = (int)waitBox.Value,
        MaxUploadMegabytes = (int)sizeBox.Value,
        OwnDeaths = ownBox.Checked,
        CombatSim = simBox.Checked,
        Tutorial = tutorialBox.Checked
    };

    private void OnEdit()
    {
        if (loading) return;
        dirty = true;
        testedAt = null;
        UpdateButtons();
    }

    private void ToggleShown()
    {
        urlBox.UseSystemPasswordChar = !urlBox.UseSystemPasswordChar;
        showButton.Text = urlBox.UseSystemPasswordChar ? L.T("Show") : L.T("Hide");
    }

    private void PasteAddress()
    {
        string text;
        try
        {
            text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            text = "";
        }
        if (text.Length == 0)
        {
            Ui.ShowInfo(FindForm(), L.T("There is no text to paste. In Discord, click Copy Webhook URL first."));
            return;
        }
        urlBox.Text = text;
        urlBox.Focus();
    }

    private void UpdateAddressHint()
    {
        string text = urlBox.Text.Trim();
        if (text.Length == 0)
        {
            Ui.SetStatus(urlHint, L.T("Nothing here yet: follow the steps above."), TextRole.Muted);
        }
        else if (DiscordWebhook.TryNormalizeUrl(text, out _, out _))
        {
            Ui.SetStatus(urlHint, L.T("This looks like a Discord webhook address."), TextRole.Good);
        }
        else
        {
            Ui.SetStatus(urlHint, L.T("This is not a Discord webhook address. It starts with https://discord.com/api/webhooks/"), TextRole.Warn);
        }
    }

    private void UpdatePreview()
    {
        lostMessageBox.Enabled = lostBox.Checked;
        string text = DiscordDeathText.Compose(Collect(), DiscordDeathFacts.Sample).Replace("**", "");
        Ui.SetStatus(previewLabel, L.F("Preview: {0}", text), TextRole.Muted);
    }

    // The wait and the size only matter when the GIF is attached, and a server without death clips has no GIF of players on other PCs.
    private void UpdateGifRows()
    {
        waitBox.Enabled = gifBox.Checked;
        sizeBox.Enabled = gifBox.Checked;
        RefreshClipsWarning();
    }

    // death-clips.json is edited elsewhere (the host's file, or by hand), so the warning is checked again while this page is open.
    private void RefreshClipsWarning()
    {
        if (!built) return;
        bool show = gifBox.Checked && DiscordFeedFile.DeathClipsKept() == false;
        if (clipsWarning.Visible != show) clipsWarning.Visible = show;
    }

    private void UpdateButtons()
    {
        saveButton.Enabled = dirty;
        undoButton.Enabled = dirty;
        if (dirty)
        {
            Ui.SetStatus(savedLabel, L.T("You have changes that are not saved."), TextRole.Warn);
        }
        else if (notice.Length > 0 && DateTime.UtcNow < noticeUntil)
        {
            Ui.SetStatus(savedLabel, notice, TextRole.Good);
        }
        else
        {
            notice = "";
            Ui.SetStatus(savedLabel, "", TextRole.Muted);
        }
    }

    // ------------------------------------------------------------------ save

    private void Save()
    {
        DiscordSettings s = Collect();
        if (s.Enabled && !DiscordWebhook.TryNormalizeUrl(s.WebhookUrl, out _, out _))
        {
            Ui.ShowError(FindForm(), L.T("The feed cannot be turned on without a valid Discord webhook address. Paste the address from Discord (steps above), or turn the switch off."));
            urlBox.Focus();
            return;
        }

        try
        {
            DiscordFeedFile.Save(s);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Ui.ShowError(FindForm(), L.F("Could not save discord.json: {0}", e.Message));
            return;
        }

        saved = DiscordSettings.Parse(File.ReadAllText(DiscordFeedFile.FilePath));
        stamp = DiscordFeedFile.Stamp();
        dirty = false;
        notice = s.Ready ? L.T("Saved. The server uses it at once, no restart needed.") : L.T("Saved. The Discord feed is off.");
        noticeUntil = DateTime.UtcNow + NoticeLife;
        if (urlBox.Text != saved.WebhookUrl)
        {
            loading = true;
            urlBox.Text = saved.WebhookUrl;
            loading = false;
        }
        UpdateButtons();
        UpdateHeader();
    }

    // ------------------------------------------------------------------ test message

    private void SendTest()
    {
        if (testing) return;
        string text = urlBox.Text.Trim();
        if (!DiscordWebhook.TryNormalizeUrl(text, out string url, out _))
        {
            Ui.SetStatus(testResult, L.T("Paste a Discord webhook address first (steps above)."), TextRole.Warn);
            urlBox.Focus();
            return;
        }

        string sentence = DiscordDeathText.Compose(Collect(), DiscordDeathFacts.Sample);
        var post = new DiscordPost
        {
            Content = DiscordWebhook.Limit(L.T("Test message from your Steambirds server. This is how a death will look:") + "\n" + sentence),
            UserName = nameBox.Text
        };

        testing = true;
        testButton.Enabled = false;
        Ui.SetStatus(testResult, L.T("Sending..."), TextRole.Muted);
        Task.Run(async () =>
        {
            DiscordResult result = await DiscordWebhook.SendAsync(http, url, post).ConfigureAwait(false);
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                testing = false;
                testButton.Enabled = true;
                if (result.Ok)
                {
                    testedAt = DateTime.Now;
                    Ui.SetStatus(testResult, L.T("Sent. Look for the message in the channel."), TextRole.Good);
                }
                else
                {
                    testedAt = null;
                    Ui.SetStatus(testResult, FailureText(result.Failure, result.Detail, result.Status), TextRole.Bad);
                }
                UpdateHeader();
            }));
        });
    }

    // Each reason in the player's language (the server's English Detail only goes into its log).
    private static string FailureText(DiscordFailure failure, string detail, int status) => failure switch
    {
        DiscordFailure.BadUrl => L.T("This is not a Discord webhook address."),
        DiscordFailure.Network => L.T("Could not reach Discord. Check the internet connection of this PC."),
        DiscordFailure.Timeout => L.T("Discord did not answer in time. Try again."),
        DiscordFailure.UnknownWebhook => L.T("Discord does not know this webhook: it was deleted, or the address is wrong. Make a new webhook and paste its address."),
        DiscordFailure.TooBig => L.T("The GIF is bigger than this Discord server takes. Lower the GIF size limit."),
        DiscordFailure.RateLimited => L.T("Discord asked to slow down. Try again in a minute."),
        DiscordFailure.Refused => detail.Length > 0 ? L.F("Discord refused the message: {0}", detail) : L.F("Discord refused the message (error {0}).", status),
        DiscordFailure.Server => L.F("Discord had a problem (error {0}). Try again later.", status),
        _ => detail
    };

    // ------------------------------------------------------------------ header: how it stands

    private void UpdateHeader()
    {
        bool running = context.Server.State == ServerState.Running;
        if (!saved.Enabled && saved.WebhookUrl.Length == 0)
        {
            pill.Set(L.T("Not set up"), TextRole.Muted);
            Ui.SetStatus(stateLabel, L.T("Every death on this server can be posted to a Discord channel. Follow the steps below."), TextRole.Normal);
        }
        else if (!saved.Enabled)
        {
            pill.Set(L.T("Off"), TextRole.Warn);
            Ui.SetStatus(stateLabel, L.T("The address is saved, but the feed is switched off: nothing is posted."), TextRole.Normal);
        }
        else if (!saved.Ready)
        {
            pill.Set(L.T("Check the address"), TextRole.Bad);
            Ui.SetStatus(stateLabel, L.T("The feed is on, but the saved address is not a Discord webhook address: nothing is posted."), TextRole.Normal);
        }
        else
        {
            pill.Set(L.T("On"), TextRole.Good);
            string where = L.F("Every death is posted to {0}", DiscordWebhook.Mask(saved.WebhookUrl));
            Ui.SetStatus(stateLabel, running ? where : where + "  ·  " + L.T("(deaths are posted while the server is running)"), TextRole.Normal);
        }

        DiscordStatus? last = DiscordFeedFile.ReadStatus();
        if (last == null)
        {
            Ui.SetStatus(lastLabel, testedAt.HasValue ? L.F("Test message sent at {0}.", testedAt.Value.ToString("T")) : L.T("No death has been posted yet."), TextRole.Muted);
        }
        else if (last.Ok)
        {
            Ui.SetStatus(lastLabel, L.F("Last post: {0}  ·  {1} ({2})", GifLibrary.FriendlyTime(last.Time), last.Text,
                last.WithGif ? L.T("with its GIF") : L.T("text only")), TextRole.Muted);
        }
        else
        {
            Enum.TryParse(last.Failure, out DiscordFailure failure);
            Ui.SetStatus(lastLabel, L.F("The last post failed ({0}): {1}", GifLibrary.FriendlyTime(last.Time), FailureText(failure, last.Detail, 0)), TextRole.Bad);
        }
        UpdateButtons();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Stop();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }
}
