namespace CSiNET8PluginExample1;

/// <summary>
/// Unified modern desktop engineering UI theme for EtabsHelper.
/// Applies consistent navy/slate colors, crisp DataGridView styling, modern cards,
/// and dark-navy header banners across all plugin and standalone studio forms.
/// </summary>
public static class UiTheme
{
    public static readonly Color NavyDark = Color.FromArgb(15, 39, 68);
    public static readonly Color PrimaryBlue = Color.FromArgb(24, 92, 158);
    public static readonly Color PrimaryBlueHover = Color.FromArgb(18, 72, 126);
    public static readonly Color TealAction = Color.FromArgb(20, 114, 92);
    public static readonly Color PurpleAccent = Color.FromArgb(106, 56, 134);
    public static readonly Color AmberAccent = Color.FromArgb(176, 92, 16);
    public static readonly Color Surface = Color.FromArgb(244, 247, 251);
    public static readonly Color CardBg = Color.White;
    public static readonly Color CardHover = Color.FromArgb(238, 245, 253);
    public static readonly Color Border = Color.FromArgb(212, 222, 234);
    public static readonly Color Ink = Color.FromArgb(24, 43, 64);
    public static readonly Color Muted = Color.FromArgb(90, 108, 128);
    public static readonly Color RowAlt = Color.FromArgb(247, 250, 253);
    public static readonly Color RowSelBg = Color.FromArgb(217, 234, 249);
    public static readonly Color PassBg = Color.FromArgb(226, 246, 235);
    public static readonly Color PassFg = Color.FromArgb(18, 104, 58);
    public static readonly Color WarnBg = Color.FromArgb(255, 245, 218);
    public static readonly Color WarnFg = Color.FromArgb(138, 84, 0);
    public static readonly Color FailBg = Color.FromArgb(253, 229, 229);
    public static readonly Color FailFg = Color.FromArgb(164, 29, 36);

