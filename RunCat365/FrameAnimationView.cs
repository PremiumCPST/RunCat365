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

using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RunCat365
{
    internal sealed class FrameAnimationView : Control
    {
        private readonly System.Windows.Forms.Timer timer = new() { Interval = 100 };
        private IReadOnlyList<Bitmap> frames = [];
        private int currentFrame;

        internal FrameAnimationView()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            timer.Tick += AdvanceFrame;
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal int FrameIntervalMs
        {
            get => timer.Interval;
            set => timer.Interval = Math.Max(1, value);
        }

        internal void SetFrames(IReadOnlyList<Bitmap> newFrames, int selectedFrame)
        {
            frames = newFrames;
            currentFrame = selectedFrame >= 0 && selectedFrame < frames.Count ? selectedFrame : 0;
            RefreshMotionPreference();
            Invalidate();
        }

        internal void Clear() => SetFrames([], 0);

        internal void RefreshMotionPreference()
        {
            if (Disposing || IsDisposed) return;
            timer.Enabled = Visible && frames.Count > 1 && WindowsMotion.AnimationsEnabled;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            RefreshMotionPreference();
        }

        private void AdvanceFrame(object? sender, EventArgs e)
        {
            if (frames.Count < 2 || !WindowsMotion.AnimationsEnabled)
            {
                timer.Stop();
                return;
            }
            currentFrame = (currentFrame + 1) % frames.Count;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (frames.Count == 0 || currentFrame >= frames.Count) return;

            var inset = LogicalToDeviceUnits(4);
            DrawFrame(e.Graphics, frames[currentFrame], Rectangle.Inflate(ClientRectangle, -inset, -inset));
        }

        internal static void DrawFrame(Graphics graphics, Image frame, Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            var scale = Math.Min((float)bounds.Width / frame.Width, (float)bounds.Height / frame.Height);
            var width = Math.Max(1, (int)(frame.Width * scale));
            var height = Math.Max(1, (int)(frame.Height * scale));
            var x = bounds.Left + (bounds.Width - width) / 2;
            var y = bounds.Top + (bounds.Height - height) / 2;
            graphics.DrawImage(frame, x, y, width, height);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
