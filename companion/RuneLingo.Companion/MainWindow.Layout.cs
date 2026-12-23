namespace RuneLingo.Companion;

internal sealed partial class MainWindow
{
    private readonly Font brandFont = new("Segoe UI Semibold", 15);
    private readonly Font sectionFont = new("Segoe UI Semibold", 11);
    private readonly Label pageHeading = new() { AutoSize = true, ForeColor = Theme.Foreground };
    private readonly Label pageHint = Caption("");
    private readonly Label engineStatus = new() { Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = Theme.Muted };
    private readonly Panel engineDot = new() { Size = new Size(12, 14), ForeColor = Theme.Inactive, Margin = new Padding(0, 3, 5, 0) };
    private readonly CompanionButton translateNav = MenuButton(NavigationIcon.Outgoing);
    private readonly CompanionButton captureNav = MenuButton(NavigationIcon.Capture);
    private readonly CompanionButton gameNav = MenuButton(NavigationIcon.Game);
    private readonly CompanionButton modelsNav = MenuButton(NavigationIcon.Models);
    private readonly CompanionButton glossaryNav = MenuButton(NavigationIcon.Glossary);
    private readonly CompanionButton settingsNav = MenuButton(NavigationIcon.Settings);
    private Destination[] destinations = [];
    private Destination? currentDestination;

