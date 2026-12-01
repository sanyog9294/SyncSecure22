using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SyncSecure22.Controls
{
    public class ChromeTabItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Title { get; set; } = "Tab";
        public string Icon { get; set; } = "remote";
        public string TooltipText { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public bool CanClose { get; set; } = true;
        public Rectangle Bounds { get; set; }
        public Rectangle CloseButtonBounds { get; set; }
        public object Tag { get; set; }
    }

    public class ChromeTabStrip : UserControl
    {
        public event Action<ChromeTabItem> TabSelected;
        public event Action<ChromeTabItem> TabCloseRequested;
        public event Action NewTabRequested;

        private readonly List<ChromeTabItem> _tabs = new List<ChromeTabItem>();
        private readonly ToolTip _toolTip = new ToolTip
        {
            InitialDelay = 450,
            ReshowDelay = 200,
            AutoPopDelay = 5000
        };

        private ChromeTabItem _hoveredTab;
        private string _lastToolTipText;
        private bool _isHoveringClose;
        private bool _isHoveringNewTab;
        private bool _isHoveringLeftScroll;
        private bool _isHoveringRightScroll;

        private Rectangle _newTabButtonBounds;
        private Rectangle _leftScrollBounds;
        private Rectangle _rightScrollBounds;

        private int _scrollOffset;
        private bool _canScrollLeft;
        private bool _canScrollRight;

        // Drag-to-reorder state for closeable tabs (index >= 1)
        private ChromeTabItem _dragCandidate;
        private int _dragStartX;
        private bool _isDragging;

        private const int TabHeight = 32;
        private const int ScrollBtnWidth = 22;
        private const int TabSpacing = 3;

        // Modern Blue Active Tab Palette (Consistent with RDP Shadow)
        private static readonly Color ColorStripBg = Color.FromArgb(24, 26, 30);
        private static readonly Color ColorActiveTabTop = Color.FromArgb(16, 130, 230);
        private static readonly Color ColorActiveTabBottom = Color.FromArgb(0, 108, 204);
        private static readonly Color ColorActiveBorder = Color.FromArgb(66, 165, 255);
        private static readonly Color ColorInactiveTab = Color.FromArgb(36, 40, 48);
        private static readonly Color ColorHoverTab = Color.FromArgb(48, 54, 65);
        private static readonly Color ColorTextActive = Color.FromArgb(255, 255, 255);
        private static readonly Color ColorTextInactive = Color.FromArgb(190, 196, 205);
        private static readonly Color ColorCloseHoverRed = Color.FromArgb(232, 17, 35);

        public IReadOnlyList<ChromeTabItem> Tabs => _tabs.AsReadOnly();
        public ChromeTabItem ActiveTab => _tabs.Find(t => t.IsActive);

        public ChromeTabStrip()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw,
                true
            );

            Height = TabHeight;
            Dock = DockStyle.Top;
            BackColor = ColorStripBg;
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            Cursor = Cursors.Default;
        }

        public ChromeTabItem AddTab(string title, string icon, bool canClose, object tag, bool select = true, string tooltipText = null)
        {
            var tab = new ChromeTabItem
            {
                Title = title,
                Icon = icon,
                TooltipText = string.IsNullOrWhiteSpace(tooltipText) ? title : tooltipText,
                CanClose = canClose,
                Tag = tag,
                IsActive = false
            };

            _tabs.Add(tab);
            if (select)
            {
                SelectTab(tab);
            }
            else
            {
                Invalidate();
            }
            return tab;
        }

        public void SelectTab(ChromeTabItem tab)
        {
            if (tab == null || !_tabs.Contains(tab)) return;
            if (tab.IsActive)
            {
                EnsureTabVisible(tab);
                return;
            }

            foreach (var t in _tabs)
            {
                t.IsActive = (t == tab);
            }

            EnsureTabVisible(tab);
            Invalidate();
            TabSelected?.Invoke(tab);
        }

        public void SelectTabByTag(object tag)
        {
            var tab = _tabs.Find(t => t.Tag == tag);
            if (tab != null) SelectTab(tab);
        }

        public void SelectNextTab()
        {
            if (_tabs.Count <= 1) return;
            int idx = _tabs.IndexOf(ActiveTab);
            int nextIdx = (idx + 1) % _tabs.Count;
            SelectTab(_tabs[nextIdx]);
        }

        public void SelectPreviousTab()
        {
            if (_tabs.Count <= 1) return;
            int idx = _tabs.IndexOf(ActiveTab);
            int prevIdx = (idx - 1 + _tabs.Count) % _tabs.Count;
            SelectTab(_tabs[prevIdx]);
        }

        public void CloseActiveTabIfAllowed()
        {
            var active = ActiveTab;
            if (active != null && active.CanClose)
            {
                CloseTab(active);
            }
        }

        public void CloseTab(ChromeTabItem tab)
        {
            if (tab == null || !tab.CanClose) return;
            RemoveTab(tab);
            TabCloseRequested?.Invoke(tab);
        }

        public void RemoveTab(ChromeTabItem tab)
        {
            if (tab == null || !tab.CanClose) return;

            int index = _tabs.IndexOf(tab);
            if (index < 0) return;

            bool wasActive = tab.IsActive;
            _tabs.RemoveAt(index);

            if (wasActive && _tabs.Count > 0)
            {
                int newIndex = Math.Min(index, _tabs.Count - 1);
                SelectTab(_tabs[newIndex]);
            }
            else
            {
                Invalidate();
            }
        }

        public void EnsureTabVisible(ChromeTabItem tab)
        {
            if (tab == null || _tabs.Count == 0) return;
            int index = _tabs.IndexOf(tab);
            if (index <= 0)
            {
                _scrollOffset = 0;
                Invalidate();
                return;
            }

            int homeWidth = MeasureTabWidth(_tabs[0], null);
            int sessionStartX = 5 + homeWidth + TabSpacing;
            int sessionOffset = 0;
            for (int i = 1; i < index; i++)
            {
                sessionOffset += MeasureTabWidth(_tabs[i], null) + TabSpacing;
            }
            int tabW = MeasureTabWidth(tab, null);

            // Available width for scrollable tabs (reserve + button and potential scroll buttons)
            int viewportWidth = Math.Max(60, Width - sessionStartX - (ScrollBtnWidth * 2) - 42);
            if (sessionOffset < _scrollOffset)
            {
                _scrollOffset = sessionOffset;
            }
            else if (sessionOffset + tabW > _scrollOffset + viewportWidth)
            {
                _scrollOffset = Math.Max(0, (sessionOffset + tabW) - viewportWidth);
            }
            Invalidate();
        }

        private int MeasureTabWidth(ChromeTabItem tab, Graphics g)
        {
            Size measured = g != null
                ? TextRenderer.MeasureText(g, tab.Title ?? "Tab", Font)
                : TextRenderer.MeasureText(tab.Title ?? "Tab", Font);

            bool isHome = !tab.CanClose;
            int minWidth = isHome ? 96 : 136;
            int maxWidth = isHome ? 150 : 240;
            // 10px left pad + 14px icon + 6px gap + text + (close button 22px or 12px right pad)
            int chromeWidth = 10 + 14 + 6 + (tab.CanClose ? 28 : 14);
            return Math.Clamp(measured.Width + chromeWidth, minWidth, maxWidth);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_canScrollLeft || _canScrollRight)
            {
                int delta = e.Delta > 0 ? -90 : 90;
                _scrollOffset = Math.Max(0, _scrollOffset + delta);
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var bgBrush = new SolidBrush(ColorStripBg))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            using (var borderPen = new Pen(Color.FromArgb(45, 49, 56), 1))
            {
                g.DrawLine(borderPen, 0, Height - 1, Width, Height - 1);
            }

            if (_tabs.Count == 0)
            {
                _newTabButtonBounds = new Rectangle(8, 5, 24, Height - 10);
                DrawNewTabButton(g, _newTabButtonBounds, _isHoveringNewTab);
                return;
            }

            // 1. Pinned Home tab (index 0)
            var homeTab = _tabs[0];
            int homeW = MeasureTabWidth(homeTab, g);
            homeTab.Bounds = new Rectangle(5, 3, homeW, Height - 4);
            homeTab.CloseButtonBounds = Rectangle.Empty;

            int sessionAreaLeft = homeTab.Bounds.Right + TabSpacing + 2;

            // Total width of scrollable tabs (index >= 1)
            int totalSessionWidth = 0;
            var widths = new int[_tabs.Count];
            widths[0] = homeW;
            for (int i = 1; i < _tabs.Count; i++)
            {
                widths[i] = MeasureTabWidth(_tabs[i], g);
                totalSessionWidth += widths[i] + TabSpacing;
            }

            // Reserve space on right for (+) and scroll arrows if needed
            int rightReserve = 34; // (+) button
            bool needsScroll = (sessionAreaLeft + totalSessionWidth + rightReserve) > (Width - 6);

            _leftScrollBounds = Rectangle.Empty;
            _rightScrollBounds = Rectangle.Empty;

            if (needsScroll)
            {
                rightReserve = 34 + (ScrollBtnWidth * 2) + 8;
            }

            int viewportRight = Math.Max(sessionAreaLeft + 20, Width - rightReserve);
            int viewportWidth = Math.Max(1, viewportRight - sessionAreaLeft);
            int maxScroll = Math.Max(0, totalSessionWidth - viewportWidth);
            if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;
            if (_scrollOffset < 0) _scrollOffset = 0;

            _canScrollLeft = needsScroll && _scrollOffset > 0;
            _canScrollRight = needsScroll && _scrollOffset < maxScroll;

            // Compute bounds for session tabs
            int cursorX = sessionAreaLeft - _scrollOffset;
            for (int i = 1; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                int tabW = widths[i];
                tab.Bounds = new Rectangle(cursorX, 3, tabW, Height - 4);
                tab.CloseButtonBounds = tab.CanClose
                    ? new Rectangle(tab.Bounds.Right - 21, tab.Bounds.Top + (tab.Bounds.Height - 16) / 2, 16, 16)
                    : Rectangle.Empty;
                cursorX += tabW + TabSpacing;
            }

            // Draw pinned Home tab outside scroll clip
            if (!homeTab.IsActive)
            {
                DrawTab(g, homeTab, false, homeTab == _hoveredTab);
            }

            // Draw scrollable session tabs clipped strictly to viewport
            var clipState = g.Save();
            g.SetClip(new Rectangle(sessionAreaLeft - 1, 0, viewportWidth + 2, Height));
            for (int i = 1; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                if (!tab.IsActive && tab.Bounds.Right > sessionAreaLeft && tab.Bounds.Left < viewportRight)
                {
                    DrawTab(g, tab, false, tab == _hoveredTab);
                }
            }
            for (int i = 1; i < _tabs.Count; i++)
            {
                var tab = _tabs[i];
                if (tab.IsActive && tab.Bounds.Right > sessionAreaLeft && tab.Bounds.Left < viewportRight)
                {
                    DrawTab(g, tab, true, tab == _hoveredTab);
                }
            }
            g.Restore(clipState);

            if (homeTab.IsActive)
            {
                DrawTab(g, homeTab, true, homeTab == _hoveredTab);
            }

            // Draw scroll chevrons & New Tab (+) button
            if (needsScroll)
            {
                int arrowY = 5;
                int arrowH = Height - 10;
                _leftScrollBounds = new Rectangle(viewportRight + 4, arrowY, ScrollBtnWidth, arrowH);
                _rightScrollBounds = new Rectangle(_leftScrollBounds.Right + 2, arrowY, ScrollBtnWidth, arrowH);
                _newTabButtonBounds = new Rectangle(_rightScrollBounds.Right + 4, arrowY, 24, arrowH);

                DrawScrollButton(g, _leftScrollBounds, VectorIconKind.ChevronLeft, _canScrollLeft, _isHoveringLeftScroll);
                DrawScrollButton(g, _rightScrollBounds, VectorIconKind.ChevronRight, _canScrollRight, _isHoveringRightScroll);
            }
            else
            {
                int plusX = Math.Min(Math.Max(sessionAreaLeft + 2, cursorX + 4), Width - 30);
                _newTabButtonBounds = new Rectangle(plusX, 5, 24, Height - 10);
            }

            DrawNewTabButton(g, _newTabButtonBounds, _isHoveringNewTab);
        }

        private void DrawScrollButton(Graphics g, Rectangle bounds, VectorIconKind chevron, bool enabled, bool hovered)
        {
            if (bounds.Width <= 0) return;
            Color bg = !enabled
                ? Color.FromArgb(30, 33, 39)
                : (hovered ? Color.FromArgb(62, 68, 80) : Color.FromArgb(40, 44, 52));
            Color fg = enabled ? Color.FromArgb(220, 225, 232) : Color.FromArgb(85, 90, 100);

            using (var brush = new SolidBrush(bg))
            {
                g.FillEllipse(brush, bounds);
            }
            VectorIconHelper.DrawIcon(g, chevron, new Rectangle(bounds.X + 4, bounds.Y + 4, bounds.Width - 8, bounds.Height - 8), fg);
        }

        private void DrawTab(Graphics g, ChromeTabItem tab, bool isActive, bool isHovered)
        {
            var bounds = tab.Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            using (var path = GetTabPath(bounds))
            {
                if (isActive)
                {
                    using (var lgb = new LinearGradientBrush(bounds, ColorActiveTabTop, ColorActiveTabBottom, LinearGradientMode.Vertical))
                    {
                        g.FillPath(lgb, path);
                    }
                    using (var pen = new Pen(ColorActiveBorder, 1.2f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
                else
                {
                    Color fill = isHovered ? ColorHoverTab : ColorInactiveTab;
                    using (var brush = new SolidBrush(fill))
                    {
                        g.FillPath(brush, path);
                    }
                    using (var pen = new Pen(Color.FromArgb(50, 54, 62), 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            Color contentColor = isActive ? ColorTextActive : ColorTextInactive;

            // Draw crisp GDI+ vector icon aligned optically with Segoe UI text
            int iconSize = 14;
            int iconX = bounds.Left + 10;
            int iconY = bounds.Top + (bounds.Height - iconSize) / 2;
            var iconBounds = new Rectangle(iconX, iconY, iconSize, iconSize);
            VectorIconKind iconKind = ResolveIconKind(tab);
            VectorIconHelper.DrawIcon(g, iconKind, iconBounds, contentColor);

            // Draw Title with clean ellipsis if truncated
            int textLeft = iconBounds.Right + 6;
            int rightPad = tab.CanClose ? 25 : 10;
            int textWidth = Math.Max(10, bounds.Right - rightPad - textLeft);
            var textRect = new Rectangle(textLeft, bounds.Top, textWidth, bounds.Height);

            TextRenderer.DrawText(
                g,
                tab.Title ?? "Tab",
                Font,
                textRect,
                contentColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
            );

            // Draw Close 'X' Button if allowed
            if (tab.CanClose)
            {
                var closeRect = tab.CloseButtonBounds;
                bool isCloseHovered = isHovered && _isHoveringClose;

                if (isCloseHovered)
                {
                    using (var closeBg = new SolidBrush(ColorCloseHoverRed))
                    {
                        g.FillEllipse(closeBg, closeRect);
                    }
                }

                Color xColor = isCloseHovered ? Color.White : (isActive ? Color.FromArgb(220, 230, 245) : Color.FromArgb(150, 155, 165));
                using (var pen = new Pen(xColor, 1.5f))
                {
                    int pad = 4;
                    g.DrawLine(pen, closeRect.Left + pad, closeRect.Top + pad, closeRect.Right - pad, closeRect.Bottom - pad);
                    g.DrawLine(pen, closeRect.Left + pad, closeRect.Bottom - pad, closeRect.Right - pad, closeRect.Top + pad);
                }
            }
        }

        private static VectorIconKind ResolveIconKind(ChromeTabItem tab)
        {
            if (tab.Icon == "🏠" || string.Equals(tab.Icon, "home", StringComparison.OrdinalIgnoreCase) || !tab.CanClose)
            {
                return VectorIconKind.Home;
            }
            if (tab.Icon == "💻" || string.Equals(tab.Icon, "local", StringComparison.OrdinalIgnoreCase))
            {
                return VectorIconKind.LocalComputer;
            }
            return VectorIconKind.RemoteServer;
        }

        private void DrawNewTabButton(Graphics g, Rectangle bounds, bool isHovered)
        {
            Color btnBg = isHovered ? Color.FromArgb(60, 66, 78) : Color.FromArgb(40, 44, 52);
            using (var brush = new SolidBrush(btnBg))
            {
                g.FillEllipse(brush, bounds);
            }

            using (var pen = new Pen(Color.FromArgb(180, 185, 195), 1.6f))
            {
                int cx = bounds.Left + bounds.Width / 2;
                int cy = bounds.Top + bounds.Height / 2;
                int len = 5;
                g.DrawLine(pen, cx - len, cy, cx + len, cy);
                g.DrawLine(pen, cx, cy - len, cx, cy + len);
            }
        }

        private GraphicsPath GetTabPath(Rectangle rect)
        {
            var path = new GraphicsPath();
            int radius = 4;
            path.AddArc(rect.Left, rect.Top, radius * 2, radius * 2, 180, 90);
            path.AddArc(rect.Right - radius * 2, rect.Top, radius * 2, radius * 2, 270, 90);
            path.AddLine(rect.Right, rect.Bottom, rect.Left, rect.Bottom);
            path.CloseFigure();
            return path;
        }

        private ChromeTabItem HitTestTab(Point pt)
        {
            // Check Home tab first (pinned above scrolled region)
            if (_tabs.Count > 0 && _tabs[0].Bounds.Contains(pt))
            {
                return _tabs[0];
            }

            int scrollViewportRight = _leftScrollBounds.IsEmpty ? Width : _leftScrollBounds.Left;
            int minX = _tabs.Count > 0 ? _tabs[0].Bounds.Right : 0;
            if (pt.X < minX || pt.X >= scrollViewportRight) return null;

            for (int i = 1; i < _tabs.Count; i++)
            {
                if (_tabs[i].Bounds.Contains(pt)) return _tabs[i];
            }
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            // Drag-to-reorder closeable tabs
            if (_dragCandidate != null && e.Button == MouseButtons.Left)
            {
                if (!_isDragging && Math.Abs(e.X - _dragStartX) >= 8)
                {
                    _isDragging = true;
                }

                if (_isDragging)
                {
                    int currentIdx = _tabs.IndexOf(_dragCandidate);
                    if (currentIdx >= 1)
                    {
                        for (int i = 1; i < _tabs.Count; i++)
                        {
                            if (i == currentIdx) continue;
                            var other = _tabs[i];
                            int mid = other.Bounds.Left + other.Bounds.Width / 2;
                            if ((i < currentIdx && e.X < mid) || (i > currentIdx && e.X > mid))
                            {
                                _tabs.RemoveAt(currentIdx);
                                _tabs.Insert(i, _dragCandidate);
                                _dragStartX = e.X;
                                Invalidate();
                                break;
                            }
                        }
                    }
                    return;
                }
            }

            ChromeTabItem newHoveredTab = HitTestTab(e.Location);
            bool newHoveringClose = newHoveredTab != null && newHoveredTab.CanClose && newHoveredTab.CloseButtonBounds.Contains(e.Location);
            bool newHoveringNewTab = _newTabButtonBounds.Contains(e.Location);
            bool newHoveringLeft = _canScrollLeft && _leftScrollBounds.Contains(e.Location);
            bool newHoveringRight = _canScrollRight && _rightScrollBounds.Contains(e.Location);

            string desiredTip = null;
            if (newHoveringNewTab) desiredTip = "Open Home / Connect Device";
            else if (newHoveringClose) desiredTip = $"Close {newHoveredTab.Title}";
            else if (newHoveringLeft) desiredTip = "Scroll tabs left";
            else if (newHoveringRight) desiredTip = "Scroll tabs right";
            else if (newHoveredTab != null) desiredTip = newHoveredTab.TooltipText;

            if (!string.Equals(desiredTip, _lastToolTipText, StringComparison.Ordinal))
            {
                _lastToolTipText = desiredTip;
                _toolTip.SetToolTip(this, desiredTip ?? string.Empty);
            }

            if (newHoveredTab != _hoveredTab ||
                newHoveringClose != _isHoveringClose ||
                newHoveringNewTab != _isHoveringNewTab ||
                newHoveringLeft != _isHoveringLeftScroll ||
                newHoveringRight != _isHoveringRightScroll)
            {
                _hoveredTab = newHoveredTab;
                _isHoveringClose = newHoveringClose;
                _isHoveringNewTab = newHoveringNewTab;
                _isHoveringLeftScroll = newHoveringLeft;
                _isHoveringRightScroll = newHoveringRight;

                Cursor = (_isHoveringClose || _isHoveringNewTab || _isHoveringLeftScroll || _isHoveringRightScroll || _hoveredTab != null)
                    ? Cursors.Hand
                    : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoveredTab = null;
            _isHoveringClose = false;
            _isHoveringNewTab = false;
            _isHoveringLeftScroll = false;
            _isHoveringRightScroll = false;
            _lastToolTipText = null;
            _toolTip.SetToolTip(this, string.Empty);
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Middle)
            {
                var clickedTab = HitTestTab(e.Location);
                if (clickedTab != null && clickedTab.CanClose)
                {
                    CloseTab(clickedTab);
                }
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                if (_canScrollLeft && _leftScrollBounds.Contains(e.Location))
                {
                    _scrollOffset = Math.Max(0, _scrollOffset - 160);
                    Invalidate();
                    return;
                }

                if (_canScrollRight && _rightScrollBounds.Contains(e.Location))
                {
                    _scrollOffset += 160;
                    Invalidate();
                    return;
                }

                if (_newTabButtonBounds.Contains(e.Location))
                {
                    NewTabRequested?.Invoke();
                    return;
                }

                var tab = HitTestTab(e.Location);
                if (tab != null)
                {
                    if (tab.CanClose && tab.CloseButtonBounds.Contains(e.Location))
                    {
                        CloseTab(tab);
                    }
                    else
                    {
                        SelectTab(tab);
                        if (tab.CanClose)
                        {
                            _dragCandidate = tab;
                            _dragStartX = e.X;
                            _isDragging = false;
                        }
                    }
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragCandidate = null;
            _isDragging = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
