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
            ? SystemColors.Control : Color.FromArgb(222, 231, 228);
        private static readonly Color HoverBackground = SystemInformation.HighContrast
            ? SystemColors.ControlLight : Color.FromArgb(207, 225, 218);
        internal static readonly Color ToolbarBackground = SystemInformation.HighContrast
            ? SystemColors.Control : Color.FromArgb(239, 244, 241);
        internal static readonly Color ToolbarText = SystemInformation.HighContrast
            ? SystemColors.ControlText : Color.FromArgb(29, 50, 44);

        internal static readonly Color FieldBackground = SystemInformation.HighContrast
            ? SystemColors.Window : Color.FromArgb(250, 252, 250);
        internal static readonly Color ActionBackground = SystemInformation.HighContrast
            ? SystemColors.Highlight : Color.FromArgb(46, 87, 72);
        internal static readonly Color ActionText = SystemInformation.HighContrast
            ? SystemColors.HighlightText : Color.White;

        internal static void Accent(Button button)
        {
            button.BackColor = ActionBackground;
            button.ForeColor = ActionText;
            button.FlatAppearance.MouseOverBackColor = SystemInformation.HighContrast
                ? SystemColors.Highlight : Color.FromArgb(56, 104, 86);
            button.FlatAppearance.MouseDownBackColor = ActionBackground;
        }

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
            ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, IconDiameter(owner) + 6));
            RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            backButton = CreateCaptionButton("←", goBack);
            backButton.Width = 28;
            backButton.MinimumSize = new Size(28, 0);
            backButton.AccessibleName = "返回列表";
            switchButton = CreateCaptionButton(String.Empty, switchWindow);
            Accent(switchButton);
            var dragArea = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };

            opacitySlider = new OpacitySlider(setOpacity)
            {
                Dock = DockStyle.Fill, Margin = new Padding(2, 2, 3, 2),
                BackColor = BackColor, ForeColor = ForeColor
            };
            WindowSurface.Group(opacitySlider);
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

            Controls.Add(backButton, 0, 0);
            Controls.Add(switchButton, 1, 0);
            Controls.Add(dragArea, 2, 0);
            Controls.Add(opacitySlider, 3, 0);
            Controls.Add(minimizeButton, 4, 0);
            Controls.Add(maximizeButton, 5, 0);
            // Keep this column clear for the floating close target when the caption is visible.

            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) { BeginWindowDrag(owner, e); };
            MouseDown += drag;
            dragArea.MouseDown += drag;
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

        internal bool AdjustingOpacity { get { return opacitySlider.Capture; } }

        protected override void OnLayout(LayoutEventArgs args)
        {
            if (opacitySlider != null && ColumnStyles.Count == 7)
            {
                // Keep caption buttons usable at the single-card minimum width.
                float scale = ColumnStyles[1].Width / 64f;
                float available = ClientSize.Width - Padding.Horizontal - ColumnStyles[1].Width -
                    ColumnStyles[4].Width - ColumnStyles[5].Width - ColumnStyles[6].Width -
                    backButton.MinimumSize.Width;
                float width = Math.Max(0, Math.Min(106 * scale, available - 6 * scale));
                if (Math.Abs(ColumnStyles[3].Width - width) >= 1) ColumnStyles[3].Width = width;
            }
            base.OnLayout(args);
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
            button.Margin = new Padding(1, 2, 1, 2);
            button.Click += delegate { action(); };
            return button;
        }

        private static void BeginWindowDrag(Form owner, MouseEventArgs args)
        {
            if (args.Button != MouseButtons.Left || args.Clicks != 1)
                return;

            BeginFrameDrag(owner, CaptionHit);
        }

        internal static void BeginFrameDrag(Form owner, int hit)
        {
            if (!owner.Visible || !owner.Enabled || owner.WindowState == FormWindowState.Minimized) return;
            ReleaseCapture();
            var position = Cursor.Position;
            int point = unchecked((position.Y << 16) | (position.X & 0xFFFF));
            SendMessageW(owner.Handle, CaptionLeftButtonDown, new IntPtr(hit), new IntPtr(point));
        }

        internal static int IconDiameter(Form target) { return Math.Max(30, target.Font.Height * 2); }

        internal static Rectangle CloseArea(Form target)
        {
            int size = IconDiameter(target);
            int inset = Math.Max(3, size / 8);
            Rectangle bounds = target.RectangleToScreen(target.ClientRectangle);
            int top = target.FormBorderStyle == FormBorderStyle.None ? bounds.Top : target.Top;
            return new Rectangle(bounds.Right - size - inset, top + inset, size, size);
        }

        internal abstract class FloatingIcon : WindowAttachment
        {
            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            private struct Blend { internal byte Operation, Flags, Alpha, Format; }
            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point location, ref Size size,
                IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);
            [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
            [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
            [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
            protected FloatingIcon(Form target) : base(target)
            {
                ClientSize = new Size(IconDiameter(target), IconDiameter(target));
            }
            protected override CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x80000; return cp; } // WS_EX_LAYERED
            }
            private bool renderQueued;

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                QueueVisibleRender();
            }

            protected override void SetVisibleCore(bool value)
            {
                base.SetVisibleCore(value);
                if (!value || !Visible || !IsHandleCreated || Disposing || IsDisposed) return;
                // ShowWindow and the initial layout can replace the layered surface.
                // Publish the pixels after showing, then once after queued startup layout.
                RenderIcon();
                QueueVisibleRender();
            }

            private void QueueVisibleRender()
            {
                if (renderQueued || !IsHandleCreated || Disposing || IsDisposed) return;
                renderQueued = true;
                BeginInvoke(new Action(delegate
                {
                    renderQueued = false;
                    if (IsHandleCreated && Visible && !Disposing && !IsDisposed &&
                        Target.Visible && !Target.Disposing && !Target.IsDisposed)
                        RenderIcon();
                }));
            }
            protected abstract void DrawIcon(Graphics graphics);

            internal void RenderIcon()
            {
                if (!IsHandleCreated || IsDisposed || Disposing || Target == null || Target.IsDisposed) return;
                Size size = ClientSize;
                if (size.Width <= 0 || size.Height <= 0) return;
                byte opacity = (byte)Math.Max(1, Math.Round(Target.Opacity * 255));
                using (var image = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (var graphics = Graphics.FromImage(image))
                    {
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        // Windows passes mouse input through zero-alpha pixels. One effective alpha
                        // level keeps the empty part of both circular targets clickable.
                        using (var hit = new SolidBrush(Color.FromArgb((255 + opacity - 1) / opacity, 0, 0, 0)))
                            graphics.FillEllipse(hit, 0, 0, size.Width, size.Height);
                        DrawIcon(graphics);
                    }
                    IntPtr bitmap = image.GetHbitmap(Color.FromArgb(0));
                    IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
                    IntPtr old = SelectObject(dc, bitmap);
                    try
                    {
                        Point at = Location, origin = Point.Empty;
                        var blend = new Blend { Alpha = opacity, Format = 1 };
                        if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, dc, ref origin, 0, ref blend, 2))
                            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    }
                    finally { SelectObject(dc, old); DeleteDC(dc); DeleteObject(bitmap); }
                }
            }
        }

        internal sealed class CornerClose : FloatingIcon
        {
            private bool pressed;
            internal CornerClose(Form target) : base(target)
            {
                Text = AccessibleName = "关闭窗口";
                AccessibleRole = AccessibleRole.PushButton;
                Cursor = Cursors.Hand;
                Attach();
            }
            protected override void Place() { Location = CloseArea(Target).Location; }
            protected override void DrawIcon(Graphics graphics)
            {
                float center = ClientSize.Width / 2f, arm = ClientSize.Width * 0.15f;
                using (var outline = new Pen(Color.FromArgb(230, 255, 255, 255), ClientSize.Width * 0.13f))
                using (var ink = new Pen(pressed ? Color.Firebrick : ToolbarText, ClientSize.Width * 0.065f))
                {
                    foreach (Pen pen in new[] { outline, ink })
                    {
                        pen.StartCap = pen.EndCap = LineCap.Round;
                        graphics.DrawLine(pen, center - arm, center - arm, center + arm, center + arm);
                        graphics.DrawLine(pen, center + arm, center - arm, center - arm, center + arm);
                    }
                }
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) { pressed = Capture = true; RenderIcon(); }
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                bool click = pressed && e.Button == MouseButtons.Left;
                base.OnMouseUp(e);
                if (!click) return;
                pressed = Capture = false;
                RenderIcon();
                float r = ClientSize.Width / 2f, dx = e.X - r, dy = e.Y - r;
                if (dx * dx + dy * dy < r * r && Visible && Target.Enabled) Target.Close();
            }
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture && pressed) { pressed = false; RenderIcon(); }
            }
        }

        internal sealed class GloveWindow : FloatingIcon
        {
            private readonly Action moveFinished;
            private readonly int handSize, gap;
            private readonly Timer poll;
            private Point? press;
            private int distanceFromRight, distanceFromTop;
            private bool moved;
            private Point gripOffset;

            internal GloveWindow(Form target, Action moveFinished = null) : base(target)
            {
                this.moveFinished = moveFinished;
                Text = AccessibleName = "拖动窗口";
                Cursor = Cursors.Default;
                handSize = ClientSize.Width;
                gap = Math.Max(3, handSize / 9);
                poll = new Timer { Interval = 16 };
                poll.Tick += delegate { FollowPointer(); };
                Attach();
            }

            protected override void Place()
            {
                Rectangle b = Target.Bounds;
                if (press.HasValue)
                {
                    Location = new Point(b.Right + gripOffset.X, b.Top + gripOffset.Y);
                    return;
                }
                Rectangle area = Screen.FromRectangle(b).WorkingArea;
                int top = Math.Max(area.Top, Math.Min(area.Bottom - handSize, b.Top + gap));
                int right = Math.Max(area.Left, Math.Min(area.Right - handSize, b.Right - handSize - gap));
                Rectangle[] slots = {
                    new Rectangle(b.Right + gap, top, handSize, handSize),
                    new Rectangle(right, b.Top - handSize - gap, handSize, handSize),
                    new Rectangle(b.Left - handSize - gap, top, handSize, handSize),
                    new Rectangle(right, b.Bottom + gap, handSize, handSize)
                };
                foreach (Rectangle slot in slots)
                {
                    if (!Screen.FromRectangle(slot).WorkingArea.Contains(slot)) continue;
                    Location = slot.Location;
                    return;
                }
                Location = new Point(right, Math.Max(area.Top, Math.Min(area.Bottom - Height,
                    CloseArea(Target).Bottom + gap)));
            }

            private GraphicsPath HandPath()
            {
                var shape = new GraphicsPath();
                // White glove, with the cuff included in both silhouettes.
                Point[] outline = press.HasValue ? new[] {
                    new Point(8,25), new Point(5,23), new Point(3,21), new Point(3,17),
                    new Point(2,13), new Point(4,11), new Point(7,12),
                    new Point(6,8), new Point(9,6), new Point(12,8),
                    new Point(13,4), new Point(17,4), new Point(19,7),
                    new Point(21,4), new Point(25,6), new Point(25,9),
                    new Point(28,8), new Point(30,10), new Point(29,14),
                    new Point(30,19), new Point(27,23), new Point(24,25)
                } : new[] {
                    new Point(9,25), new Point(6,23), new Point(4,19), new Point(2,16),
                    new Point(0,13), new Point(3,11), new Point(5,13),
                    new Point(6,14), new Point(8,16), new Point(9,16),
                    new Point(8,12), new Point(5,6), new Point(6,5),
                    new Point(8,1), new Point(11,6), new Point(13,11),
                    new Point(12,7), new Point(11,2), new Point(14,2),
                    new Point(17,1), new Point(17,7), new Point(18,11),
                    new Point(19,7), new Point(19,2), new Point(22,3),
                    new Point(25,4), new Point(22,8), new Point(22,13),
                    new Point(24,10), new Point(25,6), new Point(28,7),
                    new Point(31,9), new Point(26,15), new Point(26,18),
                    new Point(26,22), new Point(25,24), new Point(23,25)
                };
                shape.AddBeziers(outline);
                shape.AddLine(outline[outline.Length - 1], new Point(25,29));
                shape.AddBezier(25,29, 24,31, 9,31, 8,29);
                shape.CloseFigure();
                return shape;
            }

            protected override void DrawIcon(Graphics graphics)
            {
                float glyph = ClientSize.Width * 0.67f;
                float inset = (ClientSize.Width - glyph) / 2f;
                graphics.TranslateTransform(inset, inset);
                graphics.ScaleTransform(glyph / 32f, glyph / 32f);
                using (var outline = HandPath())
                using (var pen = new Pen(ToolbarText, 1.8f))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    using (var fill = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window :
                        press.HasValue ? Color.FromArgb(225, 205, 179) : Color.FromArgb(255, 251, 241)))
                        graphics.FillPath(fill, outline);
                    graphics.DrawPath(pen, outline);
                    graphics.DrawBezier(pen, 9,25, 13,27, 20,27, 24,25);
                    if (press.HasValue)
                    {
                        graphics.DrawBezier(pen, 5,13, 8,11, 16,14, 17,17);
                        graphics.DrawBezier(pen, 17,17, 16,20, 12,19, 10,17);
                    }
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left || e.Clicks != 1 || press.HasValue) return;
                Point pointer = Cursor.Position;
                Capture = true;
                distanceFromRight = Target.Right - pointer.X;
                distanceFromTop = pointer.Y - Target.Top;
                gripOffset = new Point(Left - Target.Right, Top - Target.Top);
                press = pointer;
                RenderIcon();
                moved = false;
                poll.Start();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                FollowPointer();
            }

            private void FollowPointer()
            {
                if (!press.HasValue) return;
                if ((Control.MouseButtons & MouseButtons.Left) == 0 || !Visible || !Target.Visible ||
                    Target.WindowState == FormWindowState.Minimized)
                {
                    EndDrag();
                    return;
                }

                Point pointer = Cursor.Position;
                if (!moved && pointer == press.Value) return;
                if (Target.WindowState == FormWindowState.Maximized)
                {
                    Size slop = SystemInformation.DragSize;
                    Rectangle deadZone = new Rectangle(press.Value.X - slop.Width / 2,
                        press.Value.Y - slop.Height / 2, slop.Width, slop.Height);
                    if (deadZone.Contains(pointer)) return;
                    Point grab = new Point(-distanceFromRight - gripOffset.X, distanceFromTop - gripOffset.Y);
                    Target.WindowState = FormWindowState.Normal;
                    distanceFromRight = Math.Min(Target.Width, Math.Max(1, distanceFromRight));
                    distanceFromTop = Math.Min(Target.Height - 1, Math.Max(0, distanceFromTop));
                    gripOffset = new Point(-grab.X - distanceFromRight, distanceFromTop - grab.Y);
                }

                Point location = new Point(pointer.X + distanceFromRight - Target.Width, pointer.Y - distanceFromTop);
                if (Target.Location == location) return;
                moved = true;
                // Moving this form directly keeps the grip out of the shell's title-bar shake gesture.
                Target.Location = location;
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) EndDrag();
                base.OnMouseUp(e);
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (!Capture) EndDrag();
            }

            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                if (!Visible) EndDrag();
            }

            private void EndDrag()
            {
                if (!press.HasValue) return;
                press = null;
                poll.Stop();
                if (!Disposing && !IsDisposed) { RenderIcon(); Place(); }
                if (Capture) Capture = false;
                if (moved && moveFinished != null && !Target.Disposing && !Target.IsDisposed)
                    moveFinished();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    EndDrag();
                    if (poll != null) poll.Dispose();
                }
                base.Dispose(disposing);
            }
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
                    ? SystemColors.ControlDarkDark : Color.FromArgb(157, 177, 168);
                Color fillColor = SystemInformation.HighContrast
                    ? SystemColors.Highlight : Color.FromArgb(43, 103, 83);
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
