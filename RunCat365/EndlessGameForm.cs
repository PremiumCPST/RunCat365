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

using RunCat365.Properties;
using System.Collections;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using FormsTimer = System.Windows.Forms.Timer;

namespace RunCat365
{
    internal class EndlessGameForm : Form
    {
        private const int JUMP_THRESHOLD = 17;
        private readonly FormsTimer timer;
        private readonly Theme systemTheme;
        private readonly GamePalette palette;
        private GameStatus status = GameStatus.NewGame;
        private Cat cat = new Cat.Running(Cat.Running.Frame.Frame0);
        private readonly List<Road> roads = [];
        private readonly Dictionary<string, Bitmap> catIcons = [];
        private readonly Dictionary<string, Bitmap> roadIcons = [];
        private int counter = 0;
        private int limit = 5;
        private int score = 0;
        private int highScore = UserSettings.Default.HighScore;
        private bool isJumpRequested = false;
        private readonly bool isAutoPlay = false;

        internal EndlessGameForm(Theme systemTheme)
        {
            this.systemTheme = systemTheme;
            palette = new GamePalette(systemTheme, SystemInformation.HighContrast);

            DoubleBuffered = true;
            ClientSize = new Size(600, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = Strings.Window_EndlessGame;
            AccessibleName = Strings.Window_EndlessGame;
            AccessibleRole = AccessibleRole.Window;
            Icon = Resources.AppIcon;
            BackColor = palette.Background;
            ForeColor = palette.Foreground;

            var rm = Resources.ResourceManager;
            var rs = rm.GetResourceSet(CultureInfo.CurrentUICulture, true, true);
            if (rs is not null)
            {
                var catRegex = new Regex(@"^cat_.*_.*$");
                var color = palette.SpriteColor;
                foreach (DictionaryEntry entry in rs)
                {
                    var key = entry.Key.ToString();
                    if (string.IsNullOrEmpty(key)) continue;

                    if (catRegex.IsMatch(key))
                    {
                        if (entry.Value is Bitmap icon)
                        {
                            catIcons.Add(key, systemTheme == Theme.Light && !palette.HighContrast ? new Bitmap(icon) : icon.Recolor(color));
                        }
                    }
                    else if (key.StartsWith("road"))
                    {
                        if (entry.Value is Bitmap icon)
                        {
                            roadIcons.Add(key, systemTheme == Theme.Light && !palette.HighContrast ? new Bitmap(icon) : icon.Recolor(color));
                        }
                    }
                }
            }

            Paint += RenderScene;

            KeyDown += HandleKeyDown;

            timer = new FormsTimer
            {
                Interval = 100
            };
            timer.Tick += GameTick;

            Initialize();

            timer.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            timer.Stop();
            timer.Dispose();

            foreach (var bitmap in catIcons.Values) bitmap.Dispose();
            foreach (var bitmap in roadIcons.Values) bitmap.Dispose();
            catIcons.Clear();
            roadIcons.Clear();
        }

        private void Initialize()
        {
            counter = JUMP_THRESHOLD;
            isJumpRequested = false;
            score = 0;
            cat = new Cat.Running(Cat.Running.Frame.Frame0);
            roads.RemoveAll(r => r == Road.Sprout);
            Enumerable.Range(0, 20 - roads.Count).ToList().ForEach(
                _ => roads.Add((Road)(new Random().Next(0, 3)))
            );
        }

        private bool Judge()
        {
            if (status != GameStatus.Playing) return false;
            var sproutIndices = roads
                .Select((road, index) => { return road == Road.Sprout ? index : (int?)null; })
                .OfType<int>()
                .ToList();
            if (cat.ViolationIndices().HasCommonElements(sproutIndices))
            {
                status = GameStatus.GameOver;
                return false;
            }
            else
            {
                return true;
            }
        }

        private void UpdateRoads()
        {
            var firstRoad = roads.First();
            roads.RemoveAt(0);
            if (firstRoad == Road.Sprout)
            {
                score = Math.Min(score + 1, 999);
                highScore = Math.Max(score, highScore);
            }
            counter = counter > 0 ? counter - 1 : limit - 1;
            if (counter == 0)
            {
                var randomValue = new Random().Next(0, 27);
                var subRoads = new List<Road>();
                if (randomValue % 3 == 0)
                {
                    subRoads.Add(Road.Sprout);
                }
                if (randomValue % 9 == 0)
                {
                    subRoads.Add(Road.Sprout);
                }
                if (randomValue % 27 == 0)
                {
                    subRoads.Add(Road.Sprout);
                }
                roads.AddRange(subRoads);
                limit = subRoads.Count == 0 ? 5 : 10;
            }
            if (roads.Count < 20)
            {
                roads.Add((Road)(new Random().Next(0, 3)));
            }
        }

        private void UpdateCat()
        {
            if (cat is Cat.Running runningCat)
            {
                if (runningCat.CurrentFrame == Cat.Running.Frame.Frame4 && isJumpRequested)
                {
                    cat = new Cat.Jumping(Cat.Jumping.Frame.Frame0);
                    isJumpRequested = false;
                    return;
                }
            }
            else if (cat is Cat.Jumping jumpingCat)
            {
                if (jumpingCat.CurrentFrame == Cat.Jumping.Frame.Frame9)
                {
                    if (isJumpRequested)
                    {
                        cat = cat.Next();
                        isJumpRequested = false;
                        return;
                    }
                    else
                    {
                        cat = new Cat.Running(Cat.Running.Frame.Frame0);
                        return;
                    }
                }
            }
            cat = cat.Next();
        }

        private void AutoJump()
        {
            if (isAutoPlay && roads[JUMP_THRESHOLD - 1] == Road.Sprout)
            {
                isJumpRequested = true;
            }
        }

        private void GameTick(object? sender, EventArgs e)
        {
            if (Judge())
            {
                UpdateRoads();
                UpdateCat();
                AutoJump();
            }
            Invalidate();
        }

        private void HandleKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                switch (status)
                {
                    case GameStatus.NewGame:
                    case GameStatus.GameOver:
                        Initialize();
                        status = GameStatus.Playing;
                        break;
                    case GameStatus.Playing when !isAutoPlay:
                        isJumpRequested = true;
                        break;
                    default:
                        break;
                }
            }
        }

