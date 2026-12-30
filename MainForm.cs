using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NGuard
{
    public class MainForm : Form
    {
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HT_CAPTION = 0x2;

        // Таймер 60 FPS для всех анимаций (запуск, частицы, радар, прогресс, кнопки)
        private readonly System.Windows.Forms.Timer animTimer;
        private float bootProgress = 0f;       // 0..1 анимация стартовой заставки
        private float radarAngle = 0f;         // угол вращения радара при сканировании
        private float pulsePhase = 0f;         // пульсация неона
        private float targetScanPercent = 0f;  // целевой процент сканирования
        private float smoothScanPercent = 0f;  // плавный прогресс-бар
        private float hoverBrowse = 0f;
        private float hoverScan = 0f;
        private float hoverCopy = 0f;
        private float hoverClose = 0f;
        private float hoverMin = 0f;

        private bool isScanning = false;
        private string currentStatus = "Ожидание выбора папки Minecraft и запуска проверки...";
        private ScanReport? lastReport;

        // Частицы на фоне
        private readonly List<(float x, float y, float vx, float vy, float size, int alpha)> particles = new();

        // Интерактивные зоны (прямоугольники для кликов и наведения)
        private Rectangle rectHeader;
        private Rectangle rectClose;
        private Rectangle rectMinimize;
        private Rectangle rectBrowse;
        private Rectangle rectScan;
        private Rectangle rectCopy;
        private Rectangle rectFindingsBox;
        private readonly List<(Rectangle rect, string label, string path)> quickChips = new();
        private int hoveredChipIndex = -1;
        private int scrollOffset = 0;

        // Поле ввода пути с подсказкой
        private readonly TextBox txtFolder;

        // Фирменная палитра Mir-Time / N-Core production
        private static readonly Color BgDeep = Color.FromArgb(10, 14, 20);
        private static readonly Color CardBg = Color.FromArgb(18, 25, 35);
        private static readonly Color CardBorder = Color.FromArgb(34, 52, 70);
        private static readonly Color NeonCyan = Color.FromArgb(0, 229, 232);
        private static readonly Color NeonTeal = Color.FromArgb(16, 175, 185);
        private static readonly Color TextMain = Color.FromArgb(238, 246, 252);
        private static readonly Color TextMuted = Color.FromArgb(142, 165, 182);

        public MainForm()
        {
            Text = "N-Guard v2.0 | N-Core production — Powered by Mir-Time";
            Size = new Size(880, 650);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            DoubleBuffered = true;
            BackColor = BgDeep;
            ForeColor = TextMain;
            Font = new Font("Segoe UI", 9.5f);

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            // Инициализация фоновых частиц
            var rnd = new Random();
            for (int i = 0; i < 38; i++)
            {
                particles.Add((
                    rnd.Next(0, 880),
                    rnd.Next(0, 650),
                    (float)(rnd.NextDouble() * 0.5 - 0.25),
                    (float)(-0.15 - rnd.NextDouble() * 0.35),
                    (float)(1.5 + rnd.NextDouble() * 2.5),
                    rnd.Next(25, 85)
                ));
            }

            // Поле ввода папки с подсказкой (.minecraft и т.д.)
            txtFolder = new TextBox
            {
                Location = new Point(40, 136),
                Width = 650,
                Height = 26,
                BackColor = Color.FromArgb(14, 20, 28),
                ForeColor = TextMain,
                BorderStyle = BorderStyle.None,
                Font = new Font("Segoe UI", 10.5f),
                PlaceholderText = @"Например: C:\Users\User\AppData\Roaming\.minecraft (или папка лаунчера)",
                Visible = false
            };

            var detected = CheatScanner.DetectMinecraftFolders();
            if (detected.Count > 0)
            {
                txtFolder.Text = detected[0].Path;
            }
            Controls.Add(txtFolder);

            BuildQuickChips(detected);
            UpdateLayoutRects();

            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += AnimTimer_Tick;
            animTimer.Start();
        }

        private void BuildQuickChips(List<(string Label, string Path)> detected)
        {
            quickChips.Clear();
            int x = 32;
            int y = 176;

            if (detected.Count == 0)
            {
                string defaultMc = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ".minecraft");
                detected.Add((".minecraft (по умолчанию)", defaultMc));
            }

            foreach (var item in detected.Take(5))
            {
                string chipText = "📁 " + item.Label;
                int w = Math.Max(110, chipText.Length * 8 + 22);
                if (x + w > Width - 32) break;
                quickChips.Add((new Rectangle(x, y, w, 26), chipText, item.Path));
                x += w + 8;
            }
        }

        private void UpdateLayoutRects()
        {
            rectHeader = new Rectangle(0, 0, Width, 64);
            rectClose = new Rectangle(Width - 46, 16, 32, 32);
            rectMinimize = new Rectangle(Width - 84, 16, 32, 32);
            rectBrowse = new Rectangle(Width - 166, 128, 134, 38);
            rectScan = new Rectangle(32, 218, 250, 44);
            rectCopy = new Rectangle(Width - 312, 218, 280, 44);
            rectFindingsBox = new Rectangle(32, 378, Width - 64, 214);
        }

        private void AnimTimer_Tick(object? sender, EventArgs e)
        {
            // Плавный вход заставки (первые ~1.4 сек)
            if (bootProgress < 1f)
            {
                bootProgress = Math.Min(1f, bootProgress + 0.016f);
                if (bootProgress >= 0.72f && !txtFolder.Visible)
                {
                    txtFolder.Visible = true;
                }
            }

            pulsePhase += 0.055f;
            if (isScanning)
            {
                radarAngle = (radarAngle + 6.5f) % 360f;
            }
            else
            {
                radarAngle = (radarAngle + 0.8f) % 360f;
            }

            smoothScanPercent += (targetScanPercent - smoothScanPercent) * 0.14f;

            // Плавная анимация кнопок при наведении
            Point cursor = PointToClient(Cursor.Position);
            hoverClose += ((rectClose.Contains(cursor) ? 1f : 0f) - hoverClose) * 0.2f;
            hoverMin += ((rectMinimize.Contains(cursor) ? 1f : 0f) - hoverMin) * 0.2f;
            hoverBrowse += ((rectBrowse.Contains(cursor) && !isScanning ? 1f : 0f) - hoverBrowse) * 0.2f;
            hoverScan += ((rectScan.Contains(cursor) && !isScanning ? 1f : 0f) - hoverScan) * 0.2f;
            hoverCopy += ((rectCopy.Contains(cursor) && lastReport != null && !isScanning ? 1f : 0f) - hoverCopy) * 0.2f;

            hoveredChipIndex = -1;
            if (!isScanning && bootProgress >= 0.75f)
            {
                for (int i = 0; i < quickChips.Count; i++)
                {
                    if (quickChips[i].rect.Contains(cursor))
                    {
                        hoveredChipIndex = i;
                        break;
                    }
                }
            }

            // Движение фоновых частиц
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i];
                float nx = p.x + p.vx;
                float ny = p.y + p.vy;
                if (ny < -10) ny = Height + 10;
                if (nx < -10) nx = Width + 10;
                if (nx > Width + 10) nx = -10;
                particles[i] = (nx, ny, p.vx, p.vy, p.size, p.alpha);
            }

            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 1. Глубокий тёмный градиентный фон
            using (var bgBrush = new LinearGradientBrush(ClientRectangle,
                Color.FromArgb(9, 13, 19), Color.FromArgb(15, 23, 34), 45f))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            // 2. Тонкая кибер-сетка и плавающие частицы
            using (var gridPen = new Pen(Color.FromArgb(14, 0, 229, 232), 1f))
            {
                for (int x = 0; x < Width; x += 44) g.DrawLine(gridPen, x, 0, x, Height);
                for (int y = 0; y < Height; y += 44) g.DrawLine(gridPen, 0, y, Width, y);
            }

            foreach (var p in particles)
            {
                using var pBrush = new SolidBrush(Color.FromArgb(p.alpha, NeonCyan));
                g.FillEllipse(pBrush, p.x, p.y, p.size, p.size);
            }

            // 3. Внешняя неоновая рамка окна
            using (var borderPen = new Pen(Color.FromArgb(90, NeonCyan), 1.5f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }

            // 4. АНИМАЦИЯ ЗАПУСКА (Splash-экран при открытии)
            if (bootProgress < 0.72f)
            {
                DrawBootSplash(g);
                return;
            }

            // Плавное появление основного интерфейса
            DrawMainInterface(g);
        }

        private void DrawBootSplash(Graphics g)
        {
            float t = Math.Clamp(bootProgress / 0.72f, 0f, 1f);
            float ease = 1f - (float)Math.Pow(1f - t, 3);
            int cx = Width / 2;
            int cy = Height / 2 - 20;

            // Расходящиеся кольца радара
            for (int r = 0; r < 3; r++)
            {
                float radius = (40 + r * 45) * ease;
                int alpha = (int)((1f - ease * 0.6f) * 140);
                using var ringPen = new Pen(Color.FromArgb(Math.Clamp(alpha, 0, 255), NeonCyan), 2f);
                g.DrawEllipse(ringPen, cx - radius, cy - radius, radius * 2, radius * 2);
            }

            // Логотип N-GUARD
            using var titleFont = new Font("Segoe UI", 32f, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 11f, FontStyle.Regular);
            using var copyFont = new Font("Segoe UI", 9f, FontStyle.Italic);

            string logo = "N-GUARD";
            var logoSize = g.MeasureString(logo, titleFont);
            float slideY = (1f - ease) * 24f;
            int textAlpha = (int)(ease * 255);

            using (var logoBrush = new SolidBrush(Color.FromArgb(textAlpha, NeonCyan)))
            {
                g.DrawString(logo, titleFont, logoBrush, cx - logoSize.Width / 2f, cy - 32 + slideY);
            }

            string brand = "N-Core production   //   Powered by Mir-Time";
            var brandSize = g.MeasureString(brand, subFont);
            using (var brandBrush = new SolidBrush(Color.FromArgb(textAlpha, TextMain)))
            {
                g.DrawString(brand, subFont, brandBrush, cx - brandSize.Width / 2f, cy + 28 + slideY);
            }

            string exclusive = "Предназначено исключительно для проекта Mir-Time • © N-Core production";
            var exSize = g.MeasureString(exclusive, copyFont);
            using (var exBrush = new SolidBrush(Color.FromArgb(textAlpha, TextMuted)))
            {
                g.DrawString(exclusive, copyFont, exBrush, cx - exSize.Width / 2f, cy + 56 + slideY);
            }

            // Полоса загрузки запуска
            int barW = 320;
            int barX = cx - barW / 2;
            int barY = cy + 96;
            using (var trackBrush = new SolidBrush(CardBg))
                g.FillRectangle(trackBrush, barX, barY, barW, 6);
            using (var fillBrush = new SolidBrush(NeonCyan))
                g.FillRectangle(fillBrush, barX, barY, barW * ease, 6);
        }
        private void DrawMainInterface(Graphics g)
        {
            // Шапка окна
            using (var headBrush = new SolidBrush(Color.FromArgb(220, 16, 22, 31)))
                g.FillRectangle(headBrush, rectHeader);
            using (var linePen = new Pen(Color.FromArgb(70, NeonCyan), 1f))
                g.DrawLine(linePen, 0, rectHeader.Bottom, Width, rectHeader.Bottom);

            // Маленький крутящийся радар в шапке
            DrawMiniRadar(g, 32, 32, 14);

            using (var hTitle = new Font("Segoe UI", 13.5f, FontStyle.Bold))
            using (var hSub = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var cBrush = new SolidBrush(NeonCyan))
            using (var mBrush = new SolidBrush(TextMuted))
            {
                g.DrawString("N-GUARD v2.0", hTitle, cBrush, 58, 12);
                g.DrawString("N-Core production  •  Powered by Mir-Time  •  Эксклюзивно для Mir-Time", hSub, mBrush, 60, 36);
            }

            // Кнопки управления окном (свернуть / закрыть)
            DrawWindowButton(g, rectMinimize, "—", hoverMin, Color.FromArgb(40, 58, 78));
            DrawWindowButton(g, rectClose, "✕", hoverClose, Color.FromArgb(190, 45, 55));

            // Подсказка выбора папки
            using (var hintFont = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (var hintSubFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
            using (var tBrush = new SolidBrush(TextMain))
            using (var sBrush = new SolidBrush(TextMuted))
            {
                g.DrawString("1. Выберите папку с игрой Minecraft (.minecraft или директория вашего лаунчера):", hintFont, tBrush, 32, 82);
                g.DrawString("Подсказка: обычно это C:\\Users\\ВашНик\\AppData\\Roaming\\.minecraft — или нажмите на найденную папку ниже:", hintSubFont, sBrush, 32, 102);
            }

            // Рамка вокруг поля ввода пути
            var inputBoxRect = new Rectangle(32, 128, Width - 208, 38);
            DrawRoundedBox(g, inputBoxRect, 8, Color.FromArgb(14, 20, 28), CardBorder, 1.2f);

            // Кнопка «Обзор...»
            DrawAnimatedButton(g, rectBrowse, "Обзор папки...", hoverBrowse, CardBg, NeonCyan, true);

            // Быстрые чип-кнопки найденных папок (.minecraft, TLauncher, NLauncher и др.)
            using (var chipFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
            {
                for (int i = 0; i < quickChips.Count; i++)
                {
                    var chip = quickChips[i];
                    bool isSelected = string.Equals(txtFolder.Text.Trim(), chip.path, StringComparison.OrdinalIgnoreCase);
                    bool isHov = i == hoveredChipIndex;
                    Color bg = isSelected ? Color.FromArgb(24, 72, 82) : (isHov ? Color.FromArgb(26, 38, 52) : CardBg);
                    Color border = isSelected || isHov ? NeonCyan : CardBorder;
                    DrawRoundedBox(g, chip.rect, 6, bg, border, 1f);
                    using var b = new SolidBrush(isSelected || isHov ? NeonCyan : TextMuted);
                    g.DrawString(chip.label, chipFont, b, chip.rect.X + 9, chip.rect.Y + 5);
                }
            }

            // Главные кнопки: «ЗАПУСТИТЬ ПРОВЕРКУ» и «Скопировать отчёт»
            string scanLabel = isScanning ? "СКАНИРОВАНИЕ..." : "ЗАПУСТИТЬ ПРОВЕРКУ";
            DrawAnimatedButton(g, rectScan, scanLabel, hoverScan,
                isScanning ? Color.FromArgb(25, 45, 55) : NeonTeal, Color.White, !isScanning);

            DrawAnimatedButton(g, rectCopy, "Скопировать отчёт для модератора", hoverCopy,
                CardBg, lastReport != null ? NeonCyan : TextMuted, lastReport != null && !isScanning);

            // Прогресс-бар с переливающимся градиентом и статусом
            var progRect = new Rectangle(32, 276, Width - 64, 12);
            DrawRoundedBox(g, progRect, 6, CardBg, CardBorder, 1f);
            if (smoothScanPercent > 0.5f)
            {
                int fillW = Math.Max(12, (int)((progRect.Width - 2) * (smoothScanPercent / 100f)));
                var fillRect = new Rectangle(progRect.X + 1, progRect.Y + 1, fillW, progRect.Height - 2);
                using var grad = new LinearGradientBrush(fillRect, NeonTeal, NeonCyan, 0f);
                g.FillRectangle(grad, fillRect);
            }

            using (var stFont = new Font("Segoe UI", 8.8f, FontStyle.Regular))
            using (var stBrush = new SolidBrush(isScanning ? NeonCyan : TextMuted))
            {
                g.DrawString($"{currentStatus}  ({(int)Math.Round(smoothScanPercent)}%)", stFont, stBrush, 32, 294);
            }

            // Плашка вердикта
            var verdictRect = new Rectangle(32, 320, Width - 64, 46);
            Color vBg = CardBg;
            Color vBorder = CardBorder;
            Color vTextCol = TextMuted;
            string vText = "ВЕРДИКТ: ПРОВЕРКА ЕЩЁ НЕ ЗАПУСКАЛАСЬ";

            if (isScanning)
            {
                int glow = (int)(140 + Math.Sin(pulsePhase * 2f) * 80);
                vBorder = Color.FromArgb(glow, NeonCyan);
                vTextCol = NeonCyan;
                vText = "ИДЁТ ГЛУБОКИЙ АНАЛИЗ МОДОВ, JAR-АРХИВОВ И ЛОГОВ MINECRAFT...";
            }
            else if (lastReport != null)
            {
                switch (lastReport.OverallStatus)
                {
                    case FindingSeverity.Detected:
                        vBg = Color.FromArgb(58, 18, 24);
                        vBorder = Color.FromArgb(245, 75, 85);
                        vTextCol = Color.FromArgb(255, 115, 120);
                        vText = $"ВЕРДИКТ: ОБНАРУЖЕНЫ ЧИТЫ ({lastReport.Findings.Count})  •  ID: {lastReport.CheckId}";
                        break;
                    case FindingSeverity.Suspicious:
                        vBg = Color.FromArgb(58, 46, 16);
                        vBorder = Color.FromArgb(245, 195, 65);
                        vTextCol = Color.FromArgb(255, 220, 105);
                        vText = $"ВЕРДИКТ: ЕСТЬ ПОДОЗРЕНИЯ ({lastReport.Findings.Count})  •  ID: {lastReport.CheckId}";
                        break;
                    default:
                        vBg = Color.FromArgb(16, 54, 40);
                        vBorder = Color.FromArgb(65, 230, 145);
                        vTextCol = Color.FromArgb(110, 250, 175);
                        vText = $"ВЕРДИКТ: ЧИСТО (ФАЙЛОВ: {lastReport.ScannedFilesCount})  •  ID: {lastReport.CheckId}";
                        break;
                }
            }

            DrawRoundedBox(g, verdictRect, 8, vBg, vBorder, 1.5f);
            using (var vFont = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (var vBrush = new SolidBrush(vTextCol))
            {
                var sz = g.MeasureString(vText, vFont);
                g.DrawString(vText, vFont, vBrush,
                    verdictRect.X + (verdictRect.Width - sz.Width) / 2f,
                    verdictRect.Y + (verdictRect.Height - sz.Height) / 2f);
            }

            // Область результатов проверки
            DrawFindingsList(g);

            // Нижний футер с авторским правом N-Core production эксклюзивно для Mir-Time
            using (var fFont = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            using (var fBrush = new SolidBrush(TextMuted))
            {
                string footer = "Предназначено только для проекта Mir-Time  |  © N-Core production. Использование на других проектах без участия N-Core запрещено.";
                var fSize = g.MeasureString(footer, fFont);
                g.DrawString(footer, fFont, fBrush, (Width - fSize.Width) / 2f, Height - 32);
            }
        }

        private void DrawFindingsList(Graphics g)
        {
            DrawRoundedBox(g, rectFindingsBox, 8, CardBg, CardBorder, 1f);
            g.SetClip(rectFindingsBox);

            using var rowFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            using var subFont = new Font("Segoe UI", 8.2f, FontStyle.Regular);

            if (lastReport == null && !isScanning)
            {
                using var b = new SolidBrush(TextMuted);
                g.DrawString("Здесь появится детальный отчёт по найденным модам, ресурспакам и логам.", subFont, b,
                    rectFindingsBox.X + 18, rectFindingsBox.Y + 18);
                g.ResetClip();
                return;
            }

            if (lastReport != null && lastReport.Findings.Count == 0)
            {
                using var okBrush = new SolidBrush(Color.FromArgb(100, 245, 165));
                using var pathBrush = new SolidBrush(TextMuted);
                g.DrawString("✔ Нарушений не выявлено. Папка Minecraft соответствует правилам сервера Mir-Time.", rowFont, okBrush,
                    rectFindingsBox.X + 18, rectFindingsBox.Y + 20);
                g.DrawString($"Проверено файлов: {lastReport.ScannedFilesCount}  •  Время: {lastReport.DurationSeconds:F1} сек.  •  Путь: {lastReport.TargetFolder}",
                    subFont, pathBrush, rectFindingsBox.X + 18, rectFindingsBox.Y + 44);
                g.ResetClip();
                return;
            }

            if (lastReport != null)
            {
                int rowH = 46;
                int startY = rectFindingsBox.Y + 10 - scrollOffset;
                for (int i = 0; i < lastReport.Findings.Count; i++)
                {
                    int y = startY + i * rowH;
                    if (y + rowH < rectFindingsBox.Y || y > rectFindingsBox.Bottom) continue;

                    var f = lastReport.Findings[i];
                    var rowRect = new Rectangle(rectFindingsBox.X + 10, y, rectFindingsBox.Width - 20, rowH - 6);
                    Color badgeCol = f.Severity == FindingSeverity.Detected
                        ? Color.FromArgb(255, 95, 100)
                        : Color.FromArgb(255, 205, 85);

                    DrawRoundedBox(g, rowRect, 6, Color.FromArgb(24, 34, 46), Color.FromArgb(55, badgeCol), 1f);
                    using var tagBrush = new SolidBrush(badgeCol);
                    using var detBrush = new SolidBrush(TextMuted);

                    string tag = f.Severity == FindingSeverity.Detected ? "[ЧИТ]" : "[ПОДОЗРЕНИЕ]";
                    g.DrawString($"{tag} [{f.Category}] {f.Title}", rowFont, tagBrush, rowRect.X + 10, rowRect.Y + 4);
                    g.DrawString(f.Details, subFont, detBrush, rowRect.X + 10, rowRect.Y + 21);
                }
            }

            g.ResetClip();
        }
        private void DrawMiniRadar(Graphics g, int cx, int cy, int r)
        {
            using var ringPen = new Pen(Color.FromArgb(140, NeonCyan), 1.5f);
            g.DrawEllipse(ringPen, cx - r, cy - r, r * 2, r * 2);
            double rad = radarAngle * Math.PI / 180.0;
            float ex = cx + (float)Math.Cos(rad) * r;
            float ey = cy + (float)Math.Sin(rad) * r;
            using var beamPen = new Pen(NeonCyan, 2f);
            g.DrawLine(beamPen, cx, cy, ex, ey);
            using var dotBrush = new SolidBrush(NeonCyan);
            g.FillEllipse(dotBrush, cx - 2.5f, cy - 2.5f, 5f, 5f);
        }

        private void DrawWindowButton(Graphics g, Rectangle r, string symbol, float hover, Color activeBg)
        {
            Color bg = hover > 0.05f
                ? Color.FromArgb((int)(hover * 230), activeBg)
                : Color.FromArgb(24, 34, 46);
            DrawRoundedBox(g, r, 6, bg, CardBorder, 1f);
            using var f = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var b = new SolidBrush(hover > 0.3f ? Color.White : TextMuted);
            var sz = g.MeasureString(symbol, f);
            g.DrawString(symbol, f, b, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f);
        }

        private void DrawAnimatedButton(Graphics g, Rectangle r, string text, float hover, Color baseBg, Color fg, bool enabled)
        {
            Color border = enabled ? (hover > 0.1f ? NeonCyan : NeonTeal) : CardBorder;
            Color fill = enabled
                ? Color.FromArgb(
                    Math.Clamp(baseBg.R + (int)(hover * 18), 0, 255),
                    Math.Clamp(baseBg.G + (int)(hover * 24), 0, 255),
                    Math.Clamp(baseBg.B + (int)(hover * 28), 0, 255))
                : Color.FromArgb(16, 22, 30);

            DrawRoundedBox(g, r, 8, fill, border, hover > 0.2f ? 1.8f : 1.2f);
            using var f = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var b = new SolidBrush(enabled ? fg : TextMuted);
            var sz = g.MeasureString(text, f);
            g.DrawString(text, f, b, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f);
        }

        private static void DrawRoundedBox(Graphics g, Rectangle r, int radius, Color fill, Color border, float borderWidth)
        {
            using var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();

            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
            using var pen = new Pen(border, borderWidth);
            g.DrawPath(pen, path);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            if (rectClose.Contains(e.Location))
            {
                Close();
                return;
            }
            if (rectMinimize.Contains(e.Location))
            {
                WindowState = FormWindowState.Minimized;
                return;
            }
            if (rectHeader.Contains(e.Location))
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
                return;
            }
            if (bootProgress < 0.75f || isScanning) return;

            if (rectBrowse.Contains(e.Location))
            {
                using var dialog = new FolderBrowserDialog
                {
                    Description = "Выберите папку с Minecraft (.minecraft или директорию лаунчера)",
                    UseDescriptionForTitle = true
                };
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    txtFolder.Text = dialog.SelectedPath;
                }
                return;
            }

            if (hoveredChipIndex >= 0 && hoveredChipIndex < quickChips.Count)
            {
                txtFolder.Text = quickChips[hoveredChipIndex].path;
                return;
            }

            if (rectScan.Contains(e.Location))
            {
                _ = StartScanAsync();
                return;
            }

            if (rectCopy.Contains(e.Location) && lastReport != null)
            {
                Clipboard.SetText(lastReport.BuildTextReport());
                MessageBox.Show(
                    "Отчёт проверки скопирован в буфер обмена!\nОтправьте его модератору сервера Mir-Time.",
                    "N-Guard | N-Core production",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (lastReport == null || lastReport.Findings.Count == 0) return;
            int maxScroll = Math.Max(0, lastReport.Findings.Count * 46 - rectFindingsBox.Height + 20);
            scrollOffset = Math.Clamp(scrollOffset - Math.Sign(e.Delta) * 32, 0, maxScroll);
        }

        private async System.Threading.Tasks.Task StartScanAsync()
        {
            string folder = txtFolder.Text.Trim();
            if (string.IsNullOrEmpty(folder))
            {
                MessageBox.Show("Укажите папку с Minecraft (например, .minecraft) перед началом проверки!",
                    "N-Guard — Mir-Time", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            isScanning = true;
            lastReport = null;
            scrollOffset = 0;
            targetScanPercent = 0f;
            smoothScanPercent = 0f;
            currentStatus = "Подготовка модуля сканирования N-Guard...";

            var scanner = new CheatScanner();
            var progress = new Progress<(int percent, string status)>(info =>
            {
                targetScanPercent = info.percent;
                currentStatus = info.status;
            });

            lastReport = await scanner.ScanAsync(folder, progress);
            targetScanPercent = 100f;
            currentStatus = $"Проверка завершена за {lastReport.DurationSeconds:F1} сек. (проверено файлов: {lastReport.ScannedFilesCount})";
            isScanning = false;
        }
    }
}