    private Control BuildShell()
    {
        destinations =
        [
            new(BindText(translateNav, "Исходящие", "Outgoing"), translationView, () => translateNav.Text,
                () => T("Подготовьте перевод и вставьте его в чат WoW.", "Translate a draft and paste it into WoW chat.")),
            new(BindText(captureNav, "Входящие", "Capture"), captureView, () => T("Входящий чат", "Chat capture")),
            new(BindText(gameNav, "Чат в WoW", "In-game chat"), gameView, () => gameNav.Text),
            new(BindText(modelsNav, "Модели", "Models"), modelView, () => modelsNav.Text),
            new(BindText(glossaryNav, "Словарь", "Glossary"), glossaryView, () => T("Игровой словарь", "Game glossary")),
            new(BindText(settingsNav, "Настройки", "Settings"), settingsView, () => settingsNav.Text)
        ];
        views.Margin = Padding.Empty;
        var navigation = BuildSidebar();
        foreach (var destination in destinations)
        {
            views.Controls.Add(destination.Content);
            destination.Button.Click += (_, _) => ShowView(destination.Content);
        }

        pageHeading.Font = titleFont;
        pageHeading.Margin = new Padding(0, 0, 0, 5);
        pageHeading.AccessibleRole = AccessibleRole.StaticText;
        pageHint.Margin = new Padding(0, 0, 0, 7);
        var content = Stack(new Padding(26, 22, 26, 18),
            (pageHeading, null), (pageHint, null), (views, 100));
        content.Margin = Padding.Empty;
        var shell = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 202));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.Controls.Add(navigation, 0, 0);
        shell.Controls.Add(content, 1, 0);
        return shell;
    }

    private Control BuildSidebar()
    {
        var glyph = new Panel { Size = new Size(33, 33), Margin = new Padding(0, 0, 8, 0) };
        glyph.Paint += (_, e) => Theme.DrawMark(e.Graphics, glyph.ClientRectangle);
        var logo = new Label
        {
            Text = "RuneLingo", Font = brandFont, ForeColor = Theme.Foreground, AutoSize = true,
            Margin = new Padding(0, 3, 0, 0)
        };
        var brand = Row(glyph, logo);
        brand.WrapContents = false;
        brand.Margin = new Padding(0, 0, 0, 24);

        engineDot.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(engineDot.ForeColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var size = Math.Max(5, engineDot.Width * 2 / 3);
            e.Graphics.FillEllipse(brush, 1, (engineDot.Height - size) / 2, size, size);
        };
        var engineTitle = new Label { Text = "Ollama", AutoSize = true, Font = sectionFont, ForeColor = Theme.Foreground, Margin = Padding.Empty };
        var heading = Row(engineDot, engineTitle);
        heading.Margin = Padding.Empty;
        var engine = Stack(new Padding(10, 10, 10, 7), (heading, null), (engineStatus, 100));
        engine.Margin = Padding.Empty;
        engine.Height = 62;
        engine.BackColor = Theme.Panel;
        BindLanguage(() => engineStatus.AccessibleName = T("Состояние Ollama", "Ollama status"));
        engineStatus.TextChanged += (_, _) => engineStatus.AccessibleDescription = engineStatus.Text;

        var rows = new List<(Control, float?)> { (brand, null) };
        rows.AddRange(destinations.Select(destination => ((Control)destination.Button, (float?)null)));
        rows.Add((new Panel(), 100));
        rows.Add((engine, null));
        var sidebar = Stack(new Padding(14, 22, 14, 18), rows.ToArray());
        sidebar.Margin = Padding.Empty;
        sidebar.BackColor = Theme.Sidebar;
        sidebar.Paint += (_, e) =>
        {
            using var edge = new Pen(Theme.Panel);
            e.Graphics.DrawLine(edge, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };
        return sidebar;
    }

    private void ShowView(Panel target)
    {
        currentDestination = destinations.First(page => ReferenceEquals(page.Content, target));
        views.SuspendLayout();
        foreach (var page in destinations)
        {
            page.Content.Visible = ReferenceEquals(page.Content, target);
            page.Button.SetCurrent(ReferenceEquals(page.Content, target));
        }
        target.BringToFront();
        pageHeading.Text = currentDestination.Title();
        pageHint.Text = currentDestination.Hint?.Invoke() ?? "";
        pageHint.Visible = pageHint.Text.Length != 0;
        views.ResumeLayout();
    }

    private Panel BuildGamePage()
    {
        var chatFont = BindText(Action(""), "Шрифт чата…", "Chat font…");
        BindText(placeOverlay, "Разместить", "Position");
        BindText(draftShortcut, "Открывать черновик из WoW по Ctrl+Alt+T", "Open the draft from WoW with Ctrl+Alt+T");
        chatFont.Click += (_, _) => EditOverlayFont();
        overlayButton.Click += (_, _) => ToggleOverlay();
        placeOverlay.Click += (_, _) => EditOverlayPlacement();
        var relayHint = BindText(Caption(""), "С Pixel Relay выберите RuneLingo → Открыть чат в игре, чтобы разместить окно.",
            "With Pixel Relay, choose RuneLingo → Open chat in WoW to position the window.");
        return Page(
            (Section((BindText(SectionTitle(""), "Окно перевода", "Translation window"), null),
                (StatusLine(relayHint), null),
                (Row(overlayButton, placeOverlay, chatFont), null),
                (StatusLine(overlayStatus), null)), null),
            (Section((BindText(SectionTitle(""), "Черновик из игры", "Draft from WoW"), null), (draftShortcut, null)), null),
            (new Panel(), 100));
    }

    private Control BuildHistory()
    {
        BindLanguage(() => messages.AccessibleName = T("Полученные сообщения", "Captured messages"));
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background, Margin = new Padding(0, 2, 0, 8) };
        var empty = new Label
        {
            TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Muted, Dock = DockStyle.Fill
        };
        BindText(empty, "Сообщения появятся здесь после запуска захвата.", "Messages appear here after you start capture.");
        host.Controls.Add(messages);
        host.Controls.Add(empty);
        empty.BringToFront();
        messages.RowsAdded += (_, _) => UpdateEmpty();
        messages.RowsRemoved += (_, _) => UpdateEmpty();
        UpdateEmpty();
        return host;

        void UpdateEmpty()
        {
            messages.Visible = messages.RowCount > 0;
            empty.Visible = messages.RowCount == 0;
        }
    }

    private static CompanionButton MenuButton(NavigationIcon icon) => new("", icon: icon)
    {
        Dock = DockStyle.Top,
        Margin = new Padding(0, 0, 0, 5)
    };

    private Label SectionTitle(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = Theme.Foreground, Font = sectionFont, Margin = new Padding(0, 0, 0, 7)
    };

    private Label InlineCaption(string ru, string en)
    {
        var label = new Label
        {
            AutoSize = false, Height = 33, ForeColor = Theme.Muted,
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 8, 0)
        };
        BindLanguage(() =>
        {
            label.Text = T(ru, en);
            label.Width = TextRenderer.MeasureText(label.Text, SystemFonts.MessageBoxFont).Width + label.LogicalToDeviceUnits(18);
        });
        return label;
    }

    private static Control EditorSurface(TextBox editor)
    {
        var canvas = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(12, 12, 9, 12), Margin = new Padding(0, 1, 0, 9)
        };
        canvas.Controls.Add(editor);
        return canvas;
    }

    private static Control TextField(TextBox input)
    {
        input.BorderStyle = BorderStyle.None;
        input.Dock = DockStyle.Top;
        input.Margin = Padding.Empty;
        var field = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(10, 8, 10, 3),
            Height = 36, Margin = Padding.Empty
        };
        field.Controls.Add(input);
        field.Paint += (_, e) =>
        {
            using var background = new SolidBrush(field.Parent?.BackColor ?? Theme.Background);
            e.Graphics.FillRectangle(background, field.ClientRectangle);
            CompanionDrawing.Surface(e.Graphics, new Rectangle(0, 0, field.Width - 1, field.Height - 1),
                field.LogicalToDeviceUnits(7), Theme.Panel, input.Focused ? Theme.Gold : Theme.Border);
        };
        input.Enter += (_, _) => field.Invalidate();
        input.Leave += (_, _) => field.Invalidate();
        return field;
    }

    private TableLayoutPanel LocalizedField(string ru, string en, Control input) =>
        LabeledField(BindText(Caption(""), ru, en), input);

    private static TableLayoutPanel LabeledField(string text, Control input) => LabeledField(Caption(text), input);

    private static TableLayoutPanel LabeledField(Label label, Control input)
    {
        label.Margin = new Padding(0, 0, 0, 5);
        input.Dock = DockStyle.Fill;
        var result = Stack(Padding.Empty, (label, null), (input, null));
        result.AutoSize = true;
        return result;
    }

    private static Control StatusLine(Label label)
    {
        label.Anchor = AnchorStyles.Left;
        label.Margin = new Padding(0, 0, 0, 7);
        label.UseMnemonic = false;
        label.TextChanged += (_, _) => label.Visible = label.Text.Length > 0;
        label.Visible = label.Text.Length > 0;
        label.ParentChanged += (_, _) =>
        {
            if (label.Parent is not { } parent) return;
            parent.ClientSizeChanged += (_, _) => SetWidth();
            SetWidth();
            void SetWidth()
            {
                var room = parent.ClientSize.Width - parent.Padding.Horizontal - label.Margin.Horizontal;
                if (room > 40)
                    label.MaximumSize = new Size(room, 0);
            }
        };
        return label;
    }

    private static TableLayoutPanel Section(params (Control Control, float? Percent)[] rows)
    {
        var panel = Stack(new Padding(14, 12, 14, 7), rows);
        panel.BackColor = Theme.Sidebar;
        panel.Margin = new Padding(0, 0, 0, 12);
        panel.AutoSize = rows.All(row => row.Percent is null);
        panel.Paint += (_, e) =>
        {
            var bounds = panel.ClientRectangle;
            bounds.Width--;
            bounds.Height--;
            if (bounds.Width < 1 || bounds.Height < 1) return;
            using var background = new SolidBrush(panel.Parent?.BackColor ?? Theme.Background);
            e.Graphics.FillRectangle(background, panel.ClientRectangle);
            CompanionDrawing.Surface(e.Graphics, bounds, panel.LogicalToDeviceUnits(11), Theme.Sidebar, Theme.Border);
        };
        return panel;
    }

    private static TableLayoutPanel Stack(Padding padding, params (Control Control, float? Percent)[] rows)
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, RowCount = rows.Length, ColumnCount = 1, Padding = padding,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            layout.RowStyles.Add(row.Percent is float percent ? new RowStyle(SizeType.Percent, percent) : new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(row.Control, 0, index);
        }
        return layout;
    }

    private sealed record Destination(CompanionButton Button, Panel Content, Func<string> Title, Func<string>? Hint = null);
}