    public static void Apply(Form form)
    {
        form.BackColor = Surface;
        form.ForeColor = Ink;
        form.Font = new Font("Segoe UI", 9.0f);
        StyleTree(form);
        Polish(form);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Polished = new();

    /// <summary>
    /// Repairs what WinForms does to plain text and coloured buttons, once for each control: a single "&amp;" stays visible, a disabled coloured
    /// button stays readable, and a fixed-height note at the top or bottom grows until its text fits.
    /// </summary>
    internal static void Polish(Control root)
    {
        foreach (Control c in root.Controls)
        {
            if (!Polished.TryGetValue(c, out _))
            {
                Polished.Add(c, Polished);
                bool plain = c.Text.Contains("& ", StringComparison.Ordinal) && !c.Text.Contains("&&", StringComparison.Ordinal);
                switch (c)
                {
                    case Label label:
                        if (!label.Text.Contains("&&", StringComparison.Ordinal)) label.UseMnemonic = false;
                        if (!label.AutoSize && !label.AutoEllipsis && label.Dock is DockStyle.Top or DockStyle.Bottom) GrowToFit(label);
                        break;
                    case ButtonBase button:
                        if (plain) button.UseMnemonic = false;
                        if (button is Button push) ReadableWhenDisabled(push);
                        break;
                    case GroupBox when plain: c.Text = c.Text.Replace("& ", "&& ", StringComparison.Ordinal); break;
                }
            }
            if (c.HasChildren) Polish(c);
        }
    }

    // Windows draws the text of a disabled flat button in a dark shade of its own colour, which cannot be read on navy, green or red.
    private static void ReadableWhenDisabled(Button b)
    {
        Color on = b.BackColor, edge = b.FlatAppearance.BorderColor, off = Color.FromArgb(222, 229, 238);
        void Paint()
        {
            if (b.Enabled) { if (b.BackColor == off) { b.BackColor = on; b.FlatAppearance.BorderColor = edge; } }
            else if (b.FlatStyle == FlatStyle.Flat && b.BackColor.GetBrightness() < .6f) { on = b.BackColor; edge = b.FlatAppearance.BorderColor; b.BackColor = off; b.FlatAppearance.BorderColor = Border; }
        }
        // Some windows colour the button after the theme, so its colour is watched as well.
        b.EnabledChanged += (_, _) => Paint(); b.BackColorChanged += (_, _) => Paint(); Paint();
    }

    private static void GrowToFit(Label label)
    {
        int least = label.Height; bool busy = false;
        void Fit()
        {
            if (busy || label.IsDisposed || label.ClientSize.Width < 60 || label.AutoSize) return;
            var room = new Size(label.ClientSize.Width - label.Padding.Horizontal - 8, int.MaxValue);
            int need = label.Text.Length == 0 ? least : TextRenderer.MeasureText(label.Text, label.Font, room, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + label.Padding.Vertical + 4;
            int height = Math.Clamp(need, least, Math.Max(least, 150)); if (height == label.Height) return;
            busy = true; label.Height = height; busy = false;
        }
        label.SizeChanged += (_, _) => Fit(); label.TextChanged += (_, _) => Fit(); label.FontChanged += (_, _) => Fit(); Fit();
    }

    public static void StyleTree(Control root)
    {
        foreach (Control c in root.Controls)
        {
            switch (c)
            {
                case DataGridView dgv:
                    StyleGrid(dgv);
                    break;
                case TabControl tc:
                    tc.Padding = new Point(14, 6);
                    foreach (TabPage tp in tc.TabPages)
                    {
                        if (tp.BackColor == SystemColors.Control || tp.BackColor == Color.Transparent)
                            tp.BackColor = Surface;
                    }
                    break;
                case GroupBox gb:
                    gb.ForeColor = NavyDark;
                    gb.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
                    foreach (Control child in gb.Controls)
                        if (child is not GroupBox && child.Font.Style == FontStyle.Bold && child.Font.Size == 9.0f)
                            child.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
                    break;
                case PropertyGrid pg:
                    pg.BackColor = Surface;
                    pg.ViewBackColor = Color.White;
                    pg.LineColor = Border;
                    pg.CategoryForeColor = NavyDark;
                    pg.HelpBackColor = Surface;
                    break;
                case SplitContainer sc:
                    sc.BackColor = Border;
                    sc.SplitterWidth = 5;
                    sc.Panel1.BackColor = Surface;
                    sc.Panel2.BackColor = Surface;
                    break;
                case Button btn when btn.FlatStyle == FlatStyle.Standard:
                    StyleSecondaryButton(btn);
                    break;
            }
            if (c.HasChildren) StyleTree(c);
        }
    }

    public static void StyleGrid(DataGridView g)
    {
        g.BackgroundColor = Color.White;
        g.BorderStyle = BorderStyle.FixedSingle;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.GridColor = Color.FromArgb(228, 234, 242);
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = 32;
        g.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = NavyDark,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Padding = new Padding(6, 4, 6, 4),
            Alignment = DataGridViewContentAlignment.MiddleLeft
        };
        g.DefaultCellStyle.BackColor = Color.White;
        g.DefaultCellStyle.ForeColor = Ink;
        g.DefaultCellStyle.SelectionBackColor = RowSelBg;
        g.DefaultCellStyle.SelectionForeColor = NavyDark;
        g.DefaultCellStyle.Font = new Font("Segoe UI", 8.8f);
        g.DefaultCellStyle.Padding = new Padding(5, 2, 5, 2);
        g.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = RowAlt,
            ForeColor = Ink,
            SelectionBackColor = RowSelBg,
            SelectionForeColor = NavyDark
        };
        g.RowTemplate.Height = 26;
    }

