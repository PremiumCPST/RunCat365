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
            if (e.Item.Selected)
            {
                var bounds = new Rectangle(
                    MENU_HORIZONTAL_PADDING,
                    1,
                    Math.Max(0, e.Item.Width - MENU_HORIZONTAL_PADDING * 2),
                    Math.Max(0, e.Item.Bounds.Height - 2)
                );

                using var brush = new SolidBrush(SystemColors.Highlight);
                e.Graphics.FillRectangle(brush, bounds);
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
            if (!string.IsNullOrEmpty(e.Text) && e.Item is CustomToolStripMenuItem item)
            {
                var textRectangle = e.TextRectangle;
                textRectangle.Height = item.Bounds.Height;
                TextRenderer.DrawText(
                    e.Graphics,
                    e.Text,
                    e.TextFont,
                    textRectangle,
                    !item.Enabled ? SystemColors.GrayText : item.Selected ? SystemColors.HighlightText : SystemColors.MenuText,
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
            var arrowColor = e.Item?.Selected == true ? SystemColors.HighlightText : SystemColors.MenuText;
            var originalColor = e.ArrowColor;
            e.ArrowColor = arrowColor;
            base.OnRenderArrow(e);
            e.ArrowColor = originalColor;
        }
    }
}
