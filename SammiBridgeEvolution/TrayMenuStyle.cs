using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace SammiBridgeEvolution
{
    // Draws the tray menu like a Windows 11 menu: system theme, rounded corners and text sized for the current monitor
    public class TrayMenuStyle : ToolStripProfessionalRenderer
    {
        private static bool Dark => Application.IsDarkModeEnabled;
        private static Color Back => Dark ? Color.FromArgb(44, 44, 44) : Color.FromArgb(249, 249, 249);
        private static Color Hover => Dark ? Color.FromArgb(61, 61, 61) : Color.FromArgb(234, 234, 234);
        private static Color Line => Dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(215, 215, 215);
        private static Color TextColor(bool enabled) => enabled
            ? (Dark ? Color.White : Color.FromArgb(26, 26, 26))
            : (Dark ? Color.FromArgb(160, 160, 160) : Color.FromArgb(110, 110, 110));

        public static void Apply(ToolStripDropDown menu)
        {
            menu.Renderer = new TrayMenuStyle();
            menu.HandleCreated += (s, e) => RoundCorners(menu);
            if (menu.IsHandleCreated) RoundCorners(menu);
        }

        // Call from Opening. WinForms rescales the font by itself when the menu reaches a monitor with
        // another scale, so the font is set for the scale the menu has now.
        public static void SetSize(ToolStripDropDown menu, Point location)
        {
            GetDpiForMonitor(MonitorFromPoint(location, 2), 0, out uint dpi, out _);
            menu.Font = new Font("Segoe UI", 14f * menu.DeviceDpi / 96, GraphicsUnit.Pixel);
            SetPadding(menu, (int)(5 * dpi / 96));
        }

        // Above and to the left of the pointer, inside the screen
        public static void PlaceAt(ToolStripDropDown menu, Point location)
        {
            Rectangle screen = Screen.FromPoint(location).Bounds;
            int x = Math.Max(screen.Left, location.X - menu.Width);
            int y = location.Y - menu.Height >= screen.Top ? location.Y - menu.Height : Math.Min(location.Y, screen.Bottom - menu.Height);
            SetWindowPos(menu.Handle, new IntPtr(-1), x, y, 0, 0, 0x0001 | 0x0010); // TOPMOST (lost after the first opening), NOSIZE | NOACTIVATE
        }

        private static void SetPadding(ToolStripDropDown menu, int vertical)
        {
            foreach (ToolStripItem item in menu.Items)
            {
                if (item is not ToolStripMenuItem menuItem) continue;
                menuItem.Padding = new Padding(0, vertical, 0, vertical);
                if (menuItem.HasDropDownItems) SetPadding(menuItem.DropDown, vertical);
            }
        }

        private static void RoundCorners(ToolStripDropDown menu)
        {
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(menu.Handle, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE; ignored on Windows 10
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Back);
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            int gap = e.Item.Height / 10, radius = e.Item.Height / 3;
            var box = new Rectangle(gap + 1, 1, e.Item.Width - 2 * gap - 2, e.Item.Height - 3);
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(box, new Size(radius, radius));
            using var brush = new SolidBrush(Hover);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // Not the base method: it ignores TextColor on disabled items
            var area = new Rectangle(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, area, TextColor(e.Item.Enabled), e.TextFormat | TextFormatFlags.VerticalCenter);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle r = e.ImageRectangle;
            using var pen = new Pen(TextColor(true), Math.Max(1.5f, r.Height / 11f));
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(pen, new[]
            {
                new PointF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.52f),
                new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.74f),
                new PointF(r.Left + r.Width * 0.82f, r.Top + r.Height * 0.28f)
            });
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = TextColor(e.Item?.Enabled ?? true);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawLine(pen, 0, e.Item.Height / 2, e.Item.Width, e.Item.Height / 2);
        }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
