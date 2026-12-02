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
    internal class ContextMenuRenderer : ToolStripProfessionalRenderer
    {
        private const int MENU_HORIZONTAL_PADDING = 8;
        internal ContextMenuRenderer() : base(new ProfessionalColorTable { UseSystemColors = true })
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            NativeMenuWindowStyler.ApplyRoundedMenuCorners(e.ToolStrip.Handle);
            using var brush = new SolidBrush(SystemColors.Menu);
            e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
            {
                return;
            }

            base.OnRenderImageMargin(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderMenuItemBackground(e);
                return;
            }

            if (e.Item.Selected)
            {
                var bounds = new Rectangle(
                    MENU_HORIZONTAL_PADDING,
                    2,
                    Math.Max(0, e.Item.Width - MENU_HORIZONTAL_PADDING * 2),
                    Math.Max(0, e.Item.Bounds.Height - 4)
                );

                var background = SystemColors.Menu;
                var foreground = SystemColors.MenuText;
                var fill = Color.FromArgb(
                    (background.R * 84 + foreground.R * 16) / 100,
                    (background.G * 84 + foreground.G * 16) / 100,
                    (background.B * 84 + foreground.B * 16) / 100
                );
                var radius = Math.Min(6, bounds.Height / 2);
                if (bounds.Width > 0 && radius > 0)
                {
                    using var path = new GraphicsPath();
                    var diameter = radius * 2;
                    path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
                    path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
                    path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                    path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                    path.CloseFigure();
                    using var brush = new SolidBrush(fill);
                    e.Graphics.FillPath(brush, path);
                }
            }
            else if (e.Item.Pressed)
            {
                using var brush = new SolidBrush(SystemColors.Control);
                e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var x = Math.Min(MENU_HORIZONTAL_PADDING, e.Item.Width / 2);
            var y = e.Item.Height / 2;
            using var pen = new Pen(SystemColors.ControlDark);
            e.Graphics.DrawLine(pen, x, y, e.Item.Width - x, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderItemText(e);
                return;
            }

            if (!string.IsNullOrEmpty(e.Text) && e.Item is CustomToolStripMenuItem item)
            {
                var textRectangle = e.TextRectangle;
                textRectangle.Height = item.Bounds.Height;
                TextRenderer.DrawText(
                    e.Graphics,
                    e.Text,
                    e.TextFont,
                    textRectangle,
                    !item.Enabled ? SystemColors.GrayText : SystemColors.MenuText,
                    item.Flags()
                );
            }
            else
            {
                base.OnRenderItemText(e);
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if (SystemInformation.HighContrast)
            {
                base.OnRenderArrow(e);
                return;
            }

            var arrowColor = SystemColors.MenuText;
            var originalColor = e.ArrowColor;
            e.ArrowColor = arrowColor;
            base.OnRenderArrow(e);
            e.ArrowColor = originalColor;
        }
    }
}
