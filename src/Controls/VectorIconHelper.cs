using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SyncSecure22.Controls
{
    public enum VectorIconKind
    {
        Home,
        LocalComputer,
        RemoteServer,
        Refresh,
        Plus,
        Edit,
        Delete,
        Transfer,
        Copy,
        Cut,
        Paste,
        Rename,
        Properties,
        Folder,
        File,
        Search,
        Save,
        Warning,
        Skip,
        Stop,
        Link,
        UpFolder,
        ChevronLeft,
        ChevronRight,
        SelectAll
    }

    /// <summary>
    /// Renders crisp, scalable GDI+ monochrome/accent vector icons across tabs,
    /// toolbars, device cards, context menus, and dialogs, eliminating inconsistent
    /// Unicode emoji rendering across Windows fonts.
    /// </summary>
    public static class VectorIconHelper
    {
        private static readonly ConcurrentDictionary<string, Bitmap> _bitmapCache = new();

        public static Bitmap GetCachedBitmap(VectorIconKind kind, int size, Color fgColor)
        {
            string key = $"{kind}:{size}:{fgColor.ToArgb()}";
            return _bitmapCache.GetOrAdd(key, _ => CreateBitmap(kind, size, fgColor));
        }

        public static Bitmap CreateBitmap(VectorIconKind kind, int size, Color fgColor)
        {
            int safeSize = Math.Max(8, size);
            Bitmap bmp = new Bitmap(safeSize, safeSize, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                DrawIcon(g, kind, new Rectangle(0, 0, safeSize, safeSize), fgColor);
            }
            return bmp;
        }

        public static void DrawIcon(Graphics g, VectorIconKind kind, Rectangle bounds, Color fgColor)
        {
            if (g == null || bounds.Width <= 0 || bounds.Height <= 0) return;

            var oldSmoothing = g.SmoothingMode;
            var oldPixelOffset = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            try
            {
                int size = Math.Min(bounds.Width, bounds.Height);
                float scale = size / 16f;
                float x0 = bounds.X + (bounds.Width - size) / 2f;
                float y0 = bounds.Y + (bounds.Height - size) / 2f;

                using var pen = CreatePen(fgColor, scale);
                switch (kind)
                {
                    case VectorIconKind.Home:
                        DrawHome(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.LocalComputer:
                        DrawMonitor(g, x0, y0, scale, pen, isRemote: false, fgColor);
                        break;
                    case VectorIconKind.RemoteServer:
                        DrawMonitor(g, x0, y0, scale, pen, isRemote: true, fgColor);
                        break;
                    case VectorIconKind.Refresh:
                        DrawRefresh(g, x0, y0, scale, pen, fgColor);
                        break;
                    case VectorIconKind.Plus:
                        DrawPlus(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Edit:
                        DrawEdit(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Delete:
                        DrawTrash(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Transfer:
                        DrawTransfer(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Copy:
                        DrawCopy(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Cut:
                        DrawCut(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Paste:
                        DrawPaste(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Rename:
                        DrawRename(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Properties:
                        DrawProperties(g, x0, y0, scale, pen, fgColor);
                        break;
                    case VectorIconKind.Folder:
                        DrawFolder(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.File:
                        DrawFile(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Search:
                        DrawSearch(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Save:
                        DrawSave(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Warning:
                        DrawWarning(g, x0, y0, scale, pen, fgColor);
                        break;
                    case VectorIconKind.Skip:
                        DrawSkip(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Stop:
                        DrawStop(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.Link:
                        DrawLink(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.UpFolder:
                        DrawUpArrow(g, x0, y0, scale, pen);
                        break;
                    case VectorIconKind.ChevronLeft:
                        g.DrawLine(pen, x0 + 10f * scale, y0 + 4f * scale, x0 + 6f * scale, y0 + 8f * scale);
                        g.DrawLine(pen, x0 + 6f * scale, y0 + 8f * scale, x0 + 10f * scale, y0 + 12f * scale);
                        break;
                    case VectorIconKind.ChevronRight:
                        g.DrawLine(pen, x0 + 6f * scale, y0 + 4f * scale, x0 + 10f * scale, y0 + 8f * scale);
                        g.DrawLine(pen, x0 + 10f * scale, y0 + 8f * scale, x0 + 6f * scale, y0 + 12f * scale);
                        break;
                    case VectorIconKind.SelectAll:
                        using (var box = new GraphicsPath())
                        {
                            AddRoundedRect(box, x0 + 2.5f * scale, y0 + 2.5f * scale, 11.0f * scale, 11.0f * scale, 1.4f * scale);
                            g.DrawPath(pen, box);
                        }
                        g.DrawLine(pen, x0 + 5.0f * scale, y0 + 8.0f * scale, x0 + 7.2f * scale, y0 + 10.4f * scale);
                        g.DrawLine(pen, x0 + 7.2f * scale, y0 + 10.4f * scale, x0 + 11.2f * scale, y0 + 5.6f * scale);
                        break;
                }
            }
            finally
            {
                g.SmoothingMode = oldSmoothing;
                g.PixelOffsetMode = oldPixelOffset;
            }
        }

        private static Pen CreatePen(Color fgColor, float scale)
        {
            return new Pen(fgColor, Math.Max(1.1f, 1.25f * scale))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
        }

        private static void AddRoundedRect(GraphicsPath path, float x, float y, float w, float h, float r)
        {
            float d = Math.Max(0.5f, r * 2f);
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
        }

        private static void DrawMonitor(Graphics g, float x0, float y0, float s, Pen pen, bool isRemote, Color fgColor)
        {
            using (var path = new GraphicsPath())
            {
                AddRoundedRect(path, x0 + 1.5f * s, y0 + 1.8f * s, 13.0f * s, 8.8f * s, 1.2f * s);
                g.DrawPath(pen, path);
            }
            g.DrawLine(pen, x0 + 8.0f * s, y0 + 10.6f * s, x0 + 8.0f * s, y0 + 13.3f * s);
            g.DrawLine(pen, x0 + 4.5f * s, y0 + 13.3f * s, x0 + 11.5f * s, y0 + 13.3f * s);

            if (isRemote)
            {
                // Subtle network node inside screen for remote host distinction
                g.DrawLine(pen, x0 + 5.0f * s, y0 + 6.2f * s, x0 + 11.0f * s, y0 + 6.2f * s);
                g.DrawLine(pen, x0 + 9.2f * s, y0 + 4.5f * s, x0 + 11.0f * s, y0 + 6.2f * s);
                g.DrawLine(pen, x0 + 9.2f * s, y0 + 7.9f * s, x0 + 11.0f * s, y0 + 6.2f * s);
                using var dotBrush = new SolidBrush(fgColor);
                float r = 1.1f * s;
                g.FillEllipse(dotBrush, x0 + 4.2f * s - r, y0 + 6.2f * s - r, r * 2f, r * 2f);
            }
        }

        private static void DrawHome(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF peak = new(x0 + 8.0f * s, y0 + 2.5f * s);
            PointF eaveL = new(x0 + 2.0f * s, y0 + 7.8f * s);
            PointF eaveR = new(x0 + 14.0f * s, y0 + 7.8f * s);
            g.DrawLine(pen, eaveL, peak);
            g.DrawLine(pen, peak, eaveR);

            float wallL = x0 + 3.8f * s;
            float wallR = x0 + 12.2f * s;
            float wallT = y0 + 7.5f * s;
            float wallB = y0 + 13.8f * s;
            g.DrawLine(pen, wallL, wallT, wallL, wallB);
            g.DrawLine(pen, wallL, wallB, wallR, wallB);
            g.DrawLine(pen, wallR, wallB, wallR, wallT);

            float doorL = x0 + 6.5f * s;
            float doorR = x0 + 9.5f * s;
            float doorT = y0 + 9.8f * s;
            g.DrawLine(pen, doorL, wallB, doorL, doorT);
            g.DrawLine(pen, doorL, doorT, doorR, doorT);
            g.DrawLine(pen, doorR, doorT, doorR, wallB);
        }

        private static void DrawRefresh(Graphics g, float x0, float y0, float s, Pen pen, Color fgColor)
        {
            var arcRect = new RectangleF(x0 + 2.5f * s, y0 + 2.5f * s, 11f * s, 11f * s);
            g.DrawArc(pen, arcRect, -45f, 285f);
            // Arrow head near top-right (-45 deg -> (8 + 5.5*cos(-45), 8 + 5.5*sin(-45)))
            float ax = x0 + 11.9f * s;
            float ay = y0 + 4.1f * s;
            g.DrawLine(pen, ax, ay, ax - 2.6f * s, ay - 0.1f * s);
            g.DrawLine(pen, ax, ay, ax - 0.1f * s, ay - 2.6f * s);
        }

        private static void DrawPlus(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawLine(pen, x0 + 8f * s, y0 + 3f * s, x0 + 8f * s, y0 + 13f * s);
            g.DrawLine(pen, x0 + 3f * s, y0 + 8f * s, x0 + 13f * s, y0 + 8f * s);
        }

        private static void DrawEdit(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF[] pts =
            {
                new(x0 + 3f * s, y0 + 13f * s),
                new(x0 + 3.6f * s, y0 + 10.2f * s),
                new(x0 + 10.8f * s, y0 + 3.0f * s),
                new(x0 + 13.0f * s, y0 + 5.2f * s),
                new(x0 + 5.8f * s, y0 + 12.4f * s)
            };
            g.DrawPolygon(pen, pts);
            g.DrawLine(pen, x0 + 9.4f * s, y0 + 4.4f * s, x0 + 11.6f * s, y0 + 6.6f * s);
        }

        private static void DrawTrash(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawLine(pen, x0 + 2.8f * s, y0 + 4.2f * s, x0 + 13.2f * s, y0 + 4.2f * s);
            g.DrawLine(pen, x0 + 6.0f * s, y0 + 4.2f * s, x0 + 6.5f * s, y0 + 2.4f * s);
            g.DrawLine(pen, x0 + 6.5f * s, y0 + 2.4f * s, x0 + 9.5f * s, y0 + 2.4f * s);
            g.DrawLine(pen, x0 + 9.5f * s, y0 + 2.4f * s, x0 + 10.0f * s, y0 + 4.2f * s);

            g.DrawLine(pen, x0 + 4.2f * s, y0 + 4.2f * s, x0 + 4.9f * s, y0 + 13.4f * s);
            g.DrawLine(pen, x0 + 4.9f * s, y0 + 13.4f * s, x0 + 11.1f * s, y0 + 13.4f * s);
            g.DrawLine(pen, x0 + 11.1f * s, y0 + 13.4f * s, x0 + 11.8f * s, y0 + 4.2f * s);

            g.DrawLine(pen, x0 + 6.8f * s, y0 + 6.6f * s, x0 + 6.8f * s, y0 + 11.0f * s);
            g.DrawLine(pen, x0 + 9.2f * s, y0 + 6.6f * s, x0 + 9.2f * s, y0 + 11.0f * s);
        }

        private static void DrawTransfer(Graphics g, float x0, float y0, float s, Pen pen)
        {
            // Right-pointing arrow on top, left-pointing on bottom
            g.DrawLine(pen, x0 + 3f * s, y0 + 5.5f * s, x0 + 13f * s, y0 + 5.5f * s);
            g.DrawLine(pen, x0 + 10.2f * s, y0 + 3.0f * s, x0 + 13f * s, y0 + 5.5f * s);
            g.DrawLine(pen, x0 + 10.2f * s, y0 + 8.0f * s, x0 + 13f * s, y0 + 5.5f * s);

            g.DrawLine(pen, x0 + 13f * s, y0 + 10.8f * s, x0 + 3f * s, y0 + 10.8f * s);
            g.DrawLine(pen, x0 + 5.8f * s, y0 + 8.3f * s, x0 + 3f * s, y0 + 10.8f * s);
            g.DrawLine(pen, x0 + 5.8f * s, y0 + 13.3f * s, x0 + 3f * s, y0 + 10.8f * s);
        }

        private static void DrawCopy(Graphics g, float x0, float y0, float s, Pen pen)
        {
            using (var back = new GraphicsPath())
            {
                AddRoundedRect(back, x0 + 5.5f * s, y0 + 2.2f * s, 7.8f * s, 9.2f * s, 1.0f * s);
                g.DrawPath(pen, back);
            }
            g.DrawLine(pen, x0 + 5.5f * s, y0 + 4.8f * s, x0 + 3.0f * s, y0 + 4.8f * s);
            g.DrawLine(pen, x0 + 3.0f * s, y0 + 4.8f * s, x0 + 3.0f * s, y0 + 13.6f * s);
            g.DrawLine(pen, x0 + 3.0f * s, y0 + 13.6f * s, x0 + 10.2f * s, y0 + 13.6f * s);
            g.DrawLine(pen, x0 + 10.2f * s, y0 + 13.6f * s, x0 + 10.2f * s, y0 + 11.4f * s);
        }

        private static void DrawCut(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawEllipse(pen, x0 + 2.5f * s, y0 + 9.5f * s, 3.6f * s, 3.6f * s);
            g.DrawEllipse(pen, x0 + 9.9f * s, y0 + 9.5f * s, 3.6f * s, 3.6f * s);
            g.DrawLine(pen, x0 + 5.5f * s, y0 + 10.3f * s, x0 + 12.0f * s, y0 + 2.8f * s);
            g.DrawLine(pen, x0 + 10.5f * s, y0 + 10.3f * s, x0 + 4.0f * s, y0 + 2.8f * s);
        }

        private static void DrawPaste(Graphics g, float x0, float y0, float s, Pen pen)
        {
            using (var board = new GraphicsPath())
            {
                AddRoundedRect(board, x0 + 3.0f * s, y0 + 3.4f * s, 10.0f * s, 10.8f * s, 1.1f * s);
                g.DrawPath(pen, board);
            }
            using (var clip = new GraphicsPath())
            {
                AddRoundedRect(clip, x0 + 5.6f * s, y0 + 2.0f * s, 4.8f * s, 2.4f * s, 0.7f * s);
                g.DrawPath(pen, clip);
            }
            g.DrawLine(pen, x0 + 5.5f * s, y0 + 7.8f * s, x0 + 10.5f * s, y0 + 7.8f * s);
            g.DrawLine(pen, x0 + 5.5f * s, y0 + 10.5f * s, x0 + 9.0f * s, y0 + 10.5f * s);
        }

        private static void DrawRename(Graphics g, float x0, float y0, float s, Pen pen)
        {
            // I-beam cursor inside input pill
            using (var pill = new GraphicsPath())
            {
                AddRoundedRect(pill, x0 + 1.8f * s, y0 + 4.2f * s, 12.4f * s, 7.6f * s, 1.2f * s);
                g.DrawPath(pen, pill);
            }
            g.DrawLine(pen, x0 + 10.5f * s, y0 + 5.6f * s, x0 + 10.5f * s, y0 + 10.4f * s);
            g.DrawLine(pen, x0 + 9.3f * s, y0 + 5.6f * s, x0 + 11.7f * s, y0 + 5.6f * s);
            g.DrawLine(pen, x0 + 9.3f * s, y0 + 10.4f * s, x0 + 11.7f * s, y0 + 10.4f * s);
            g.DrawLine(pen, x0 + 4.0f * s, y0 + 8.0f * s, x0 + 7.8f * s, y0 + 8.0f * s);
        }

        private static void DrawProperties(Graphics g, float x0, float y0, float s, Pen pen, Color fgColor)
        {
            g.DrawEllipse(pen, x0 + 2.0f * s, y0 + 2.0f * s, 12.0f * s, 12.0f * s);
            g.DrawLine(pen, x0 + 8.0f * s, y0 + 7.2f * s, x0 + 8.0f * s, y0 + 11.2f * s);
            using var dot = new SolidBrush(fgColor);
            float r = 1.0f * s;
            g.FillEllipse(dot, x0 + 8.0f * s - r, y0 + 5.0f * s - r, r * 2f, r * 2f);
        }

        private static void DrawFolder(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF[] pts =
            {
                new(x0 + 2.0f * s, y0 + 3.4f * s),
                new(x0 + 6.4f * s, y0 + 3.4f * s),
                new(x0 + 7.8f * s, y0 + 5.0f * s),
                new(x0 + 14.0f * s, y0 + 5.0f * s),
                new(x0 + 14.0f * s, y0 + 12.8f * s),
                new(x0 + 2.0f * s, y0 + 12.8f * s)
            };
            g.DrawPolygon(pen, pts);
        }

        private static void DrawFile(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF[] pts =
            {
                new(x0 + 3.2f * s, y0 + 2.0f * s),
                new(x0 + 9.6f * s, y0 + 2.0f * s),
                new(x0 + 12.8f * s, y0 + 5.2f * s),
                new(x0 + 12.8f * s, y0 + 14.0f * s),
                new(x0 + 3.2f * s, y0 + 14.0f * s)
            };
            g.DrawPolygon(pen, pts);
            g.DrawLine(pen, x0 + 9.6f * s, y0 + 2.0f * s, x0 + 9.6f * s, y0 + 5.2f * s);
            g.DrawLine(pen, x0 + 9.6f * s, y0 + 5.2f * s, x0 + 12.8f * s, y0 + 5.2f * s);
        }

        private static void DrawSearch(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawEllipse(pen, x0 + 2.4f * s, y0 + 2.4f * s, 8.0f * s, 8.0f * s);
            g.DrawLine(pen, x0 + 9.4f * s, y0 + 9.4f * s, x0 + 13.6f * s, y0 + 13.6f * s);
        }

        private static void DrawSave(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF[] pts =
            {
                new(x0 + 2.4f * s, y0 + 2.4f * s),
                new(x0 + 11.4f * s, y0 + 2.4f * s),
                new(x0 + 13.6f * s, y0 + 4.6f * s),
                new(x0 + 13.6f * s, y0 + 13.6f * s),
                new(x0 + 2.4f * s, y0 + 13.6f * s)
            };
            g.DrawPolygon(pen, pts);
            g.DrawRectangle(pen, x0 + 4.8f * s, y0 + 2.4f * s, 5.2f * s, 3.6f * s);
            g.DrawRectangle(pen, x0 + 4.6f * s, y0 + 8.6f * s, 6.8f * s, 5.0f * s);
        }

        private static void DrawWarning(Graphics g, float x0, float y0, float s, Pen pen, Color fgColor)
        {
            PointF[] pts =
            {
                new(x0 + 8.0f * s, y0 + 2.2f * s),
                new(x0 + 14.0f * s, y0 + 13.2f * s),
                new(x0 + 2.0f * s, y0 + 13.2f * s)
            };
            g.DrawPolygon(pen, pts);
            g.DrawLine(pen, x0 + 8.0f * s, y0 + 6.2f * s, x0 + 8.0f * s, y0 + 9.6f * s);
            using var dot = new SolidBrush(fgColor);
            float r = 0.9f * s;
            g.FillEllipse(dot, x0 + 8.0f * s - r, y0 + 11.4f * s - r, r * 2f, r * 2f);
        }

        private static void DrawSkip(Graphics g, float x0, float y0, float s, Pen pen)
        {
            PointF[] tri =
            {
                new(x0 + 3.0f * s, y0 + 3.4f * s),
                new(x0 + 9.6f * s, y0 + 8.0f * s),
                new(x0 + 3.0f * s, y0 + 12.6f * s)
            };
            g.DrawPolygon(pen, tri);
            g.DrawLine(pen, x0 + 12.2f * s, y0 + 3.4f * s, x0 + 12.2f * s, y0 + 12.6f * s);
        }

        private static void DrawStop(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawEllipse(pen, x0 + 2.2f * s, y0 + 2.2f * s, 11.6f * s, 11.6f * s);
            g.DrawLine(pen, x0 + 5.5f * s, y0 + 5.5f * s, x0 + 10.5f * s, y0 + 10.5f * s);
            g.DrawLine(pen, x0 + 10.5f * s, y0 + 5.5f * s, x0 + 5.5f * s, y0 + 10.5f * s);
        }

        private static void DrawLink(Graphics g, float x0, float y0, float s, Pen pen)
        {
            using (var r1 = new GraphicsPath())
            {
                AddRoundedRect(r1, x0 + 2.0f * s, y0 + 5.2f * s, 6.5f * s, 5.6f * s, 2.5f * s);
                g.DrawPath(pen, r1);
            }
            using (var r2 = new GraphicsPath())
            {
                AddRoundedRect(r2, x0 + 7.5f * s, y0 + 5.2f * s, 6.5f * s, 5.6f * s, 2.5f * s);
                g.DrawPath(pen, r2);
            }
            g.DrawLine(pen, x0 + 6.0f * s, y0 + 8.0f * s, x0 + 10.0f * s, y0 + 8.0f * s);
        }

        private static void DrawUpArrow(Graphics g, float x0, float y0, float s, Pen pen)
        {
            g.DrawLine(pen, x0 + 8f * s, y0 + 3.2f * s, x0 + 8f * s, y0 + 13.0f * s);
            g.DrawLine(pen, x0 + 4.2f * s, y0 + 7.0f * s, x0 + 8f * s, y0 + 3.2f * s);
            g.DrawLine(pen, x0 + 11.8f * s, y0 + 7.0f * s, x0 + 8f * s, y0 + 3.2f * s);
        }
    }
}
