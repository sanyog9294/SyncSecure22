using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SyncSecure22.Controls
{
    /// <summary>
    /// Shared Win32 / WinForms rendering helper providing recursive double-buffering,
    /// LVS_EX_DOUBLEBUFFER for ListViews, and WM_SETREDRAW painting locks.
    /// </summary>
    internal static class UiSmoothnessHelper
    {
        private const int WM_SETREDRAW = 0x000B;
        private const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1000 + 54;
        private const int LVS_EX_DOUBLEBUFFER = 0x00010000;

        private const uint RDW_INVALIDATE = 0x0001;
        private const uint RDW_ERASE = 0x0004;
        private const uint RDW_ALLCHILDREN = 0x0080;
        private const uint RDW_FRAME = 0x0400;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        private static readonly PropertyInfo DoubleBufferedProp =
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.NonPublic | BindingFlags.Instance);

        public static void EnableDoubleBufferingRecursive(Control root)
        {
            if (root == null) return;

            try
            {
                DoubleBufferedProp?.SetValue(root, true, null);
            }
            catch { }

            if (root is ListView lv)
            {
                ApplyListViewDoubleBuffer(lv);
            }
            else if (root is SplitContainer sc)
            {
                try
                {
                    DoubleBufferedProp?.SetValue(sc.Panel1, true, null);
                    DoubleBufferedProp?.SetValue(sc.Panel2, true, null);
                }
                catch { }
            }

            foreach (Control child in root.Controls)
            {
                EnableDoubleBufferingRecursive(child);
            }
        }

        private static void ApplyListViewDoubleBuffer(ListView lv)
        {
            void SetExStyle()
            {
                if (!lv.IsDisposed && lv.IsHandleCreated)
                {
                    try
                    {
                        SendMessage(lv.Handle, LVM_SETEXTENDEDLISTVIEWSTYLE, (IntPtr)LVS_EX_DOUBLEBUFFER, (IntPtr)LVS_EX_DOUBLEBUFFER);
                    }
                    catch { }
                }
            }

            lv.HandleCreated -= OnListViewHandleCreated;
            lv.HandleCreated += OnListViewHandleCreated;
            SetExStyle();
        }

        private static void OnListViewHandleCreated(object sender, EventArgs e)
        {
            if (sender is ListView lv && !lv.IsDisposed && lv.IsHandleCreated)
            {
                try
                {
                    SendMessage(lv.Handle, LVM_SETEXTENDEDLISTVIEWSTYLE, (IntPtr)LVS_EX_DOUBLEBUFFER, (IntPtr)LVS_EX_DOUBLEBUFFER);
                }
                catch { }
            }
        }

        public static IDisposable SuspendPainting(Control control)
        {
            return new RedrawScope(control);
        }

        private sealed class RedrawScope : IDisposable
        {
            private static readonly System.Collections.Generic.Dictionary<IntPtr, int> ActiveLocks =
                new System.Collections.Generic.Dictionary<IntPtr, int>();

            private readonly Control _control;
            private readonly IntPtr _hwnd;
            private bool _disposed;

            public RedrawScope(Control control)
            {
                _control = control;
                if (_control != null && !_control.IsDisposed && _control.IsHandleCreated)
                {
                    _hwnd = _control.Handle;
                    if (!ActiveLocks.TryGetValue(_hwnd, out int count))
                    {
                        count = 0;
                    }
                    ActiveLocks[_hwnd] = count + 1;
                    if (count == 0)
                    {
                        SendMessage(_hwnd, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
                    }
                }
            }

            public void Dispose()
            {
                if (_disposed || _hwnd == IntPtr.Zero) return;
                _disposed = true;

                if (ActiveLocks.TryGetValue(_hwnd, out int count))
                {
                    count--;
                    if (count <= 0)
                    {
                        ActiveLocks.Remove(_hwnd);
                        if (_control != null && !_control.IsDisposed && _control.IsHandleCreated)
                        {
                            SendMessage(_hwnd, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                            RedrawWindow(_hwnd, IntPtr.Zero, IntPtr.Zero,
                                RDW_ERASE | RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN);
                        }
                    }
                    else
                    {
                        ActiveLocks[_hwnd] = count;
                    }
                }
            }
        }
    }

    internal class SmoothSplitContainer : SplitContainer
    {
        public SmoothSplitContainer()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer,
                true
            );
            DoubleBuffered = true;
            UiSmoothnessHelper.EnableDoubleBufferingRecursive(this);
        }
    }
}
