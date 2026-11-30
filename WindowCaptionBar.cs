namespace MiniGameWindow
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    internal sealed class WindowCaptionBar : TableLayoutPanel
    {
        private const int CaptionHit = 2;
        private const int CaptionLeftButtonDown = 0x00A1;
        private static readonly Color CaptionBackground = SystemInformation.HighContrast
            ? SystemColors.Control : Color.FromArgb(222, 217, 210);
        private static readonly Color HoverBackground = SystemInformation.HighContrast
            ? SystemColors.ControlLight : Color.FromArgb(208, 201, 191);
        internal static readonly Color ToolbarBackground = SystemInformation.HighContrast
            ? SystemColors.Control : Color.FromArgb(235, 231, 224);
        internal static readonly Color ToolbarText = SystemInformation.HighContrast
            ? SystemColors.ControlText : Color.FromArgb(42, 37, 33);

        private readonly Form owner;
        private readonly Button backButton;
        private readonly Button switchButton;
        private readonly Button maximizeButton;
        private readonly OpacitySlider opacitySlider;
        private readonly ToolTip captionTip;

        internal WindowCaptionBar(Form owner, Action goBack, Action switchWindow,
            Action<int> setOpacity, Action<Point> openOpacityMenu, int initialOpacity)
        {
            this.owner = owner;
            Dock = DockStyle.Top;
            Height = Math.Max(24, SystemInformation.CaptionHeight);
            BackColor = CaptionBackground;
            ForeColor = ToolbarText;
            Margin = Padding.Empty;
            Padding = new Padding(4, 0, 3, 0);
            RowCount = 1;
            ColumnCount = 7;
            ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 24));
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 25));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            backButton = CreateCaptionButton("←", goBack);
            backButton.Width = 28;
            backButton.MinimumSize = new Size(28, 0);
            backButton.AccessibleName = "返回列表";
            switchButton = CreateCaptionButton(String.Empty, switchWindow);
            var dragArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };

            opacitySlider = new OpacitySlider(setOpacity)
            {
                Dock = DockStyle.Fill, Margin = new Padding(2, 0, 3, 0),
                BackColor = BackColor, ForeColor = ForeColor
            };
            captionTip = new ToolTip();
            Disposed += delegate { captionTip.Dispose(); };
            captionTip.SetToolTip(backButton, backButton.AccessibleName);
            UpdateOpacity(initialOpacity);

            var minimizeButton = CreateCaptionButton("─", delegate { owner.WindowState = FormWindowState.Minimized; });
            minimizeButton.AccessibleName = "最小化";
            maximizeButton = CreateCaptionButton("□", delegate
            {
                owner.WindowState = owner.WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal : FormWindowState.Maximized;
            });
            var closeButton = CreateCaptionButton("×", owner.Close);
            closeButton.AccessibleName = "关闭";
            if (!SystemInformation.HighContrast)
                closeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(218, 179, 175);

            Controls.Add(backButton, 0, 0);
            Controls.Add(switchButton, 1, 0);
            Controls.Add(dragArea, 2, 0);
            Controls.Add(opacitySlider, 3, 0);
            Controls.Add(minimizeButton, 4, 0);
            Controls.Add(maximizeButton, 5, 0);
            Controls.Add(closeButton, 6, 0);

            MouseDown += BeginWindowDrag;
            dragArea.MouseDown += BeginWindowDrag;
            MouseUp += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Right)
                    openOpacityMenu(Cursor.Position);
            };
            foreach (Control control in Controls)
            {
                control.MouseUp += delegate(object sender, MouseEventArgs args)
                {
                    if (args.Button == MouseButtons.Right)
                        openOpacityMenu(Cursor.Position);
                };
            }
            UpdateMaximizeButton();
        }

        internal void UpdateMode(bool showingDouyin, bool hasBack)
        {
            switchButton.Text = showingDouyin ? "抖音 \u21C4" : "游戏 \u21C4";
            switchButton.AccessibleName = showingDouyin ? "切换到游戏小窗" : "切换到抖音小窗";
            captionTip.SetToolTip(switchButton, switchButton.AccessibleName);
            backButton.Visible = hasBack;
        }

        internal void UpdateMaximizeButton()
        {
            bool maximized = owner.WindowState == FormWindowState.Maximized;
            maximizeButton.Text = maximized ? "\u2750" : "□";
            maximizeButton.AccessibleName = maximized ? "还原" : "最大化";
        }

        internal void UpdateOpacity(int percent)
        {
            opacitySlider.Value = percent;
            captionTip.SetToolTip(opacitySlider, "不透明度 " + percent + "%");
        }

        internal static Button CreateToolbarButton(string text, Color background)
        {
            var button = new Button
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Text = text, UseMnemonic = false,
                Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                BackColor = background, ForeColor = ToolbarText
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = HoverBackground;
            return button;
        }

        private static Button CreateCaptionButton(string text, Action action)
        {
            var button = CreateToolbarButton(text, CaptionBackground);
            button.Click += delegate { action(); };
            return button;
        }

        private void BeginWindowDrag(object sender, MouseEventArgs args)
        {
            if (args.Button != MouseButtons.Left || args.Clicks != 1)
                return;

            ReleaseCapture();
            var position = Cursor.Position;
            int point = unchecked((position.Y << 16) | (position.X & 0xFFFF));
            SendMessageW(owner.Handle, CaptionLeftButtonDown, new IntPtr(CaptionHit), new IntPtr(point));
        }

        private sealed class OpacitySlider : Control
        {
            private const int Minimum = 20;
            private const int Maximum = 100;
            private const int TrackInset = 7;
            private readonly Action<int> applyOpacity;
            private int value;
            private bool dragging;

            internal OpacitySlider(Action<int> applyOpacity)
            {
                this.applyOpacity = applyOpacity;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
                TabStop = true;
                Cursor = Cursors.Hand;
                AccessibleName = "不透明度";
                AccessibleRole = AccessibleRole.Slider;
            }

            internal int Value
            {
                get { return value; }
                set
                {
                    if (this.value == value)
                        return;
                    this.value = value;
                    AccessibleDescription = value + "%";
                    Invalidate();
                }
            }

            private int SliderWidth
            {
                get { return Math.Min(ClientSize.Width, Math.Max(116, Font.Height * 9)); }
            }

            private int PercentageWidth
            {
                get { return SliderWidth >= Font.Height * 3 + 30 ? Font.Height * 3 : 0; }
            }

            private int TrackEnd
            {
                get { return Math.Max(TrackInset + 1, SliderWidth - PercentageWidth - TrackInset - 1); }
            }

            protected override void OnPaint(PaintEventArgs args)
            {
                base.OnPaint(args);
                if (ClientSize.Width < 16 || ClientSize.Height < 12)
                    return;

                int centerY = ClientSize.Height / 2;
                int thumbX = TrackInset + (int)Math.Round((TrackEnd - TrackInset) *
                    (Value - Minimum) / (double)(Maximum - Minimum));
                Graphics graphics = args.Graphics;
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color trackColor = SystemInformation.HighContrast
                    ? SystemColors.ControlDarkDark : Color.FromArgb(145, 132, 120);
                Color fillColor = SystemInformation.HighContrast
                    ? SystemColors.Highlight : Color.FromArgb(85, 70, 58);
                using (var track = new Pen(trackColor, 2))
                using (var fill = new Pen(fillColor, 2))
                using (var border = new Pen(ForeColor))
                {
                    graphics.DrawLine(track, TrackInset, centerY, TrackEnd, centerY);
                    graphics.DrawLine(fill, TrackInset, centerY, thumbX, centerY);
                    graphics.FillEllipse(SystemBrushes.Window, thumbX - 5, centerY - 5, 10, 10);
                    graphics.DrawEllipse(border, thumbX - 5, centerY - 5, 10, 10);
                }

                int percentageWidth = PercentageWidth;
                if (percentageWidth > 0)
                {
                    var bounds = new Rectangle(SliderWidth - percentageWidth, 0, percentageWidth, ClientSize.Height);
                    TextRenderer.DrawText(graphics, Value + "%", Font, bounds, ForeColor,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
                }
                if (Focused)
                    ControlPaint.DrawFocusRectangle(graphics, new Rectangle(0, 1, SliderWidth, ClientSize.Height - 2));
            }

            protected override void OnMouseDown(MouseEventArgs args)
            {
                base.OnMouseDown(args);
                if (args.Button != MouseButtons.Left || args.X > TrackEnd + TrackInset)
                    return;

                Focus();
                Capture = true;
                dragging = Capture;
                SetValueFromPointer(args.X);
            }

            protected override void OnMouseMove(MouseEventArgs args)
            {
                base.OnMouseMove(args);
                if (dragging && (args.Button & MouseButtons.Left) != 0)
                    SetValueFromPointer(args.X);
            }

            protected override void OnMouseUp(MouseEventArgs args)
            {
                if (dragging && args.Button == MouseButtons.Left)
                {
                    SetValueFromPointer(args.X);
                    dragging = false;
                    Capture = false;
                }
                base.OnMouseUp(args);
            }

            protected override void OnMouseCaptureChanged(EventArgs args)
            {
                if (!Capture)
                    dragging = false;
                base.OnMouseCaptureChanged(args);
            }

            private void SetValueFromPointer(int x)
            {
                double proportion = (x - TrackInset) / (double)(TrackEnd - TrackInset);
                ApplyValue(Minimum + (int)Math.Round(proportion * (Maximum - Minimum)));
            }

            private void ApplyValue(int percent)
            {
                percent = Math.Max(Minimum, Math.Min(Maximum, percent));
                if (percent != Value)
                    applyOpacity(percent);
            }

            protected override bool IsInputKey(Keys keyData)
            {
                switch (keyData & Keys.KeyCode)
                {
                    case Keys.Left:
                    case Keys.Right:
                    case Keys.Up:
                    case Keys.Down:
                    case Keys.Home:
                    case Keys.End:
                        return true;
                    default:
                        return base.IsInputKey(keyData);
                }
            }

            protected override void OnKeyDown(KeyEventArgs args)
            {
                base.OnKeyDown(args);
                switch (args.KeyCode)
                {
                    case Keys.Left:
                    case Keys.Down:
                        ApplyValue(Value - 1);
                        break;
                    case Keys.Right:
                    case Keys.Up:
                        ApplyValue(Value + 1);
                        break;
                    case Keys.Home:
                        ApplyValue(Minimum);
                        break;
                    case Keys.End:
                        ApplyValue(Maximum);
                        break;
                    default:
                        return;
                }
                args.Handled = true;
            }

            protected override void OnGotFocus(EventArgs args)
            {
                base.OnGotFocus(args);
                Invalidate();
            }

            protected override void OnLostFocus(EventArgs args)
            {
                base.OnLostFocus(args);
                Invalidate();
            }
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
