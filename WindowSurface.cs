namespace MiniGameWindow
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Windows.Forms;

    // Clip the native window to visible content. Pixel colours inside games and videos are irrelevant.
    internal sealed class WindowSurface
    {
        private readonly Form window;
        private readonly ResizeFrame input;
        private readonly Control toolbar;
        private readonly Control caption;
        private readonly Func<bool> watchOnly;
        private readonly FlowLayoutPanel list;
        private bool queued;
        private static readonly object groupedSurface = new object();

        // Only the marked control's own footprint is painted. Gaps between groups stay clear.
        internal static void Group(Control control)
        {
            control.Tag = groupedSurface;
        }

        private static void AddGroup(Rectangle bounds, Rectangle clip, Region result)
        {
            int diameter = Math.Min(12, Math.Min(bounds.Width, bounds.Height));
            if (diameter < 2)
            {
                result.Union(Rectangle.Intersect(bounds, clip));
                return;
            }
            using (var shape = new GraphicsPath())
            {
                shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
                shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
                shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                shape.CloseFigure();
                using (var part = new Region(shape))
                {
                    part.Intersect(clip);
                    result.Union(part);
                }
            }
        }

        internal WindowSurface(Form window, ResizeFrame input, Control toolbar = null,
            Control caption = null, Func<bool> watchOnly = null, FlowLayoutPanel list = null)
        {
            this.window = window;
            this.input = input;
            this.toolbar = toolbar;
            this.caption = caption;
            this.watchOnly = watchOnly;
            this.list = list;
            if (list != null) list.MouseWheel += ListWheel;
            Observe(window, true);
            window.Shown += Changed;
            window.HandleCreated += Changed;
            window.HandleDestroyed += delegate { queued = false; };
            window.Disposed += delegate
            {
                if (list != null) list.MouseWheel -= ListWheel;
                Observe(window, false);
            };
            Schedule();
        }

        private static bool IsLayout(Control c)
        {
            return c is Form || c is Panel || c is DouyinView;
        }

        private void Observe(Control c, bool add)
        {
            if (add)
            {
                c.VisibleChanged += Changed;
                c.SizeChanged += Changed;
                if (c != window) c.LocationChanged += Changed;
                if (c is Label) { c.TextChanged += Changed; c.FontChanged += Changed; }
            }
            else
            {
                c.VisibleChanged -= Changed;
                c.SizeChanged -= Changed;
                if (c != window) c.LocationChanged -= Changed;
                if (c is Label) { c.TextChanged -= Changed; c.FontChanged -= Changed; }
            }
            if (!IsLayout(c)) return;
            var scroller = c as ScrollableControl;
            if (add)
            {
                c.Layout += LayoutChanged;
                c.ControlAdded += Added;
                c.ControlRemoved += Removed;
                if (scroller != null) scroller.Scroll += Scrolled;
            }
            else
            {
                c.Layout -= LayoutChanged;
                c.ControlAdded -= Added;
                c.ControlRemoved -= Removed;
                if (scroller != null) scroller.Scroll -= Scrolled;
            }
            foreach (Control child in c.Controls) Observe(child, add);
        }

        private void Added(object sender, ControlEventArgs e) { Observe(e.Control, true); Schedule(); }
        private void Removed(object sender, ControlEventArgs e) { Observe(e.Control, false); Schedule(); }
        private void Changed(object sender, EventArgs e) { Schedule(); }
        private void LayoutChanged(object sender, LayoutEventArgs e) { Schedule(); }
        private void Scrolled(object sender, ScrollEventArgs e) { Schedule(); }
        private void ListWheel(object sender, MouseEventArgs e) { Schedule(); }

        internal void Schedule()
        {
            if (queued || !window.IsHandleCreated || !window.Visible || window.Disposing || window.IsDisposed) return;
            queued = true;
            window.BeginInvoke((MethodInvoker)delegate
            {
                try
                {
                    if (window.Visible && window.IsHandleCreated && !window.Disposing && !window.IsDisposed &&
                        window.WindowState != FormWindowState.Minimized) Apply();
                }
                finally { queued = false; }
            });
        }

        private static Rectangle LabelBounds(Label label, Rectangle bounds)
        {
            if (String.IsNullOrEmpty(label.Text)) return Rectangle.Empty;
            Size preferred = label.GetPreferredSize(new Size(Math.Max(1, bounds.Width), 0));
            int w = Math.Min(bounds.Width, preferred.Width + 4);
            int h = Math.Min(bounds.Height, preferred.Height + 2);
            ContentAlignment align = label.TextAlign;
            const ContentAlignment center = ContentAlignment.TopCenter | ContentAlignment.MiddleCenter | ContentAlignment.BottomCenter;
            const ContentAlignment right = ContentAlignment.TopRight | ContentAlignment.MiddleRight | ContentAlignment.BottomRight;
            const ContentAlignment middle = ContentAlignment.MiddleLeft | ContentAlignment.MiddleCenter | ContentAlignment.MiddleRight;
            const ContentAlignment bottom = ContentAlignment.BottomLeft | ContentAlignment.BottomCenter | ContentAlignment.BottomRight;
            int x = (align & right) != 0 ? bounds.Right - w : bounds.Left + ((align & center) != 0 ? (bounds.Width - w) / 2 : 0);
            int y = (align & bottom) != 0 ? bounds.Bottom - h : bounds.Top + ((align & middle) != 0 ? (bounds.Height - h) / 2 : 0);
            return new Rectangle(x, y, w, h);
        }

        private static void Collect(Control c, Point origin, Rectangle clip, Region result)
        {
            if (!c.Visible) return;
            Rectangle bounds = c.Bounds;
            bounds.Offset(origin);
            Rectangle visible = Rectangle.Intersect(bounds, clip);
            if (visible.Width <= 0 || visible.Height <= 0) return;
            if (c is Button || Object.ReferenceEquals(c.Tag, groupedSurface))
            {
                AddGroup(bounds, visible, result);
                return;
            }
            if (!IsLayout(c))
            {
                var label = c as Label;
                if (label != null) visible.Intersect(LabelBounds(label, bounds));
                if (visible.Width > 0 && visible.Height > 0) result.Union(visible);
                return;
            }

            var client = new Rectangle(bounds.Location, c.ClientSize);
            var scroll = c as ScrollableControl;
            if (scroll != null && scroll.VerticalScroll.Visible)
                result.Union(Rectangle.Intersect(visible, Rectangle.FromLTRB(client.Right, bounds.Top, bounds.Right, client.Bottom)));
            if (scroll != null && scroll.HorizontalScroll.Visible)
                result.Union(Rectangle.Intersect(visible, Rectangle.FromLTRB(bounds.Left, client.Bottom, client.Right, bounds.Bottom)));
            visible.Intersect(client);
            foreach (Control child in c.Controls) Collect(child, bounds.Location, visible, result);
        }

        private void Apply()
        {
            Point client = window.PointToScreen(Point.Empty);
            client.Offset(-window.Left, -window.Top);
            Rectangle viewport = new Rectangle(client, window.ClientSize);
            Rectangle drag, hover;
            using (var surface = new Region())
            {
                surface.MakeEmpty();
                foreach (Control child in window.Controls)
                    if (child != toolbar) Collect(child, client, viewport, surface);

                if (toolbar == null)
                {
                    drag = hover = new Rectangle(0, 0, window.Width, Math.Max(0, client.Y));
                    // Keep the native title and floating close icon on a continuous band.
                    AddGroup(drag, drag, surface);
                }
                else
                {
                    Rectangle bar = toolbar.Bounds;
                    bar.Offset(client);
                    drag = Rectangle.Empty;
                    hover = Rectangle.Empty;
                    if (!watchOnly())
                    {
                        hover = new Rectangle(bar.Left, bar.Top, bar.Width, caption.Height);
                        if (toolbar.Visible)
                        {
                            surface.Exclude(bar); // Floating tools can cover an active WebView.
                            Collect(toolbar, client, viewport, surface);
                            drag = caption.Bounds;
                            drag.Offset(bar.Location);
                            hover = bar;
                        }
                    }
                    if (window.WindowState == FormWindowState.Normal && viewport.Width >= 10 && viewport.Height >= 10)
                    {
                        using (var outline = new GraphicsPath())
                        {
                            const int d = 10;
                            outline.AddArc(viewport.Left, viewport.Top, d, d, 180, 90);
                            outline.AddArc(viewport.Right - d, viewport.Top, d, d, 270, 90);
                            outline.AddArc(viewport.Right - d, viewport.Bottom - d, d, d, 0, 90);
                            outline.AddArc(viewport.Left, viewport.Bottom - d, d, d, 90, 90);
                            outline.CloseFigure();
                            surface.Intersect(outline);
                        }
                    }
                }
                using (var graphics = window.CreateGraphics())
                using (var gaps = new Region(hover))
                {
                    Rectangle scrollArea = Rectangle.Empty;
                    if (list != null && list.Visible && (list.VerticalScroll.Visible || list.HorizontalScroll.Visible))
                    {
                        scrollArea = list.RectangleToScreen(list.ClientRectangle);
                        scrollArea.Offset(-window.Left, -window.Top);
                        scrollArea.Intersect(viewport);
                        if (toolbar != null && toolbar.Visible)
                            scrollArea.Intersect(Rectangle.FromLTRB(viewport.Left, hover.Bottom, viewport.Right, viewport.Bottom));
                        gaps.Union(scrollArea);
                    }
                    gaps.Exclude(surface);
                    if (window.Region == null || !window.Region.Equals(surface, graphics))
                        window.Region = surface.Clone();
                    input.SetInputAreas(gaps, drag, list, scrollArea, graphics);
                }
            }
        }
    }
}
