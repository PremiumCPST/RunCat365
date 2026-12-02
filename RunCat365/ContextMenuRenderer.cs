// Copyright 2025 Takuto Nakamura
//
//    Licensed under the Apache License, Version 2.0 (the "License");
//    you may not use this file except in compliance with the License.
//    You may obtain a copy of the License at
//
//        http://www.apache.org/licenses/LICENSE-2.0
//
//    Unless required by applicable law or agreed to in writing, software
//    distributed under the License is distributed on an "AS IS" BASIS,
//    WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
//    See the License for the specific language governing permissions and
//    limitations under the License.

using System.Drawing.Drawing2D;

namespace RunCat365
{
    internal sealed class ContextMenuRenderer : ToolStripProfessionalRenderer
    {
        internal ContextMenuRenderer(Theme systemAppTheme)
            : base(new ProfessionalColorTable { UseSystemColors = true })
        {
            SystemAppTheme = systemAppTheme;
            RoundedEdges = true;
        }

        internal Theme SystemAppTheme { get; set; }
        private bool Dark => SystemAppTheme == Theme.Dark;
        private Color MenuBackground => Dark ? Color.FromArgb(43, 43, 43) : Color.FromArgb(250, 250, 250);
        private Color MenuBorder => Dark ? Color.FromArgb(78, 78, 78) : Color.FromArgb(226, 226, 226);
        private Color DisabledText => Dark ? Color.FromArgb(168, 168, 168) : SystemColors.GrayText;
        internal Color MenuText => SystemInformation.HighContrast ? SystemColors.MenuText
            : Dark ? Color.FromArgb(245, 245, 245) : Color.FromArgb(31, 31, 31);

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var brush = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Menu : MenuBackground);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderToolStripBorder(e);
                return;
            }

            var bounds = e.ToolStrip.ClientRectangle;
            if (bounds.Width < 1 || bounds.Height < 1) return;
            using var pen = new Pen(MenuBorder);
            e.Graphics.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            if (SystemInformation.HighContrast) base.OnRenderImageMargin(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderMenuItemBackground(e);
                return;
            }

            if (!e.Item.Selected && !e.Item.Pressed) return;

            var inset = Scale(4, e.ToolStrip);
            var verticalInset = Scale(2, e.ToolStrip);
            var bounds = Rectangle.Inflate(new Rectangle(Point.Empty, e.Item.Size), -inset, -verticalInset);
            var radius = Math.Min(Scale(4, e.ToolStrip), Math.Min(bounds.Width, bounds.Height) / 2);
            if (radius < 1) return;

            var shade = Dark ? (e.Item.Pressed ? 80 : 69) : (e.Item.Pressed ? 218 : 230);
            using var path = new GraphicsPath();
            var diameter = radius * 2;
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            using var brush = new SolidBrush(Color.FromArgb(shade, shade, shade));
            var smoothingMode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
            e.Graphics.SmoothingMode = smoothingMode;
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderSeparator(e);
                return;
            }

            var x = Math.Min(Scale(8, e.ToolStrip), e.Item.Width / 2);
            var y = e.Item.Height / 2;
            using var pen = new Pen(MenuBorder);
            e.Graphics.DrawLine(pen, x, y, e.Item.Width - x, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (!SystemInformation.HighContrast) e.TextColor = e.Item.Enabled ? MenuText : DisabledText;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (!SystemInformation.HighContrast) e.ArrowColor = e.Item?.Enabled == false ? DisabledText : MenuText;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderItemCheck(e);
                return;
            }

            var bounds = e.ImageRectangle;
            if (bounds.Width < 1 || bounds.Height < 1) return;
            var centerX = bounds.Left + bounds.Width / 2;
            var centerY = bounds.Top + bounds.Height / 2;
            using var pen = new Pen(MenuText, Scale(2, e.ToolStrip))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            var smoothingMode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Point[] check =
            [
                new(centerX - Scale(4, e.ToolStrip), centerY),
                new(centerX - Scale(1, e.ToolStrip), centerY + Scale(3, e.ToolStrip)),
                new(centerX + Scale(5, e.ToolStrip), centerY - Scale(4, e.ToolStrip))
            ];
            e.Graphics.DrawLines(pen, check);
            e.Graphics.SmoothingMode = smoothingMode;
        }

        private static int Scale(int pixels, ToolStrip? strip) => (pixels * (strip?.DeviceDpi ?? 96) + 48) / 96;
    }
}