    public static void StyleSecondaryButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.BackColor = Color.White;
        btn.ForeColor = Ink;
        btn.FlatAppearance.BorderColor = Border;
        btn.FlatAppearance.MouseOverBackColor = CardHover;
        btn.Cursor = Cursors.Hand;
    }

    public static void StylePrimaryButton(Button btn, Color? bg = null)
    {
        Color back = bg ?? PrimaryBlue;
        btn.FlatStyle = FlatStyle.Flat;
        btn.BackColor = back;
        btn.ForeColor = Color.White;
        btn.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        btn.FlatAppearance.BorderColor = back;
        btn.FlatAppearance.MouseOverBackColor = ControlPaint.Dark(back, 0.08f);
        btn.Cursor = Cursors.Hand;
    }

    public static Button MakePrimaryButton(string text, Color? bg = null)
    {
        Color back = bg ?? PrimaryBlue;
        var b = new Button
        {
            Text = text, AutoSize = true, UseMnemonic = false, FlatStyle = FlatStyle.Flat,
            BackColor = back, ForeColor = Color.White, Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
            Padding = new Padding(10, 4, 10, 4), Margin = new Padding(4, 2, 4, 2)
        };
        b.FlatAppearance.BorderColor = back;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Dark(back, 0.08f);
        return b;
    }

    public static Panel CreateHeaderBanner(string title, string subtitle, out Label statusPill, params Button[] quickActions)
    {
        var banner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 62,
            BackColor = NavyDark,
            Padding = new Padding(14, 8, 14, 8)
        };

        var left = new Panel { Dock = DockStyle.Fill, BackColor = NavyDark };
        var lblTitle = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = Color.White,
            Dock = DockStyle.Top,
            AutoEllipsis = true,
            Height = 26
        };
        var lblSub = new Label
        {
            Text = subtitle,
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Color.FromArgb(190, 210, 232),
            Dock = DockStyle.Fill
        };
        left.Controls.Add(lblSub);
        left.Controls.Add(lblTitle);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = NavyDark,
            Padding = new Padding(0, 8, 0, 0)
        };

        statusPill = new Label
        {
            Text = "Offline Studio Mode",
            AutoSize = true,
            BackColor = Color.FromArgb(46, 74, 108),
            ForeColor = Color.FromArgb(230, 240, 250),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(10, 5, 10, 5),
            Margin = new Padding(8, 2, 0, 0)
        };
        right.Controls.Add(statusPill);

        foreach (var btn in quickActions)
        {
            btn.FlatStyle = FlatStyle.Flat;
            btn.BackColor = Color.FromArgb(28, 68, 114);
            btn.ForeColor = Color.White;
            btn.FlatAppearance.BorderColor = Color.FromArgb(72, 116, 166);
            btn.FlatAppearance.MouseOverBackColor = PrimaryBlue;
            btn.Cursor = Cursors.Hand;
            btn.Font = new Font("Segoe UI", 8.4f, FontStyle.Bold);
            btn.AutoSize = true;
            btn.Padding = new Padding(8, 3, 8, 3);
            btn.Margin = new Padding(4, 1, 4, 0);
            right.Controls.Add(btn);
        }

        banner.Controls.Add(left);
        banner.Controls.Add(right);
        return banner;
    }

    public static Panel MakeToolCard(string name, string category, string scope, Color accent, Action onClick)
    {
        var card = new Panel
        {
            Size = new Size(274, 134),
            BackColor = CardBg,
            Margin = new Padding(7),
            Cursor = Cursors.Hand,
            Tag = category + " " + name + " " + scope
        };

        var stripe = new Panel { Dock = DockStyle.Left, Width = 5, BackColor = accent };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 8), BackColor = CardBg };

        var catLbl = new Label
        {
            Text = category.ToUpperInvariant(),
            Dock = DockStyle.Top,
            Height = 16,
            Font = new Font("Segoe UI", 7.3f, FontStyle.Bold),
            ForeColor = accent
        };
        var titleLbl = new Label
        {
            Text = name,
            Dock = DockStyle.Top,
            Height = 22,
            Font = new Font("Segoe UI", 9.6f, FontStyle.Bold),
            ForeColor = NavyDark,
            AutoEllipsis = true
        };
        var descLbl = new Label
        {
            Text = scope,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = Muted,
            AutoEllipsis = true
        };

        body.Controls.Add(descLbl);
        body.Controls.Add(titleLbl);
        body.Controls.Add(catLbl);
        card.Controls.Add(body);
        card.Controls.Add(stripe);

        // Crisp 1px card outline
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Border, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        void SetHover(bool over)
        {
            Color bg = over ? CardHover : CardBg;
            card.BackColor = bg;
            body.BackColor = bg;
            catLbl.BackColor = bg;
            titleLbl.BackColor = bg;
            descLbl.BackColor = bg;
        }

        void Wire(Control ctrl)
        {
            ctrl.Click += (_, _) => onClick();
            ctrl.MouseEnter += (_, _) => SetHover(true);
            ctrl.MouseLeave += (_, _) =>
            {
                if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position)))
                    SetHover(false);
            };
        }
        Wire(card); Wire(body); Wire(stripe); Wire(catLbl); Wire(titleLbl); Wire(descLbl);
        return card;
    }
}