        private void RenderScene(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;

            var scoreText = status == GameStatus.GameOver
                ? $"HI {highScore:D3}  {score:D3}"
                : $"{score:D3}";
            var scoreCard = new Rectangle(432, 10, 152, 42);
            DrawSurface(g, scoreCard, palette.ScoreSurface, palette.Border);
            using (Font scoreFont = new("Segoe UI Semibold", 15, FontStyle.Bold))
            using (Brush scoreBrush = new SolidBrush(palette.Foreground))
            using (var scoreFormat = new StringFormat
            {
                Alignment = StringAlignment.Far,
                LineAlignment = StringAlignment.Center
            })
            {
                g.DrawString(scoreText, scoreFont, scoreBrush, Rectangle.Inflate(scoreCard, -12, -2), scoreFormat);
            }

            roads.Take(20).Select((road, index) => new { road, index }).ToList().ForEach(
                item =>
                {
                    var fileName = $"road_{item.road.GetString()}".ToLower();
                    if (!roadIcons.TryGetValue(fileName, out Bitmap? image)) return;
                    g.DrawImage(image, new Rectangle(item.index * 30, 200, 30, 50));
                }
            );

            var fileName = $"cat_{cat.GetString()}".ToLower();
            if (!catIcons.TryGetValue(fileName, out Bitmap? image)) return;
            g.DrawImage(image, new Rectangle(120, 130, 120, 100));

            if (status != GameStatus.Playing)
            {
                string? headline = null;
                if (status == GameStatus.GameOver)
                {
                    if (score >= highScore)
                    {
                        SaveRecord(score);
                        headline = $"{Strings.Game_NewRecord}!!";
                    }
                    else
                    {
                        headline = Strings.Game_GameOver;
                    }
                }

                var statusCard = new Rectangle(76, 72, 448, 104);
                DrawSurface(g, statusCard, palette.StatusSurface, palette.Border);
                var hintRectangle = Rectangle.Inflate(statusCard, -20, -10);
                using Brush foregroundBrush = new SolidBrush(palette.Foreground);
                if (headline is not null)
                {
                    using Font headlineFont = new("Segoe UI Semibold", 16, FontStyle.Bold);
                    using var headlineFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(headline, headlineFont, foregroundBrush,
                        new Rectangle(hintRectangle.X, hintRectangle.Y, hintRectangle.Width, 34), headlineFormat);
                    hintRectangle.Y += 38;
                    hintRectangle.Height -= 38;
                }

                using Font hintFont = new("Segoe UI", 11, FontStyle.Regular);
                using var hintFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Strings.Game_PressSpaceToPlay, hintFont, foregroundBrush, hintRectangle, hintFormat);
            }
        }

        private void DrawSurface(Graphics graphics, Rectangle bounds, Color fillColor, Color borderColor)
        {
            using var fillBrush = new SolidBrush(fillColor);
            using var borderPen = new Pen(borderColor);
            if (palette.HighContrast)
            {
                graphics.FillRectangle(fillBrush, bounds);
                graphics.DrawRectangle(borderPen, bounds);
                return;
            }

            const int radius = 8;
            using var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, radius * 2, radius * 2, 180, 90);
            path.AddArc(bounds.Right - radius * 2, bounds.Top, radius * 2, radius * 2, 270, 90);
            path.AddArc(bounds.Right - radius * 2, bounds.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
            path.CloseFigure();
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.FillPath(fillBrush, path);
            graphics.DrawPath(borderPen, path);
        }

        private sealed class GamePalette
        {
            internal GamePalette(Theme theme, bool highContrast)
            {
                var dark = theme == Theme.Dark;
                HighContrast = highContrast;
                Background = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(32, 32, 32) : Color.FromArgb(247, 248, 250);
                Foreground = highContrast ? SystemColors.WindowText : dark
                    ? Color.FromArgb(244, 244, 244) : Color.FromArgb(32, 32, 32);
                SpriteColor = highContrast ? SystemColors.WindowText : dark ? Color.White : Color.Black;
                Border = highContrast ? SystemColors.WindowText : dark
                    ? Color.FromArgb(92, 92, 92) : Color.FromArgb(205, 210, 216);
                ScoreSurface = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(43, 43, 43) : Color.White;
                StatusSurface = highContrast ? SystemColors.Window : dark
                    ? Color.FromArgb(36, 36, 36) : Color.FromArgb(250, 251, 252);
            }

            internal bool HighContrast { get; }
            internal Color Background { get; }
            internal Color Foreground { get; }
            internal Color SpriteColor { get; }
            internal Color Border { get; }
            internal Color ScoreSurface { get; }
            internal Color StatusSurface { get; }
        }
        private void SaveRecord(int score)
        {
            UserSettings.Default.HighScore = score;
            UserSettings.Default.Save();
        }
    }

    internal static class ListExtension
    {
        internal static bool HasCommonElements(this List<int> list1, List<int> list2)
        {
            return list1.Intersect(list2).Any();
        }
    }
}
