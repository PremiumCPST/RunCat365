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
        private const int SceneWidth = 600;
        private const int SceneHeight = 250;
        private static readonly Rectangle ScoreBounds = new(432, 10, 152, 40);
        private static readonly Rectangle StatusBounds = new(76, 61, 448, 132);
        private readonly FormsTimer timer;
        private GamePalette palette = null!;
        private readonly Font headingFont;
        private readonly Font bodyFont;
        private readonly Label scoreLabel = new();
        private readonly Label statusLabel = new();
        private readonly Label instructions = new();
        private readonly Button playButton = new();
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

        internal EndlessGameForm(Theme theme)
        {
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(SceneWidth, SceneHeight);
            MinimumSize = new Size(420, 210);
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterScreen;
            Text = Strings.Window_EndlessGame;
            AccessibleName = Strings.Window_EndlessGame;
            AccessibleRole = AccessibleRole.Window;
            Icon = Resources.AppIcon;
            var language = SupportedLanguageExtension.GetCurrentLanguage();
            var fontFamily = language.IsFullWidth() ? language.GetFontName() : "Segoe UI";
            headingFont = new Font(fontFamily, 14, FontStyle.Bold);
            bodyFont = new Font(fontFamily, 10);

            Paint += RenderScene;
            KeyDown += HandleKeyDown;
            MouseDown += (_, e) =>
            {
                if (status == GameStatus.Playing && e.Button == MouseButtons.Left) RequestAction();
            };

            timer = new FormsTimer
            {
                Interval = 100
            };
            timer.Tick += GameTick;

            InitializeGameControls();
            Initialize();
            ApplyTheme(theme);
            UpdateGameControls();
        }

        internal void ApplyTheme(Theme theme)
        {
            var nextPalette = new GamePalette(theme, SystemInformation.HighContrast);
            if (palette is null || nextPalette.SpriteColor != palette.SpriteColor)
            {
                ClearSprites();
                LoadSprites(nextPalette.SpriteColor);
            }
            palette = nextPalette;
            BackColor = palette.Background;
            ForeColor = palette.Foreground;
            playButton.FlatAppearance.BorderColor = palette.Border;
            playButton.BackColor = palette.ScoreSurface;
            Invalidate(invalidateChildren: true);
        }

        private void LoadSprites(Color? spriteColor)
        {
            var rm = Resources.ResourceManager;
            var rs = rm.GetResourceSet(CultureInfo.CurrentUICulture, true, true);
            if (rs is not null)
            {
                var catRegex = new Regex(@"^cat_.*_.*$");
                foreach (DictionaryEntry entry in rs)
                {
                    var key = entry.Key.ToString();
                    if (string.IsNullOrEmpty(key)) continue;

                    if (catRegex.IsMatch(key))
                    {
                        if (entry.Value is Bitmap icon)
                        {
                            catIcons.Add(key, spriteColor is Color color ? icon.Recolor(color) : new Bitmap(icon));
                        }
                    }
                    else if (key.StartsWith("road"))
                    {
                        if (entry.Value is Bitmap icon)
                        {
                            roadIcons.Add(key, spriteColor is Color color ? icon.Recolor(color) : new Bitmap(icon));
                        }
                    }
                }
            }

        }

        private void ClearSprites()
        {
            foreach (var bitmap in catIcons.Values) bitmap.Dispose();
            foreach (var bitmap in roadIcons.Values) bitmap.Dispose();
            catIcons.Clear();
            roadIcons.Clear();
        }

        private void InitializeGameControls()
        {
            scoreLabel.TextAlign = ContentAlignment.MiddleRight;
            scoreLabel.Font = headingFont;
            scoreLabel.BackColor = Color.Transparent;
            scoreLabel.TabStop = false;

            statusLabel.TextAlign = ContentAlignment.MiddleCenter;
            statusLabel.Font = headingFont;
            statusLabel.BackColor = Color.Transparent;
            statusLabel.TabStop = false;

            instructions.Text = Strings.Game_PressSpaceToPlay;
            instructions.TextAlign = ContentAlignment.MiddleCenter;
            instructions.Font = bodyFont;
            instructions.BackColor = Color.Transparent;
            instructions.TabStop = false;

            playButton.Text = Strings.Game_Play;
            playButton.Font = bodyFont;
            playButton.FlatStyle = FlatStyle.Flat;
            playButton.Click += (_, _) => RequestAction();

            Controls.AddRange([scoreLabel, statusLabel, instructions, playButton]);
            AcceptButton = playButton;
            Resize += (_, _) => LayoutGameControls();
        }

        private float SceneScale => Math.Min((float)ClientSize.Width / SceneWidth, (float)ClientSize.Height / SceneHeight);

        private Rectangle SceneRectangle(Rectangle bounds)
        {
            var scale = SceneScale;
            var x = (ClientSize.Width - SceneWidth * scale) / 2;
            var y = (ClientSize.Height - SceneHeight * scale) / 2;
            return Rectangle.FromLTRB(
                (int)Math.Round(x + bounds.Left * scale), (int)Math.Round(y + bounds.Top * scale),
                (int)Math.Round(x + bounds.Right * scale), (int)Math.Round(y + bounds.Bottom * scale)
            );
        }

        private void LayoutGameControls()
        {
            scoreLabel.Bounds = SceneRectangle(Rectangle.Inflate(ScoreBounds, -12, -2));
            var card = SceneRectangle(StatusBounds);
            var gap = LogicalToDeviceUnits(4);
            var buttonSize = playButton.PreferredSize;
            var buttonWidth = Math.Max(buttonSize.Width, LogicalToDeviceUnits(100));
            var rowHeight = Math.Max(instructions.Font.Height, LogicalToDeviceUnits(18));
            var top = card.Y + (card.Height - buttonSize.Height - rowHeight - gap -
                (statusLabel.Visible ? statusLabel.Font.Height + gap : 0)) / 2;
            statusLabel.Bounds = new Rectangle(card.X + gap, top, card.Width - gap * 2, statusLabel.Font.Height);
            if (statusLabel.Visible) top = statusLabel.Bottom + gap;
            instructions.Bounds = new Rectangle(card.X + gap, top, card.Width - gap * 2, rowHeight);
            playButton.Bounds = new Rectangle(card.X + (card.Width - buttonWidth) / 2, instructions.Bottom + gap,
                buttonWidth, buttonSize.Height);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (status == GameStatus.Playing) timer.Start();
            else playButton.Focus();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            timer.Stop();
            base.OnDeactivate(e);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            timer.Dispose();
            headingFont.Dispose();
            bodyFont.Dispose();
            ClearSprites();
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
                scoreLabel.Text = $"{score:D3}";
                Invalidate();
                return;
            }

            timer.Stop();
            if (score >= highScore) SaveRecord(score);
            UpdateGameControls();
            playButton.Focus();
        }

        private void HandleKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Space || e.Modifiers != Keys.None) return;
            e.SuppressKeyPress = true;
            RequestAction();
        }

        private void RequestAction()
        {
            if (status == GameStatus.Playing)
            {
                if (!isAutoPlay) isJumpRequested = true;
                return;
            }

            Initialize();
            status = GameStatus.Playing;
            UpdateGameControls();
            timer.Start();
        }

        private void UpdateGameControls()
        {
            scoreLabel.Text = status == GameStatus.GameOver ? $"HI {highScore:D3}  {score:D3}" : $"{score:D3}";
            statusLabel.Text = status != GameStatus.GameOver ? string.Empty
                : score >= highScore ? Strings.Game_NewRecord : Strings.Game_GameOver;
            statusLabel.Visible = status == GameStatus.GameOver;
            instructions.Visible = status != GameStatus.Playing;
            playButton.Visible = status != GameStatus.Playing;
            playButton.AccessibleDescription = statusLabel.Text;
            LayoutGameControls();
            Invalidate();
        }

        private void RenderScene(object? sender, PaintEventArgs e)
        {
            var graphics = e.Graphics;
            DrawSurface(graphics, SceneRectangle(ScoreBounds), palette.ScoreSurface, palette.Border);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;

            for (int index = 0; index < roads.Count; index++)
            {
                var fileName = $"road_{roads[index].GetString()}".ToLowerInvariant();
                if (roadIcons.TryGetValue(fileName, out var roadImage))
                {
                    graphics.DrawImage(roadImage, SceneRectangle(new Rectangle(index * 30, 200, 30, 50)));
                }
            }

            var catFrame = $"cat_{cat.GetString()}".ToLowerInvariant();
            if (catIcons.TryGetValue(catFrame, out var catImage))
            {
                graphics.DrawImage(catImage, SceneRectangle(new Rectangle(120, 130, 120, 100)));
            }

            if (status != GameStatus.Playing)
            {
                DrawSurface(graphics, SceneRectangle(StatusBounds), palette.StatusSurface, palette.Border);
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

            var radius = LogicalToDeviceUnits(8);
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
                SpriteColor = highContrast ? Color.FromArgb(SystemColors.WindowText.ToArgb()) : dark ? Color.White : null;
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
            internal Color? SpriteColor { get; }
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
