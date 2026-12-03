namespace MiniGameWindow
{
    using System;
    using System.Drawing;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    internal static class ResizeZones
    {
        // The order is Win32 HTLEFT through HTBOTTOMRIGHT (10 through 17).
        internal static Rectangle Zone(Size size, int hit)
        {
            const int edge = 6, corner = 12;
            int w = size.Width, h = size.Height;
            switch (hit)
            {
                case 10: return new Rectangle(0, corner, edge, h - 2 * corner);
                case 11: return new Rectangle(w - edge, corner, edge, h - 2 * corner);
                case 12: return new Rectangle(corner, 0, w - 2 * corner, edge);
                case 13: return new Rectangle(0, 0, corner, corner);
                case 14: return new Rectangle(w - corner, 0, corner, corner);
                case 15: return new Rectangle(corner, h - edge, w - 2 * corner, edge);
                case 16: return new Rectangle(0, h - corner, corner, corner);
                case 17: return new Rectangle(w - corner, h - corner, corner, corner);
                default: return Rectangle.Empty;
            }
        }

        internal static int Hit(Size size, Point point)
        {
            for (int hit = 10; hit <= 17; hit++)
                if (Zone(size, hit).Contains(point)) return hit;
            return 1; // HTCLIENT
        }

        internal static Cursor Pointer(int hit)
        {
            switch (hit)
            {
                case 10: case 11: return Cursors.SizeWE;
                case 12: case 15: return Cursors.SizeNS;
                case 13: case 17: return Cursors.SizeNWSE;
                case 14: case 16: return Cursors.SizeNESW;
                default: return Cursors.Default;
            }
        }
    }

    internal sealed class ResizeDialog : Form
    {
        internal void AttachGlove(FlowLayoutPanel list = null)
        {
            ControlBox = false;
            new WindowCaptionBar.GloveWindow(this);
            new WindowCaptionBar.CornerClose(this);
            var frame = new ResizeFrame(this, null, null);
            new WindowSurface(this, frame, list: list);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x0084 || WindowState != FormWindowState.Normal) return;
            long packed = message.LParam.ToInt64();
            Point point = new Point(unchecked((short)packed) - Left, unchecked((short)(packed >> 16)) - Top);
            int hit = ResizeZones.Hit(Size, point);
            if (hit != 1) message.Result = new IntPtr(hit);
            else if (message.Result.ToInt64() >= 10 && message.Result.ToInt64() <= 17)
                message.Result = new IntPtr(18); // Extra system frame padding is HTBORDER.
        }
    }

    // Owned tools follow their window without taking focus from a game, video or text box.
    internal abstract class WindowAttachment : Form
    {
        protected readonly Form Target;
        private bool targetShown;

        protected WindowAttachment(Form target)
        {
            Target = target;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            ControlBox = false;
        }

        protected void Attach()
        {
            targetShown = Target.Visible;
            Owner = Target;
            Target.LocationChanged += TargetChanged;
            Target.SizeChanged += TargetChanged;
            Target.VisibleChanged += TargetChanged;
            Target.EnabledChanged += TargetChanged;
            Target.Shown += TargetShown;
            Target.Activated += TargetChanged;
            RefreshAttachment();
        }

        private void TargetShown(object sender, EventArgs e)
        {
            targetShown = true;
            RefreshAttachment();
        }

        private void TargetChanged(object sender, EventArgs e) { RefreshAttachment(); }

        protected virtual bool Available { get { return Target.WindowState != FormWindowState.Minimized; } }
        protected abstract void Place();

        internal void RefreshAttachment()
        {
            if (Disposing || IsDisposed || Target.Disposing || Target.IsDisposed) return;
            if (!targetShown || !Target.IsHandleCreated || !Target.Visible || !Target.Enabled || !Available)
            {
                if (Visible) Hide();
                return;
            }
            Place();
            if (!Visible) Show();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0021) { message.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            base.WndProc(ref message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Target.LocationChanged -= TargetChanged;
                Target.SizeChanged -= TargetChanged;
                Target.VisibleChanged -= TargetChanged;
                Target.EnabledChanged -= TargetChanged;
                Target.Shown -= TargetShown;
                Target.Activated -= TargetChanged;
            }
            base.Dispose(disposing);
        }
    }

    // A shaped input window reaches the WebView2 child HWNDs as well as native controls.
    internal sealed class ResizeFrame : WindowAttachment
    {
        private Size shapeSize;
        private readonly Control watchExit;
        private Rectangle excluded, closeExcluded;
        private readonly Action<Point> captionMenu;
        private Region captionGaps;
        private Rectangle dragArea;
        private Control scrollList;
        private Rectangle scrollArea;
        private bool sizing;

        internal ResizeFrame(Form target, Control watchExit, Action<Point> captionMenu) : base(target)
        {
            this.watchExit = watchExit;
            this.captionMenu = captionMenu;
            Attach();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00200000; // WS_EX_NOREDIRECTIONBITMAP: input without any desktop pixels.
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        internal void SetInputAreas(Region gaps, Rectangle drag, Control list, Rectangle scroll, Graphics graphics)
        {
            dragArea = drag;
            scrollList = list;
            scrollArea = scroll;
            if (captionGaps != null && captionGaps.Equals(gaps, graphics)) return;
            if (captionGaps != null) captionGaps.Dispose();
            captionGaps = gaps.Clone();
            shapeSize = Size.Empty;
            RefreshAttachment();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && captionGaps != null) { captionGaps.Dispose(); captionGaps = null; }
            base.Dispose(disposing);
        }

        protected override void Place()
        {
            Rectangle bounds = Target.Bounds;
            bool canSize = Target.WindowState == FormWindowState.Normal;
            Rectangle hole = Rectangle.Empty;
            if (watchExit != null && watchExit.Visible)
            {
                hole = watchExit.Bounds;
                hole.Offset(-bounds.Left, -bounds.Top);
            }
            Rectangle close = WindowCaptionBar.CloseArea(Target);
            close.Offset(-bounds.Left, -bounds.Top);
            if (bounds.Size != shapeSize || hole != excluded || close != closeExcluded || sizing != canSize)
            {
                var rim = new Region();
                rim.MakeEmpty();
                if (captionGaps != null) rim.Union(captionGaps);
                if (canSize)
                    for (int hit = 10; hit <= 17; hit++) rim.Union(ResizeZones.Zone(bounds.Size, hit));
                sizing = canSize;
                if (!hole.IsEmpty) rim.Exclude(hole);
                using (var circle = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    circle.AddEllipse(close);
                    rim.Exclude(circle);
                }
                Region = rim;
                shapeSize = bounds.Size;
                excluded = hole;
                closeExcluded = close;
            }
            if (Bounds != bounds) Bounds = bounds;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || e.Clicks != 1 || !Target.Enabled) return;
            int hit = sizing ? ResizeZones.Hit(ClientSize, e.Location) : 1;
            if (hit == 1 && dragArea.Contains(e.Location)) hit = 2; // HTCAPTION
            if (hit != 1) WindowCaptionBar.BeginFrameDrag(Target, hit);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && captionMenu != null && dragArea.Contains(e.Location))
                captionMenu(Cursor.Position);
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        private static extern IntPtr SendMessageW(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        protected override void WndProc(ref Message message)
        {
            if ((message.Msg == 0x020A || message.Msg == 0x020E) && scrollList != null &&
                scrollList.IsHandleCreated && scrollList.Visible && scrollArea.Contains(PointToClient(Cursor.Position)))
            {
                // Preserve native wheel scrolling in the transparent space between game tiles.
                message.Result = SendMessageW(scrollList.Handle, message.Msg, message.WParam, message.LParam);
                return;
            }
            if (message.Msg == 0x0084) { message.Result = new IntPtr(1); return; } // HTCLIENT in the input region
            if (message.Msg == 0x0020) // WM_SETCURSOR
            {
                Cursor.Current = sizing ? ResizeZones.Pointer(ResizeZones.Hit(ClientSize, PointToClient(Cursor.Position))) : Cursors.Default;
                message.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref message);
        }
    }
}
