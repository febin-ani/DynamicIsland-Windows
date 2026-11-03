using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PresentMagnifier
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            try { NativeMethods.SetProcessDpiAwareness(2); }
            catch { try { NativeMethods.SetProcessDPIAware(); } catch { } }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new AppleNotchBar());
        }
    }

    #region Win32 API Interop
    internal static class NativeMethods
    {
        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 0x2;

        public const int MOD_ALT = 0x0001;
        public const int MOD_CONTROL = 0x0002;
        public const int MOD_SHIFT = 0x0004;
        public const int WM_HOTKEY = 0x0312;

        public const int WM_CLIPBOARDUPDATE = 0x031D;

        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_TOPMOST = 0x00000008;

        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;
        public const int ULW_ALPHA = 0x02;

        public const uint LWA_COLORKEY = 0x00000001;
        public const uint LWA_ALPHA = 0x00000002;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_MONITOR = 0x00000001;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        public const string WC_MAGNIFIER = "Magnifier";
        public const int MW_FILTERMODE_EXCLUDE = 0;

        [DllImport("magnification.dll")]
        public static extern bool MagInitialize();

        [DllImport("magnification.dll")]
        public static extern bool MagUninitialize();

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct Transformation
        {
            public float m00, m01, m02;
            public float m10, m11, m12;
            public float m20, m21, m22;
            public Transformation(float mag)
            {
                m00 = mag; m01 = 0; m02 = 0;
                m10 = 0; m11 = mag; m12 = 0;
                m20 = 0; m21 = 0; m22 = 1.0f;
            }
        }

        [DllImport("magnification.dll")]
        public static extern bool MagSetWindowSource(IntPtr hwnd, RECT rect);

        [DllImport("magnification.dll")]
        public static extern bool MagSetWindowTransform(IntPtr hwnd, ref Transformation matrix);

        [DllImport("magnification.dll")]
        public static extern bool MagSetWindowFilterList(IntPtr hwnd, int dwFilterMode, int count, IntPtr[] pHWND);

        [DllImport("magnification.dll")]
        public static extern bool MagSetLensUseBitmapSmoothing(IntPtr hwnd, bool useSmoothing);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CreateWindowEx(
            int dwExStyle, string lpClassName, string lpWindowName,
            int dwStyle, int x, int y, int nWidth, int nHeight,
            IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int cx, int cy);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        public const int SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x; public int y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, uint crKey, [In] ref BLENDFUNCTION pblend, uint dwFlags);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        [DllImport("gdi32.dll")]
        public static extern uint GetPixel(IntPtr hdc, int nXPos, int nYPos);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern int SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AddClipboardFormatListener(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hWnd);

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        public const int CURSOR_SHOWING = 0x0001;
        public const int DI_NORMAL = 0x0003;

        [DllImport("user32.dll")]
        public static extern bool GetCursorInfo(out CURSORINFO pci);

        [DllImport("user32.dll")]
        public static extern bool DrawIconEx(IntPtr hdc, int xLeft, int yTop, IntPtr hIcon, int cxWidth, int cyHeight, int istepIfAniCur, IntPtr hbrFlickerFreeDraw, int diFlags);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);
    }
    #endregion

    public enum ViewMode
    {
        Lens,
        Fullscreen
    }

    public enum IslandState
    {
        IdleCollapsed,     // Sleek minimal micro-notch at top
        ExpandedTools,     // Full tool suite: Zoom, Lens, Eyedropper, Clipboard, Settings
        ClipboardToast,    // Dynamic Island banner showing copied text
        ColorToast,        // Dynamic Island banner showing copied color swatch & hex
        ClipboardDrawer    // Expanded history drawer of recent clips
    }

    #region macOS Dynamic Island Floating Window (Pure #000000, Multi-Utility)
    public class AppleNotchBar : Form
    {
        private int currentZoomPercent = 100;
        private ViewMode currentMode = ViewMode.Lens;
        private IslandState currentState = IslandState.IdleCollapsed;

        // User Settings (Loaded from Registry)
        public bool AutoHideEnabled = true;
        public bool ClipboardToastEnabled = true;

        // Overlays
        private FullscreenZoomOverlay zoomOverlay;
        private FloatingLensOverlay lensOverlay;
        private EyedropperOverlay eyedropperOverlay;
        private NotifyIcon trayIcon;

        // Dynamic Animation Variables
        private float currentWidth = 140f;
        private float currentHeight = 28f;
        private float targetWidth = 140f;
        private float targetHeight = 28f;

        // Spacious, Well-Padded Island Dimensions
        private const float IDLE_WIDTH = 140f;
        private const float IDLE_HEIGHT = 28f;
        private const float EXPANDED_WIDTH = 420f;
        private const float EXPANDED_HEIGHT = 44f;
        private const float TOAST_WIDTH = 400f;
        private const float TOAST_HEIGHT = 44f;
        private const float DRAWER_WIDTH = 400f;
        private const float DRAWER_HEIGHT = 180f;

        private System.Windows.Forms.Timer animTimer;
        private System.Windows.Forms.Timer proximityTimer;
        private System.Windows.Forms.Timer toastTimer;

        // Clipboard & Eyedropper State
        private string latestClipboardSnippet = "";
        private string latestClipboardMeta = "";
        private List<string> clipboardHistory = new List<string>();

        private string latestColorHex = "";
        private Color latestColorRgb = Color.Empty;

        // Hit Areas
        private Rectangle rectCamera;
        private Rectangle rectMinus;
        private Rectangle rectZoomBadge;
        private Rectangle rectPlus;
        private Rectangle rectMode;
        private Rectangle rectColor;
        private Rectangle rectClip;
        private Rectangle rectSettings;
        private Rectangle rectClose;
        private List<Rectangle> rectHistoryItems = new List<Rectangle>();

        // Hover tracking
        // 1: Minus, 2: Plus, 3: Mode, 4: Clip, 5: Close, 6: ZoomBadge, 7: Color, 8: Settings, 10+: History
        private int hoveredButton = 0;
        private int pressedButton = 0;

        // Conflict-Free Hotkeys (Ctrl + Alt + ...)
        private const int HOTKEY_TOGGLE = 2001;
        private const int HOTKEY_ZOOMIN_PLUS = 2002;
        private const int HOTKEY_ZOOMIN_NUMPAD = 2004;
        private const int HOTKEY_ZOOMIN_UP = 2005;
        private const int HOTKEY_ZOOMOUT_MINUS = 2006;
        private const int HOTKEY_ZOOMOUT_NUMPAD = 2007;
        private const int HOTKEY_ZOOMOUT_DOWN = 2008;
        private const int HOTKEY_RESET = 2009;
        private const int HOTKEY_MODE = 2010;
        private const int HOTKEY_CLIP_DRAWER = 2011;
        private const int HOTKEY_LENS = 2012;
        private const int HOTKEY_SETTINGS = 2013;
        private const int HOTKEY_COLOR = 2014;

        public AppleNotchBar()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;

            LoadSettings();

            // 60 FPS Spring Animation Timer
            animTimer = new System.Windows.Forms.Timer { Interval = 16 };
            animTimer.Tick += AnimTimer_Tick;

            // Proximity Sensor Timer (Auto-Hide when mouse leaves top edge)
            proximityTimer = new System.Windows.Forms.Timer { Interval = 40 };
            proximityTimer.Tick += ProximityTimer_Tick;

            // Toast Dismissal Timer
            toastTimer = new System.Windows.Forms.Timer { Interval = 2600 };
            toastTimer.Tick += (s, e) =>
            {
                toastTimer.Stop();
                if (currentState == IslandState.ClipboardToast || currentState == IslandState.ColorToast)
                {
                    if (currentZoomPercent > 100) SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                    else SetIslandTarget(IDLE_WIDTH, IDLE_HEIGHT, IslandState.IdleCollapsed);
                }
            };

            // Initialize to Idle Collapsed state
            currentWidth = IDLE_WIDTH;
            currentHeight = IDLE_HEIGHT;
            targetWidth = IDLE_WIDTH;
            targetHeight = IDLE_HEIGHT;
            currentState = IslandState.IdleCollapsed;

            var screen = Screen.PrimaryScreen.Bounds;
            this.SetBounds((screen.Width - (int)currentWidth) / 2, 0, (int)currentWidth, (int)currentHeight);

            UpdateHitAreas();

            SetupTray();
            RegisterShortcuts();

            proximityTimer.Start();

            this.MouseDown += AppleNotchBar_MouseDown;
            this.MouseUp += AppleNotchBar_MouseUp;
            this.MouseMove += AppleNotchBar_MouseMove;
            this.MouseWheel += AppleNotchBar_MouseWheel;
        }

        private void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\DynamicIslandPowerToy", false))
                {
                    if (key != null)
                    {
                        object ah = key.GetValue("AutoHide");
                        if (ah != null) AutoHideEnabled = ((int)ah == 1);

                        object ct = key.GetValue("ClipboardToast");
                        if (ct != null) ClipboardToastEnabled = ((int)ct == 1);
                    }
                }
            }
            catch { }
        }

        public void SaveSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\DynamicIslandPowerToy"))
                {
                    if (key != null)
                    {
                        key.SetValue("AutoHide", AutoHideEnabled ? 1 : 0);
                        key.SetValue("ClipboardToast", ClipboardToastEnabled ? 1 : 0);
                    }
                }
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.AddClipboardFormatListener(this.Handle);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            NativeMethods.RemoveClipboardFormatListener(this.Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RedrawNotch();
        }

        #region Dynamic Island State Transitions & Animations
        private void SetIslandTarget(float w, float h, IslandState newState)
        {
            targetWidth = w;
            targetHeight = h;
            currentState = newState;
            if (animTimer != null) animTimer.Start();
        }

        private void AnimTimer_Tick(object sender, EventArgs e)
        {
            float speed = 0.28f;
            currentWidth += (targetWidth - currentWidth) * speed;
            currentHeight += (targetHeight - currentHeight) * speed;

            if (Math.Abs(currentWidth - targetWidth) < 1f && Math.Abs(currentHeight - targetHeight) < 1f)
            {
                currentWidth = targetWidth;
                currentHeight = targetHeight;
                animTimer.Stop();
            }

            var screen = Screen.PrimaryScreen.Bounds;
            int posX = (screen.Width - (int)currentWidth) / 2;
            this.SetBounds(posX, 0, (int)currentWidth, (int)currentHeight);

            UpdateHitAreas();
            RedrawNotch();
        }

        private void ProximityTimer_Tick(object sender, EventArgs e)
        {
            if (!AutoHideEnabled && currentState != IslandState.ClipboardToast && currentState != IslandState.ColorToast && currentState != IslandState.ClipboardDrawer)
            {
                if (currentState == IslandState.IdleCollapsed)
                {
                    SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                }
                return;
            }

            NativeMethods.POINT p;
            NativeMethods.GetCursorPos(out p);
            var screen = Screen.PrimaryScreen.Bounds;
            int centerX = screen.Width / 2;

            bool isNearTop = (p.y <= 3) && (Math.Abs(p.x - centerX) <= (int)(currentWidth / 2) + 20);
            bool isOverIsland = this.Bounds.Contains(p.x, p.y);

            // Auto-Expand when mouse approaches top edge
            if (isNearTop || isOverIsland)
            {
                if (currentState == IslandState.IdleCollapsed)
                {
                    SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                }
            }
            // Auto-Hide when mouse moves away (unless Zoom is active or Drawer is open)
            else
            {
                if (currentState == IslandState.ExpandedTools && currentZoomPercent == 100)
                {
                    if (p.y > (int)currentHeight + 15)
                    {
                        hoveredButton = 0;
                        SetIslandTarget(IDLE_WIDTH, IDLE_HEIGHT, IslandState.IdleCollapsed);
                    }
                }
            }
        }

        private void UpdateHitAreas()
        {
            int w = (int)currentWidth;
            int h = (int)currentHeight;

            if (currentState == IslandState.ExpandedTools)
            {
                rectCamera = new Rectangle(12, 16, 12, 12);
                rectMinus = new Rectangle(34, 8, 28, 28);
                rectZoomBadge = new Rectangle(66, 8, 62, 28);
                rectPlus = new Rectangle(132, 8, 28, 28);
                rectMode = new Rectangle(164, 8, 70, 28);
                rectColor = new Rectangle(238, 8, 36, 28);
                rectClip = new Rectangle(278, 8, 36, 28);
                rectSettings = new Rectangle(318, 8, 36, 28);
                rectClose = new Rectangle(378, 8, 28, 28);
                rectHistoryItems.Clear();
            }
            else if (currentState == IslandState.ClipboardToast || currentState == IslandState.ColorToast)
            {
                rectCamera = new Rectangle(12, 16, 12, 12);
                rectClip = new Rectangle(32, 6, w - 44, 32);
                rectMinus = Rectangle.Empty;
                rectPlus = Rectangle.Empty;
                rectMode = Rectangle.Empty;
                rectColor = Rectangle.Empty;
                rectSettings = Rectangle.Empty;
                rectClose = Rectangle.Empty;
                rectZoomBadge = Rectangle.Empty;
                rectHistoryItems.Clear();
            }
            else if (currentState == IslandState.ClipboardDrawer)
            {
                rectCamera = new Rectangle(12, 16, 12, 12);
                rectClose = new Rectangle(w - 36, 8, 28, 28);
                rectClip = new Rectangle(32, 8, 140, 28);
                rectMinus = Rectangle.Empty;
                rectPlus = Rectangle.Empty;
                rectMode = Rectangle.Empty;
                rectColor = Rectangle.Empty;
                rectSettings = Rectangle.Empty;
                rectZoomBadge = Rectangle.Empty;

                rectHistoryItems.Clear();
                int itemY = 44;
                for (int i = 0; i < Math.Min(4, clipboardHistory.Count); i++)
                {
                    rectHistoryItems.Add(new Rectangle(14, itemY, w - 28, 28));
                    itemY += 32;
                }
            }
            else // IdleCollapsed (Clean minimal pill - No text!)
            {
                rectCamera = new Rectangle((w / 2) - 12, (h / 2) - 5, 10, 10);
                rectZoomBadge = new Rectangle(rectCamera.Right + 6, 0, w - rectCamera.Right - 8, h);
                rectMinus = Rectangle.Empty;
                rectPlus = Rectangle.Empty;
                rectMode = Rectangle.Empty;
                rectColor = Rectangle.Empty;
                rectClip = Rectangle.Empty;
                rectSettings = Rectangle.Empty;
                rectClose = Rectangle.Empty;
                rectHistoryItems.Clear();
            }
        }
        #endregion

        #region Pure #000000 32-bit Anti-Aliased Rendering (No "Island Ready" Text)
        public void RedrawNotch()
        {
            int w = (int)currentWidth;
            int h = (int)currentHeight;
            if (w <= 0 || h <= 0) return;

            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);

                    int radius = (currentState == IslandState.ClipboardDrawer) ? 18 : 14;

                    // 1. Dynamic Island Silhouette (Subpixel Anti-Aliased Continuous Squircle)
                    using (GraphicsPath notchPath = CreateNotchPath(new Rectangle(0, 0, w, h), radius))
                    {
                        // True Pure OLED Black #000000
                        using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(255, 0, 0, 0)))
                        {
                            g.FillPath(bgBrush, notchPath);
                        }
                        // Refined subtle Apple titanium / glass rim
                        using (Pen rimPen = new Pen(Color.FromArgb(55, 255, 255, 255), 1.2f))
                        {
                            g.DrawPath(rimPen, notchPath);
                        }
                    }

                    // 2. Apple Camera Sensor Cluster & Privacy LED
                    int camX = rectCamera.X;
                    int camY = rectCamera.Y;
                    using (SolidBrush camBrush = new SolidBrush(Color.FromArgb(255, 14, 14, 16)))
                    {
                        g.FillEllipse(camBrush, camX, camY, 10, 10);
                    }
                    using (Pen camRim = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                    {
                        g.DrawEllipse(camRim, camX, camY, 10, 10);
                    }

                    // Apple Emerald Green Privacy LED
                    bool isLive = (currentZoomPercent > 100);
                    Color ledColor = isLive ? Color.FromArgb(255, 48, 209, 88) : Color.FromArgb(70, 75, 80);
                    using (SolidBrush ledBrush = new SolidBrush(ledColor))
                    {
                        g.FillEllipse(ledBrush, camX + 13, camY + 2, 6, 6);
                    }
                    if (isLive)
                    {
                        using (Pen haloPen = new Pen(Color.FromArgb(100, 48, 209, 88), 1.5f))
                        {
                            g.DrawEllipse(haloPen, camX + 11, camY, 10, 10);
                        }
                    }

                    // 3. Render State-Specific Content
                    if (currentState == IslandState.ExpandedTools)
                    {
                        // Minus Button
                        DrawCompactCircleButton(g, rectMinus, "—", hoveredButton == 1, pressedButton == 1);

                        // Zoom Badge
                        string zoomText = currentZoomPercent + "%";
                        using (Font font = new Font("Segoe UI", 9.5f, FontStyle.Bold))
                        {
                            Color textColor = (hoveredButton == 6) ? Color.White : Color.FromArgb(240, 240, 245);
                            TextRenderer.DrawText(g, zoomText, font, rectZoomBadge, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        }

                        // Plus Button
                        DrawCompactCircleButton(g, rectPlus, "+", hoveredButton == 2, pressedButton == 2);

                        // Mode Segment Pill
                        string modeSymbol = (currentMode == ViewMode.Lens) ? "🔍 Lens" : "⛶ Full";
                        DrawCompactPillButton(g, rectMode, modeSymbol, hoveredButton == 3, isPrimary: (currentMode == ViewMode.Lens));

                        // Eyedropper Color Picker (🎨)
                        DrawCompactPillButton(g, rectColor, "🎨", hoveredButton == 7, isPrimary: false);

                        // Clipboard Drawer Toggle Button (📋)
                        DrawCompactPillButton(g, rectClip, "📋", hoveredButton == 4, isPrimary: false);

                        // Settings Button (⚙)
                        DrawCompactPillButton(g, rectSettings, "⚙", hoveredButton == 8, isPrimary: false);

                        // Close / Reset Button (✕)
                        DrawCompactCircleButton(g, rectClose, "✕", hoveredButton == 5, pressedButton == 5, isClose: true);
                    }
                    else if (currentState == IslandState.ColorToast)
                    {
                        // Color Eyedropper Toast Banner
                        using (Font textFont = new Font("Segoe UI", 9f, FontStyle.Bold))
                        using (Font subFont = new Font("Segoe UI", 8f, FontStyle.Regular))
                        {
                            // Color Swatch Circle
                            Rectangle swatchRect = new Rectangle(36, 12, 20, 20);
                            using (SolidBrush sb = new SolidBrush(latestColorRgb))
                            {
                                g.FillEllipse(sb, swatchRect);
                            }
                            using (Pen sp = new Pen(Color.FromArgb(180, 255, 255, 255), 1.5f))
                            {
                                g.DrawEllipse(sp, swatchRect);
                            }

                            Rectangle toastTextRect = new Rectangle(64, 0, w - 160, h);
                            Rectangle toastMetaRect = new Rectangle(w - 95, 0, 85, h);

                            TextRenderer.DrawText(g, "Color Copied: " + latestColorHex, textFont, toastTextRect, Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                            string rgbText = string.Format("({0},{1},{2})", latestColorRgb.R, latestColorRgb.G, latestColorRgb.B);
                            TextRenderer.DrawText(g, rgbText, subFont, toastMetaRect, Color.FromArgb(160, 165, 180), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                        }
                    }
                    else if (currentState == IslandState.ClipboardToast)
                    {
                        // Dynamic Island Toast Banner (e.g. 📋 Copied: "Snippet...")
                        using (Font iconFont = new Font("Segoe UI", 9.5f, FontStyle.Regular))
                        using (Font textFont = new Font("Segoe UI", 9f, FontStyle.Bold))
                        using (Font subFont = new Font("Segoe UI", 8f, FontStyle.Regular))
                        {
                            Rectangle toastIconRect = new Rectangle(34, 0, 22, h);
                            Rectangle toastTextRect = new Rectangle(58, 0, w - 150, h);
                            Rectangle toastMetaRect = new Rectangle(w - 90, 0, 80, h);

                            TextRenderer.DrawText(g, "📋", iconFont, toastIconRect, Color.FromArgb(75, 142, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                            TextRenderer.DrawText(g, latestClipboardSnippet, textFont, toastTextRect, Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                            TextRenderer.DrawText(g, latestClipboardMeta, subFont, toastMetaRect, Color.FromArgb(150, 155, 170), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                        }
                    }
                    else if (currentState == IslandState.ClipboardDrawer)
                    {
                        // Header
                        using (Font titleFont = new Font("Segoe UI", 9f, FontStyle.Bold))
                        {
                            Rectangle titleRect = new Rectangle(34, 10, 160, 24);
                            TextRenderer.DrawText(g, "📋 Clipboard History", titleFont, titleRect, Color.FromArgb(75, 142, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                        }
                        DrawCompactCircleButton(g, rectClose, "✕", hoveredButton == 5, pressedButton == 5, isClose: true);

                        // List of clips
                        using (Font itemFont = new Font("Segoe UI", 8.5f, FontStyle.Regular))
                        {
                            for (int i = 0; i < rectHistoryItems.Count; i++)
                            {
                                Rectangle rItem = rectHistoryItems[i];
                                bool isItemHovered = (hoveredButton == 10 + i);

                                using (GraphicsPath pItem = CreateRoundedRectangle(rItem, 8))
                                {
                                    Color itemBg = isItemHovered ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(20, 255, 255, 255);
                                    using (SolidBrush b = new SolidBrush(itemBg)) g.FillPath(b, pItem);
                                    if (isItemHovered)
                                    {
                                        using (Pen p = new Pen(Color.FromArgb(80, 255, 255, 255), 1f)) g.DrawPath(p, pItem);
                                    }
                                }

                                string clipText = (i < clipboardHistory.Count) ? clipboardHistory[i] : "";
                                Rectangle textRect = new Rectangle(rItem.X + 10, rItem.Y, rItem.Width - 20, rItem.Height);
                                TextRenderer.DrawText(g, clipText, itemFont, textRect, Color.FromArgb(235, 235, 240), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                            }
                        }
                    }
                    else // IdleCollapsed (NO "Island Ready" text!)
                    {
                        // Minimalist Apple Hardware Pill: pure black with camera dot
                        if (currentZoomPercent > 100)
                        {
                            string status = currentZoomPercent + "% Active";
                            using (Font font = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                            {
                                TextRenderer.DrawText(g, status, font, rectZoomBadge, Color.FromArgb(48, 209, 88), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                            }
                        }
                    }
                }

                PremultiplyAlpha(bmp);
                ApplyBitmapToLayeredWindow(bmp);
            }
        }

        private void DrawCompactCircleButton(Graphics g, Rectangle r, string symbol, bool isHovered, bool isPressed, bool isClose = false)
        {
            if (r.Width <= 0 || r.Height <= 0) return;

            int alpha = isPressed ? 75 : (isHovered ? 50 : 25);
            Color fill = (isClose && isHovered) ? Color.FromArgb(90, 255, 95, 86) : Color.FromArgb(alpha, 255, 255, 255);

            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillEllipse(b, r);
            }
            if (isHovered)
            {
                Color border = (isClose) ? Color.FromArgb(170, 255, 95, 86) : Color.FromArgb(80, 255, 255, 255);
                using (Pen p = new Pen(border, 1f))
                {
                    g.DrawEllipse(p, r);
                }
            }

            Color text = (isClose && isHovered) ? Color.FromArgb(255, 200, 195) : (isHovered ? Color.White : Color.FromArgb(225, 225, 230));
            using (Font f = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, symbol, f, r, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawCompactPillButton(Graphics g, Rectangle r, string text, bool isHovered, bool isPrimary)
        {
            if (r.Width <= 0 || r.Height <= 0) return;

            using (GraphicsPath path = CreateRoundedRectangle(r, 10))
            {
                Color fill = isPrimary ? Color.FromArgb(190, 75, 142, 255) : (isHovered ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(25, 255, 255, 255));
                using (SolidBrush b = new SolidBrush(fill))
                {
                    g.FillPath(b, path);
                }
                if (isHovered || isPrimary)
                {
                    Color border = isPrimary ? Color.FromArgb(230, 120, 180, 255) : Color.FromArgb(70, 255, 255, 255);
                    using (Pen p = new Pen(border, 1f))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            Color textColor = isPrimary ? Color.White : (isHovered ? Color.White : Color.FromArgb(210, 215, 225));
            using (Font f = new Font("Segoe UI", 8.5f, isPrimary ? FontStyle.Bold : FontStyle.Regular))
            {
                TextRenderer.DrawText(g, text, f, r, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private GraphicsPath CreateNotchPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;

            path.AddLine(rect.Left, rect.Top, rect.Right, rect.Top);
            path.AddLine(rect.Right, rect.Top, rect.Right, rect.Bottom - radius);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddLine(rect.Right - radius, rect.Bottom, rect.Left + radius, rect.Bottom);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.AddLine(rect.Left, rect.Bottom - radius, rect.Left, rect.Top);

            path.CloseFigure();
            return path;
        }

        private GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void PremultiplyAlpha(Bitmap bmp)
        {
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int bytes = Math.Abs(data.Stride) * bmp.Height;
            byte[] buffer = new byte[bytes];
            Marshal.Copy(data.Scan0, buffer, 0, bytes);

            for (int i = 0; i < bytes; i += 4)
            {
                byte b = buffer[i];
                byte g = buffer[i + 1];
                byte r = buffer[i + 2];
                byte a = buffer[i + 3];

                if (a != 255)
                {
                    buffer[i] = (byte)((b * a) / 255);
                    buffer[i + 1] = (byte)((g * a) / 255);
                    buffer[i + 2] = (byte)((r * a) / 255);
                }
            }

            Marshal.Copy(buffer, 0, data.Scan0, bytes);
            bmp.UnlockBits(data);
        }

        private void ApplyBitmapToLayeredWindow(Bitmap bmp)
        {
            IntPtr screenDC = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr memDC = NativeMethods.CreateCompatibleDC(screenDC);
            IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr oldBitmap = NativeMethods.SelectObject(memDC, hBitmap);

            try
            {
                NativeMethods.POINT ptDst = new NativeMethods.POINT { x = this.Left, y = this.Top };
                NativeMethods.SIZE size = new NativeMethods.SIZE { cx = bmp.Width, cy = bmp.Height };
                NativeMethods.POINT ptSrc = new NativeMethods.POINT { x = 0, y = 0 };

                NativeMethods.BLENDFUNCTION blend = new NativeMethods.BLENDFUNCTION
                {
                    BlendOp = NativeMethods.AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = NativeMethods.AC_SRC_ALPHA
                };

                NativeMethods.UpdateLayeredWindow(this.Handle, screenDC, ref ptDst, ref size, memDC, ref ptSrc, 0, ref blend, NativeMethods.ULW_ALPHA);
            }
            finally
            {
                NativeMethods.SelectObject(memDC, oldBitmap);
                NativeMethods.DeleteObject(hBitmap);
                NativeMethods.DeleteDC(memDC);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);
            }
        }
        #endregion

        #region Clipboard Listener & Eyedropper Color Picker
        private void ProcessClipboardUpdate()
        {
            if (!ClipboardToastEnabled) return;

            try
            {
                if (Clipboard.ContainsText())
                {
                    string raw = Clipboard.GetText();
                    if (string.IsNullOrEmpty(raw)) return;

                    string clean = raw.Trim().Replace("\r\n", " ").Replace("\n", " ");
                    latestClipboardSnippet = (clean.Length > 36) ? clean.Substring(0, 36) + "..." : clean;
                    latestClipboardMeta = raw.Length + " ch";

                    // Update History (keep up to 5 unique clips)
                    clipboardHistory.Remove(clean);
                    clipboardHistory.Insert(0, clean);
                    if (clipboardHistory.Count > 5) clipboardHistory.RemoveAt(5);

                    // Morph Dynamic Island into Toast Banner
                    SetIslandTarget(TOAST_WIDTH, TOAST_HEIGHT, IslandState.ClipboardToast);
                    toastTimer.Stop();
                    toastTimer.Start();
                }
            }
            catch
            {
                // Clipboard in use by another app, safely ignore
            }
        }

        public void StartColorPicker()
        {
            if (eyedropperOverlay != null && !eyedropperOverlay.IsDisposed)
            {
                eyedropperOverlay.Close();
                eyedropperOverlay = null;
            }

            eyedropperOverlay = new EyedropperOverlay(this);
            eyedropperOverlay.Show();
        }

        public void NotifyColorPicked(string hex, Color c)
        {
            latestColorHex = hex;
            latestColorRgb = c;

            // Morph Dynamic Island into Color Toast Banner!
            SetIslandTarget(TOAST_WIDTH, TOAST_HEIGHT, IslandState.ColorToast);
            toastTimer.Stop();
            toastTimer.Start();
        }

        public void ToggleClipboardDrawer()
        {
            if (currentState == IslandState.ClipboardDrawer)
            {
                SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
            }
            else
            {
                SetIslandTarget(DRAWER_WIDTH, DRAWER_HEIGHT, IslandState.ClipboardDrawer);
            }
        }

        public void OpenSettingsDialog()
        {
            using (var dlg = new SettingsDialog(this))
            {
                dlg.ShowDialog();
            }
        }
        #endregion

        #region Mouse Handling & Interactivity
        private void AppleNotchBar_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (currentState == IslandState.IdleCollapsed)
                {
                    SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                    return;
                }

                if (currentState == IslandState.ExpandedTools)
                {
                    if (rectMinus.Contains(e.Location)) { pressedButton = 1; RedrawNotch(); return; }
                    if (rectPlus.Contains(e.Location)) { pressedButton = 2; RedrawNotch(); return; }
                    if (rectMode.Contains(e.Location)) { pressedButton = 3; RedrawNotch(); return; }
                    if (rectClip.Contains(e.Location)) { pressedButton = 4; RedrawNotch(); return; }
                    if (rectClose.Contains(e.Location)) { pressedButton = 5; RedrawNotch(); return; }
                    if (rectZoomBadge.Contains(e.Location)) { pressedButton = 6; RedrawNotch(); return; }
                    if (rectColor.Contains(e.Location)) { pressedButton = 7; RedrawNotch(); return; }
                    if (rectSettings.Contains(e.Location)) { pressedButton = 8; RedrawNotch(); return; }
                }
                else if (currentState == IslandState.ClipboardToast)
                {
                    ToggleClipboardDrawer();
                    return;
                }
                else if (currentState == IslandState.ColorToast)
                {
                    SetIslandTarget(IDLE_WIDTH, IDLE_HEIGHT, IslandState.IdleCollapsed);
                    return;
                }
                else if (currentState == IslandState.ClipboardDrawer)
                {
                    if (rectClose.Contains(e.Location)) { pressedButton = 5; RedrawNotch(); return; }
                    for (int i = 0; i < rectHistoryItems.Count; i++)
                    {
                        if (rectHistoryItems[i].Contains(e.Location))
                        {
                            pressedButton = 10 + i;
                            RedrawNotch();
                            return;
                        }
                    }
                }

                // Drag the island smoothly
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(this.Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
            }
            else if (e.Button == MouseButtons.Right)
            {
                SetZoom(100);
            }
        }

        private void AppleNotchBar_MouseUp(object sender, MouseEventArgs e)
        {
            if (pressedButton != 0)
            {
                if (pressedButton == 1 && rectMinus.Contains(e.Location)) ZoomOut();
                else if (pressedButton == 2 && rectPlus.Contains(e.Location)) ZoomIn();
                else if (pressedButton == 3 && rectMode.Contains(e.Location)) ToggleMode();
                else if (pressedButton == 4 && rectClip.Contains(e.Location)) ToggleClipboardDrawer();
                else if (pressedButton == 7 && rectColor.Contains(e.Location)) StartColorPicker();
                else if (pressedButton == 8 && rectSettings.Contains(e.Location)) OpenSettingsDialog();
                else if (pressedButton == 5 && rectClose.Contains(e.Location))
                {
                    if (currentState == IslandState.ClipboardDrawer)
                    {
                        SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                    }
                    else
                    {
                        SetZoom(100);
                        SetIslandTarget(IDLE_WIDTH, IDLE_HEIGHT, IslandState.IdleCollapsed);
                    }
                }
                else if (pressedButton == 6 && rectZoomBadge.Contains(e.Location))
                {
                    if (currentZoomPercent == 100) SetZoom(125);
                    else if (currentZoomPercent == 125) SetZoom(150);
                    else if (currentZoomPercent == 150) SetZoom(200);
                    else if (currentZoomPercent == 200) SetZoom(300);
                    else SetZoom(100);
                }
                else if (pressedButton >= 10)
                {
                    int itemIdx = pressedButton - 10;
                    if (itemIdx < clipboardHistory.Count)
                    {
                        try { Clipboard.SetText(clipboardHistory[itemIdx]); } catch { }
                        ToggleClipboardDrawer();
                    }
                }

                pressedButton = 0;
                RedrawNotch();
            }

            // Magnetic snap to top bezel if within 50px
            if (this.Top < 50)
            {
                this.Top = 0;
                RedrawNotch();
            }
        }

        private void AppleNotchBar_MouseMove(object sender, MouseEventArgs e)
        {
            int prevHover = hoveredButton;
            hoveredButton = 0;

            if (currentState == IslandState.ExpandedTools)
            {
                if (rectMinus.Contains(e.Location)) hoveredButton = 1;
                else if (rectPlus.Contains(e.Location)) hoveredButton = 2;
                else if (rectMode.Contains(e.Location)) hoveredButton = 3;
                else if (rectColor.Contains(e.Location)) hoveredButton = 7;
                else if (rectClip.Contains(e.Location)) hoveredButton = 4;
                else if (rectSettings.Contains(e.Location)) hoveredButton = 8;
                else if (rectClose.Contains(e.Location)) hoveredButton = 5;
                else if (rectZoomBadge.Contains(e.Location)) hoveredButton = 6;
            }
            else if (currentState == IslandState.ClipboardDrawer)
            {
                if (rectClose.Contains(e.Location)) hoveredButton = 5;
                for (int i = 0; i < rectHistoryItems.Count; i++)
                {
                    if (rectHistoryItems[i].Contains(e.Location)) { hoveredButton = 10 + i; break; }
                }
            }

            if (prevHover != hoveredButton)
            {
                RedrawNotch();
            }
        }

        private void AppleNotchBar_MouseWheel(object sender, MouseEventArgs e)
        {
            if (e.Delta > 0) ZoomIn();
            else if (e.Delta < 0) ZoomOut();
        }
        #endregion

        #region Zoom Engine & View Modes
        private static readonly int[] ZoomSteps = new int[] { 100, 125, 150, 200, 250, 300, 400, 500 };

        public void ZoomIn()
        {
            for (int i = 0; i < ZoomSteps.Length; i++)
            {
                if (ZoomSteps[i] > currentZoomPercent)
                {
                    SetZoom(ZoomSteps[i]);
                    return;
                }
            }
            SetZoom(500);
        }

        public void ZoomOut()
        {
            for (int i = ZoomSteps.Length - 1; i >= 0; i--)
            {
                if (ZoomSteps[i] < currentZoomPercent)
                {
                    SetZoom(ZoomSteps[i]);
                    return;
                }
            }
            SetZoom(100);
        }

        public void ToggleMode()
        {
            currentMode = (currentMode == ViewMode.Lens) ? ViewMode.Fullscreen : ViewMode.Lens;
            if (currentZoomPercent == 100)
            {
                SetZoom(125);
            }
            else
            {
                ApplyZoomState();
                RedrawNotch();
            }
        }

        public void SetMode(ViewMode mode)
        {
            currentMode = mode;
            if (currentZoomPercent > 100)
            {
                ApplyZoomState();
            }
            RedrawNotch();
        }

        public void SetZoom(int percent)
        {
            currentZoomPercent = Math.Max(100, Math.Min(800, percent));
            if (currentZoomPercent > 100)
            {
                SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
            }

            ApplyZoomState();
            RedrawNotch();
        }

        private void ApplyZoomState()
        {
            if (currentZoomPercent == 100)
            {
                if (zoomOverlay != null) { zoomOverlay.Close(); zoomOverlay = null; }
                if (lensOverlay != null) { lensOverlay.Close(); lensOverlay = null; }
                return;
            }

            float factor = currentZoomPercent / 100.0f;

            if (currentMode == ViewMode.Fullscreen)
            {
                if (lensOverlay != null) { lensOverlay.Close(); lensOverlay = null; }

                if (zoomOverlay == null || zoomOverlay.IsDisposed)
                {
                    zoomOverlay = new FullscreenZoomOverlay(factor, this);
                    zoomOverlay.Show();
                    this.BringToFront();
                }
                else
                {
                    zoomOverlay.UpdateZoomFactor(factor);
                }
            }
            else // Lens Mode
            {
                if (zoomOverlay != null) { zoomOverlay.Close(); zoomOverlay = null; }

                if (lensOverlay == null || lensOverlay.IsDisposed)
                {
                    lensOverlay = new FloatingLensOverlay(factor, this);
                    lensOverlay.Show();
                    this.BringToFront();
                }
                else
                {
                    lensOverlay.UpdateZoomFactor(factor);
                }
            }
        }
        #endregion

        #region Conflict-Free Global Shortcuts (Ctrl + Alt + ...)
        private void RegisterShortcuts()
        {
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_TOGGLE, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Z);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_LENS, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.L);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_COLOR, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.X);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_SETTINGS, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.S);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMIN_PLUS, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Oemplus);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMIN_NUMPAD, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Add);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMIN_UP, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Up);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMOUT_MINUS, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.OemMinus);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMOUT_NUMPAD, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Subtract);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_ZOOMOUT_DOWN, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.Down);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_RESET, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.D0);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_MODE, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.M);
            NativeMethods.RegisterHotKey(this.Handle, HOTKEY_CLIP_DRAWER, NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT, (int)Keys.C);
        }

        private void UnregisterShortcuts()
        {
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_TOGGLE);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_LENS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_COLOR);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_SETTINGS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMIN_PLUS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMIN_NUMPAD);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMIN_UP);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMOUT_MINUS);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMOUT_NUMPAD);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_ZOOMOUT_DOWN);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_RESET);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_MODE);
            NativeMethods.UnregisterHotKey(this.Handle, HOTKEY_CLIP_DRAWER);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_CLIPBOARDUPDATE)
            {
                ProcessClipboardUpdate();
            }
            else if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                switch (id)
                {
                    case HOTKEY_TOGGLE:
                        currentMode = ViewMode.Fullscreen;
                        if (currentZoomPercent == 100) SetZoom(125);
                        else SetZoom(100);
                        break;
                    case HOTKEY_LENS:
                        currentMode = ViewMode.Lens;
                        if (currentZoomPercent == 100) SetZoom(125);
                        else SetZoom(100);
                        break;
                    case HOTKEY_COLOR:
                        StartColorPicker();
                        break;
                    case HOTKEY_SETTINGS:
                        OpenSettingsDialog();
                        break;
                    case HOTKEY_ZOOMIN_PLUS:
                    case HOTKEY_ZOOMIN_NUMPAD:
                    case HOTKEY_ZOOMIN_UP:
                        ZoomIn();
                        break;
                    case HOTKEY_ZOOMOUT_MINUS:
                    case HOTKEY_ZOOMOUT_NUMPAD:
                    case HOTKEY_ZOOMOUT_DOWN:
                        ZoomOut();
                        break;
                    case HOTKEY_RESET:
                        SetZoom(100);
                        SetIslandTarget(IDLE_WIDTH, IDLE_HEIGHT, IslandState.IdleCollapsed);
                        break;
                    case HOTKEY_MODE:
                        ToggleMode();
                        break;
                    case HOTKEY_CLIP_DRAWER:
                        ToggleClipboardDrawer();
                        break;
                }
            }
            base.WndProc(ref m);
        }
        #endregion

        #region System Tray Setup
        private void SetupTray()
        {
            trayIcon = new NotifyIcon
            {
                Text = "Windows Dynamic Island Power Utility",
                Visible = true
            };

            Bitmap iconBmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(iconBmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(240, 48, 209, 88)))
                {
                    g.FillEllipse(b, 2, 2, 12, 12);
                }
            }
            trayIcon.Icon = Icon.FromHandle(iconBmp.GetHicon());

            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Show Dynamic Island", (s, e) =>
            {
                SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                this.BringToFront();
            });
            menu.MenuItems.Add("Toggle Rectangular Lens (Ctrl+Alt+L)", (s, e) =>
            {
                currentMode = ViewMode.Lens;
                if (currentZoomPercent == 100) SetZoom(125); else SetZoom(100);
            });
            menu.MenuItems.Add("Toggle Fullscreen Zoom (Ctrl+Alt+Z)", (s, e) =>
            {
                currentMode = ViewMode.Fullscreen;
                if (currentZoomPercent == 100) SetZoom(125); else SetZoom(100);
            });
            menu.MenuItems.Add("Eyedropper Color Picker (Ctrl+Alt+X)", (s, e) => StartColorPicker());
            menu.MenuItems.Add("Clipboard Drawer (Ctrl+Alt+C)", (s, e) => ToggleClipboardDrawer());
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("⚙️ Settings Preferences...", (s, e) => OpenSettingsDialog());
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Exit", (s, e) => ExitApp());
            trayIcon.ContextMenu = menu;

            trayIcon.DoubleClick += (s, e) =>
            {
                SetIslandTarget(EXPANDED_WIDTH, EXPANDED_HEIGHT, IslandState.ExpandedTools);
                this.BringToFront();
                this.Activate();
            };
        }

        public void ExitApp()
        {
            UnregisterShortcuts();
            if (zoomOverlay != null) { zoomOverlay.Close(); zoomOverlay = null; }
            if (lensOverlay != null) { lensOverlay.Close(); lensOverlay = null; }
            if (eyedropperOverlay != null) { eyedropperOverlay.Close(); eyedropperOverlay = null; }
            if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); }
            Application.Exit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnregisterShortcuts();
                if (animTimer != null) animTimer.Dispose();
                if (proximityTimer != null) proximityTimer.Dispose();
                if (toastTimer != null) toastTimer.Dispose();
                if (trayIcon != null) trayIcon.Dispose();
            }
            base.Dispose(disposing);
        }
        #endregion
    }
    #endregion

    #region Fullscreen Presentation Zoom Engine (Captured 100% by Google Meet)
    public class FullscreenZoomOverlay : Form
    {
        private float zoomFactor;
        private readonly AppleNotchBar notchBar;
        private Bitmap screenCapture;
        private Rectangle screenBounds;
        private float currentSrcX;
        private float currentSrcY;
        private System.Windows.Forms.Timer panTimer;

        public FullscreenZoomOverlay(float initialZoom, AppleNotchBar parentBar)
        {
            this.zoomFactor = initialZoom;
            this.notchBar = parentBar;

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;

            screenBounds = Screen.PrimaryScreen.Bounds;
            this.Bounds = screenBounds;

            CaptureScreenWithCursor();

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            float viewW = screenBounds.Width / zoomFactor;
            float viewH = screenBounds.Height / zoomFactor;
            float maxScrollX = Math.Max(0, screenBounds.Width - viewW);
            float maxScrollY = Math.Max(0, screenBounds.Height - viewH);

            currentSrcX = ((float)(pt.x - screenBounds.Left) / (float)screenBounds.Width) * maxScrollX;
            currentSrcY = ((float)(pt.y - screenBounds.Top) / (float)screenBounds.Height) * maxScrollY;

            panTimer = new System.Windows.Forms.Timer { Interval = 16 };
            panTimer.Tick += (s, e) =>
            {
                NativeMethods.POINT p;
                NativeMethods.GetCursorPos(out p);

                float vw = screenBounds.Width / zoomFactor;
                float vh = screenBounds.Height / zoomFactor;
                float msx = Math.Max(0, screenBounds.Width - vw);
                float msy = Math.Max(0, screenBounds.Height - vh);

                float clampX = Math.Max(screenBounds.Left, Math.Min(screenBounds.Right, p.x));
                float clampY = Math.Max(screenBounds.Top, Math.Min(screenBounds.Bottom, p.y));

                float targetSrcX = ((clampX - screenBounds.Left) / (float)screenBounds.Width) * msx;
                float targetSrcY = ((clampY - screenBounds.Top) / (float)screenBounds.Height) * msy;

                float lerp = 0.45f;
                currentSrcX += (targetSrcX - currentSrcX) * lerp;
                currentSrcY += (targetSrcY - currentSrcY) * lerp;

                this.Invalidate();
            };
            panTimer.Start();

            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) notchBar.SetZoom(100);
            };
            this.MouseWheel += (s, e) =>
            {
                if (e.Delta > 0) notchBar.ZoomIn();
                else if (e.Delta < 0) notchBar.ZoomOut();
            };
            this.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Right) notchBar.SetZoom(100);
            };
        }

        public void UpdateZoomFactor(float newFactor)
        {
            this.zoomFactor = newFactor;
            this.Invalidate();
        }

        private void CaptureScreenWithCursor()
        {
            screenCapture = new Bitmap(screenBounds.Width, screenBounds.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(screenCapture))
            {
                g.CopyFromScreen(screenBounds.Left, screenBounds.Top, 0, 0, screenBounds.Size, CopyPixelOperation.SourceCopy);

                NativeMethods.CURSORINFO pci;
                pci.cbSize = Marshal.SizeOf(typeof(NativeMethods.CURSORINFO));
                if (NativeMethods.GetCursorInfo(out pci) && pci.flags == NativeMethods.CURSOR_SHOWING)
                {
                    IntPtr hdc = g.GetHdc();
                    try
                    {
                        NativeMethods.DrawIconEx(hdc, pci.ptScreenPos.x - screenBounds.Left, pci.ptScreenPos.y - screenBounds.Top, pci.hCursor, 0, 0, 0, IntPtr.Zero, NativeMethods.DI_NORMAL);
                    }
                    finally
                    {
                        g.ReleaseHdc(hdc);
                    }
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (screenCapture == null) return;

            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            float viewWidth = screenBounds.Width / zoomFactor;
            float viewHeight = screenBounds.Height / zoomFactor;

            float maxScrollX = Math.Max(0, screenBounds.Width - viewWidth);
            float maxScrollY = Math.Max(0, screenBounds.Height - viewHeight);

            float clampedSrcX = Math.Max(0, Math.Min(maxScrollX, currentSrcX));
            float clampedSrcY = Math.Max(0, Math.Min(maxScrollY, currentSrcY));

            RectangleF srcRect = new RectangleF(clampedSrcX, clampedSrcY, viewWidth, viewHeight);
            RectangleF destRect = new RectangleF(0, 0, this.Width, this.Height);

            g.DrawImage(screenCapture, destRect, srcRect, GraphicsUnit.Pixel);

            NativeMethods.POINT p;
            NativeMethods.GetCursorPos(out p);
            float cursorScreenX = (p.x - screenBounds.Left - clampedSrcX) * zoomFactor;
            float cursorScreenY = (p.y - screenBounds.Top - clampedSrcY) * zoomFactor;

            float haloX = Math.Max(20, Math.Min(this.Width - 20, cursorScreenX));
            float haloY = Math.Max(20, Math.Min(this.Height - 20, cursorScreenY));

            using (Pen haloPen = new Pen(Color.FromArgb(220, 75, 142, 255), 2.5f))
            {
                g.DrawEllipse(haloPen, haloX - 18, haloY - 18, 36, 36);
            }
            using (Pen innerPen = new Pen(Color.FromArgb(240, 48, 209, 88), 1.5f))
            {
                g.DrawEllipse(innerPen, haloX - 5, haloY - 5, 10, 10);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (panTimer != null) { panTimer.Stop(); panTimer.Dispose(); }
                if (screenCapture != null) { screenCapture.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }
    #endregion

    #region Floating Lens Mode (45% Ambient Background Focus Dimmer & Ultra-Smooth 60FPS Loupe)
    public class LensSpotlightDimmer : Form
    {
        public LensSpotlightDimmer()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.Bounds = Screen.PrimaryScreen.Bounds;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.BackColor = Color.Black;
            this.StartPosition = FormStartPosition.Manual;
            this.Location = new Point(0, 0);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 45% Pure Black Alpha Dimming (115 / 255 = ~45.1%)
            NativeMethods.SetLayeredWindowAttributes(this.Handle, 0, 115, NativeMethods.LWA_ALPHA);
            NativeMethods.SetWindowDisplayAffinity(this.Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }
    }

    public class FloatingLensOverlay : Form
    {
        private float zoomFactor;
        private readonly AppleNotchBar notchBar;
        private System.Windows.Forms.Timer refreshTimer;
        private NativeMethods.POINT currentCursor;
        private const int LENS_WIDTH = 560;
        private const int LENS_HEIGHT = 360;
        private LensSpotlightDimmer dimmer;

        // Cached GDI Resources for Zero GC Pauses & Silky 60+ FPS
        private Bitmap captureBmp;
        private Graphics captureGraphics;
        private int cachedCaptureW, cachedCaptureH;

        private readonly Pen reticlePen = new Pen(Color.FromArgb(90, 75, 142, 255), 1.2f);
        private readonly Pen centerPen = new Pen(Color.FromArgb(200, 75, 142, 255), 1.8f);
        private readonly SolidBrush dotBrush = new SolidBrush(Color.FromArgb(240, 75, 142, 255));
        private readonly Pen outerGlow = new Pen(Color.FromArgb(255, 75, 142, 255), 3.0f);
        private readonly Pen specularRim = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f);
        private readonly SolidBrush bgPill = new SolidBrush(Color.FromArgb(230, 0, 0, 0));
        private readonly Pen bPen = new Pen(Color.FromArgb(90, 255, 255, 255), 1f);
        private readonly Font badgeFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);

        public FloatingLensOverlay(float initialZoom, AppleNotchBar parentBar)
        {
            this.zoomFactor = initialZoom;
            this.notchBar = parentBar;

            this.FormBorderStyle = FormBorderStyle.None;
            this.Size = new Size(LENS_WIDTH, LENS_HEIGHT);
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;

            // Show 45% Black Dimmer Behind Lens
            dimmer = new LensSpotlightDimmer();
            dimmer.Show();

            NativeMethods.GetCursorPos(out currentCursor);
            var screen = Screen.FromPoint(new Point(currentCursor.x, currentCursor.y)).Bounds;
            int initialX = Math.Max(screen.Left, Math.Min(screen.Right - this.Width, currentCursor.x - this.Width / 2));
            int initialY = Math.Max(screen.Top, Math.Min(screen.Bottom - this.Height, currentCursor.y - this.Height / 2));
            this.Location = new Point(initialX, initialY);

            using (GraphicsPath path = CreateRoundedRectangle(new Rectangle(0, 0, this.Width, this.Height), 16))
            {
                this.Region = new Region(path);
            }

            AllocCaptureBuffer();

            refreshTimer = new System.Windows.Forms.Timer { Interval = 16 };
            refreshTimer.Tick += (s, e) =>
            {
                NativeMethods.POINT p;
                NativeMethods.GetCursorPos(out p);
                currentCursor = p;

                var sc = Screen.FromPoint(new Point(p.x, p.y)).Bounds;

                // Clamp lens window so it stays 100% inside the visible screen!
                int targetX = Math.Max(sc.Left, Math.Min(sc.Right - this.Width, p.x - this.Width / 2));
                int targetY = Math.Max(sc.Top, Math.Min(sc.Bottom - this.Height, p.y - this.Height / 2));

                NativeMethods.SetWindowPos(this.Handle, IntPtr.Zero, targetX, targetY, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

                this.Invalidate();
            };
            refreshTimer.Start();
        }

        private void AllocCaptureBuffer()
        {
            int captureW = (int)Math.Ceiling(this.Width / zoomFactor);
            int captureH = (int)Math.Ceiling(this.Height / zoomFactor);

            if (captureBmp == null || cachedCaptureW != captureW || cachedCaptureH != captureH)
            {
                if (captureGraphics != null) { captureGraphics.Dispose(); }
                if (captureBmp != null) { captureBmp.Dispose(); }

                cachedCaptureW = captureW;
                cachedCaptureH = captureH;
                captureBmp = new Bitmap(cachedCaptureW, cachedCaptureH, PixelFormat.Format32bppArgb);
                captureGraphics = Graphics.FromImage(captureBmp);
            }
        }

        private GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.SetLayeredWindowAttributes(this.Handle, 0, 255, NativeMethods.LWA_ALPHA);
            NativeMethods.SetWindowDisplayAffinity(this.Handle, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }

        public void UpdateZoomFactor(float newFactor)
        {
            this.zoomFactor = newFactor;
            AllocCaptureBuffer();
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            var screen = Screen.FromPoint(new Point(currentCursor.x, currentCursor.y)).Bounds;

            // Cursor offset relative to the lens window
            int cursorInWinX = currentCursor.x - this.Left;
            int cursorInWinY = currentCursor.y - this.Top;

            // Map cursor inside window to screen capture coordinates
            int captureX = currentCursor.x - (int)(cursorInWinX / zoomFactor);
            int captureY = currentCursor.y - (int)(cursorInWinY / zoomFactor);

            // Clamp capture rect to screen bounds so BitBlt never samples off-screen
            captureX = Math.Max(screen.Left, Math.Min(screen.Right - cachedCaptureW, captureX));
            captureY = Math.Max(screen.Top, Math.Min(screen.Bottom - cachedCaptureH, captureY));

            IntPtr screenDC = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr hdcDst = captureGraphics.GetHdc();
            try
            {
                NativeMethods.BitBlt(hdcDst, 0, 0, cachedCaptureW, cachedCaptureH, screenDC, captureX, captureY, NativeMethods.SRCCOPY);
            }
            finally
            {
                captureGraphics.ReleaseHdc(hdcDst);
            }
            NativeMethods.ReleaseDC(IntPtr.Zero, screenDC);

            // Fast, jitter-free GPU scaling
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.DrawImage(captureBmp, new Rectangle(0, 0, this.Width, this.Height));

            // Focal center point inside the lens matching the real cursor
            float fx = (currentCursor.x - captureX) * zoomFactor;
            float fy = (currentCursor.y - captureY) * zoomFactor;
            float clampedFx = Math.Max(12, Math.Min(this.Width - 12, fx));
            float clampedFy = Math.Max(12, Math.Min(this.Height - 12, fy));

            // Subtle Optical Reticle Crosshairs intersecting at the focal point
            g.DrawLine(reticlePen, 0, clampedFy, this.Width, clampedFy);
            g.DrawLine(reticlePen, clampedFx, 0, clampedFx, this.Height);

            // Central Focal Ring & Precision Dot around the focal point
            g.DrawEllipse(centerPen, clampedFx - 14, clampedFy - 14, 28, 28);
            g.FillEllipse(dotBrush, clampedFx - 2, clampedFy - 2, 4, 4);

            // Prominent, Highly Visible Double-Stroke Border Frame (Cyan Glow Rim + Pure White Specular)
            using (GraphicsPath outerPath = CreateRoundedRectangle(new Rectangle(1, 1, this.Width - 3, this.Height - 3), 16))
            {
                g.DrawPath(outerGlow, outerPath);
            }
            using (GraphicsPath innerPath = CreateRoundedRectangle(new Rectangle(4, 4, this.Width - 9, this.Height - 9), 14))
            {
                g.DrawPath(specularRim, innerPath);
            }

            // Floating Liquid Obsidian Info Pill (Auto-flips to top if cursor is near bottom)
            int pillY = (clampedFy > this.Height - 50) ? 10 : (this.Height - 32);
            string infoText = string.Format("🔍 {0}%  •  {1}×{2}  •  [{3}, {4}]", (int)(zoomFactor * 100), this.Width, this.Height, currentCursor.x, currentCursor.y);
            Rectangle badgeRect = new Rectangle(this.Width / 2 - 110, pillY, 220, 22);
            using (GraphicsPath bPath = CreateRoundedRectangle(badgeRect, 10))
            {
                g.FillPath(bgPill, bPath);
                g.DrawPath(bPen, bPath);
            }

            TextRenderer.DrawText(g, infoText, badgeFont, badgeRect, Color.FromArgb(245, 245, 250), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (refreshTimer != null) { refreshTimer.Stop(); refreshTimer.Dispose(); refreshTimer = null; }
                if (dimmer != null) { dimmer.Close(); dimmer.Dispose(); dimmer = null; }
                if (captureGraphics != null) { captureGraphics.Dispose(); captureGraphics = null; }
                if (captureBmp != null) { captureBmp.Dispose(); captureBmp = null; }
                if (reticlePen != null) { reticlePen.Dispose(); }
                if (centerPen != null) { centerPen.Dispose(); }
                if (dotBrush != null) { dotBrush.Dispose(); }
                if (outerGlow != null) { outerGlow.Dispose(); }
                if (specularRim != null) { specularRim.Dispose(); }
                if (bgPill != null) { bgPill.Dispose(); }
                if (bPen != null) { bPen.Dispose(); }
                if (badgeFont != null) { badgeFont.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }
    #endregion
    #region Interactive Eyedropper Overlay (Precision Pixel Loupe & Visual Mouse Prompt)
    public class EyedropperOverlay : Form
    {
        private readonly AppleNotchBar parentNotch;
        private Bitmap screenCapture;
        private Point mousePos;
        private System.Windows.Forms.Timer moveTimer;

        public EyedropperOverlay(AppleNotchBar parent)
        {
            this.parentNotch = parent;
            this.FormBorderStyle = FormBorderStyle.None;
            this.Bounds = Screen.PrimaryScreen.Bounds;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;
            this.Cursor = Cursors.Cross;

            CaptureScreen();

            NativeMethods.POINT p;
            NativeMethods.GetCursorPos(out p);
            mousePos = new Point(p.x, p.y);

            moveTimer = new System.Windows.Forms.Timer { Interval = 16 };
            moveTimer.Tick += (s, e) =>
            {
                NativeMethods.POINT pt;
                NativeMethods.GetCursorPos(out pt);
                Point cur = new Point(pt.x, pt.y);
                if (cur != mousePos)
                {
                    mousePos = cur;
                    this.Invalidate();
                }
            };
            moveTimer.Start();

            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) this.Close();
            };

            this.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    int px = Math.Max(0, Math.Min(screenCapture.Width - 1, mousePos.X));
                    int py = Math.Max(0, Math.Min(screenCapture.Height - 1, mousePos.Y));
                    Color c = screenCapture.GetPixel(px, py);
                    string hex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);

                    try { Clipboard.SetText(hex); } catch { }
                    parentNotch.NotifyColorPicked(hex, c);
                    this.Close();
                }
                else if (e.Button == MouseButtons.Right)
                {
                    this.Close();
                }
            };
        }

        private void CaptureScreen()
        {
            screenCapture = new Bitmap(this.Width, this.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(screenCapture))
            {
                g.CopyFromScreen(0, 0, 0, 0, this.Size, CopyPixelOperation.SourceCopy);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (screenCapture == null) return;

            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            // Draw screen snapshot
            g.DrawImage(screenCapture, 0, 0);

            int x = mousePos.X;
            int y = mousePos.Y;
            int screenW = this.Width;
            int screenH = this.Height;

            int px = Math.Max(0, Math.Min(screenCapture.Width - 1, x));
            int py = Math.Max(0, Math.Min(screenCapture.Height - 1, y));
            Color currentPixel = screenCapture.GetPixel(px, py);
            string hex = string.Format("#{0:X2}{1:X2}{2:X2}", currentPixel.R, currentPixel.G, currentPixel.B);

            // 1. Pixel Grid Loupe Dimensions
            int gridPixels = 9; // 9x9 pixels
            int pixelZoom = 8;  // each pixel is 8x8 on screen
            int loupeW = gridPixels * pixelZoom; // 72x72 px
            int loupeH = loupeW;

            // Positioning: place next to cursor with smart edge flipping
            int cardW = 220;
            int cardH = 68;

            int totalW = Math.Max(loupeW, cardW);
            int totalH = loupeH + cardH + 10;

            int posX = x + 24;
            int posY = y + 24;

            if (posX + totalW > screenW - 12) posX = x - totalW - 24;
            if (posY + totalH > screenH - 12) posY = y - totalH - 24;
            if (posX < 12) posX = 12;
            if (posY < 12) posY = 12;

            // 2. Draw 9x9 Magnified Pixel Loupe
            Rectangle loupeRect = new Rectangle(posX, posY, loupeW, loupeH);
            int srcStartX = px - (gridPixels / 2);
            int srcStartY = py - (gridPixels / 2);

            for (int r = 0; r < gridPixels; r++)
            {
                for (int c = 0; c < gridPixels; c++)
                {
                    int sampleX = Math.Max(0, Math.Min(screenCapture.Width - 1, srcStartX + c));
                    int sampleY = Math.Max(0, Math.Min(screenCapture.Height - 1, srcStartY + r));
                    Color cellColor = screenCapture.GetPixel(sampleX, sampleY);

                    Rectangle cellRect = new Rectangle(posX + (c * pixelZoom), posY + (r * pixelZoom), pixelZoom, pixelZoom);
                    using (SolidBrush cb = new SolidBrush(cellColor))
                    {
                        g.FillRectangle(cb, cellRect);
                    }
                    using (Pen gridPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
                    {
                        g.DrawRectangle(gridPen, cellRect);
                    }
                }
            }

            // Loupe Border
            using (Pen lp = new Pen(Color.White, 2f))
            {
                g.DrawRectangle(lp, loupeRect);
            }

            // Center Target Pixel Highlight Box
            int centerCellX = posX + ((gridPixels / 2) * pixelZoom);
            int centerCellY = posY + ((gridPixels / 2) * pixelZoom);
            Rectangle centerRect = new Rectangle(centerCellX - 1, centerCellY - 1, pixelZoom + 2, pixelZoom + 2);
            using (Pen cp = new Pen(Color.FromArgb(255, 48, 209, 88), 2f))
            {
                g.DrawRectangle(cp, centerRect);
            }

            // 3. Floating Prompt & Color Badge Card
            Rectangle promptRect = new Rectangle(posX, posY + loupeH + 8, cardW, cardH);
            using (GraphicsPath cardPath = CreateRoundedRectangle(promptRect, 10))
            {
                // Pure #000000 Black Card Fill
                using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 0, 0, 0)))
                {
                    g.FillPath(b, cardPath);
                }
                using (Pen p = new Pen(Color.FromArgb(80, 255, 255, 255), 1.2f))
                {
                    g.DrawPath(p, cardPath);
                }
            }

            // Color Swatch Box
            Rectangle swatchRect = new Rectangle(promptRect.X + 12, promptRect.Y + 12, 28, 28);
            using (SolidBrush sb = new SolidBrush(currentPixel))
            {
                g.FillEllipse(sb, swatchRect);
            }
            using (Pen sp = new Pen(Color.White, 1.5f))
            {
                g.DrawEllipse(sp, swatchRect);
            }

            // Text: Hex & RGB
            using (Font fHex = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (Font fSub = new Font("Segoe UI", 7.5f, FontStyle.Regular))
            using (Font fTip = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, hex, fHex, new Point(promptRect.X + 48, promptRect.Y + 8), Color.White);
                string rgbStr = string.Format("RGB({0}, {1}, {2})", currentPixel.R, currentPixel.G, currentPixel.B);
                TextRenderer.DrawText(g, rgbStr, fSub, new Point(promptRect.X + 48, promptRect.Y + 28), Color.FromArgb(170, 175, 185));
                TextRenderer.DrawText(g, "🎯 Click to Pick  •  Esc to Cancel", fTip, new Point(promptRect.X + 12, promptRect.Y + 48), Color.FromArgb(255, 214, 10));
            }
        }

        private GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (moveTimer != null) { moveTimer.Stop(); moveTimer.Dispose(); }
                if (screenCapture != null) { screenCapture.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }
    #endregion

    #region Settings Dialog (Startup, Preferences, Hotkeys Guide)
    public class SettingsDialog : Form
    {
        private readonly AppleNotchBar parentNotch;
        private CheckBox chkStartup;
        private CheckBox chkAutoHide;
        private CheckBox chkClipboard;
        private Button btnSave;
        private Button btnCancel;

        public SettingsDialog(AppleNotchBar parent)
        {
            this.parentNotch = parent;

            this.Text = "Dynamic Island Preferences";
            this.Size = new Size(500, 480);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.BackColor = Color.FromArgb(18, 18, 22);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9f);

            BuildUI();
        }

        private void BuildUI()
        {
            Label lblTitle = new Label
            {
                Text = "⚙️ Dynamic Island Preferences",
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(20, 16),
                AutoSize = true
            };
            this.Controls.Add(lblTitle);

            Label lblSubtitle = new Label
            {
                Text = "macOS Dynamic Island Power Utility & Screen Loupe for Windows",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = Color.FromArgb(160, 165, 175),
                Location = new Point(22, 42),
                AutoSize = true
            };
            this.Controls.Add(lblSubtitle);

            // Group 1: System & General
            GroupBox grpGeneral = new GroupBox
            {
                Text = "System & Automation",
                Location = new Point(20, 72),
                Size = new Size(445, 130),
                ForeColor = Color.FromArgb(75, 142, 255),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };

            chkStartup = new CheckBox
            {
                Text = "Launch Dynamic Island automatically on Windows startup",
                Location = new Point(16, 24),
                Size = new Size(410, 24),
                ForeColor = Color.FromArgb(235, 235, 240),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Checked = IsStartupEnabled()
            };
            grpGeneral.Controls.Add(chkStartup);

            chkAutoHide = new CheckBox
            {
                Text = "Auto-hide notch when idle (smooth spring expansion on hover)",
                Location = new Point(16, 56),
                Size = new Size(410, 24),
                ForeColor = Color.FromArgb(235, 235, 240),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Checked = parentNotch.AutoHideEnabled
            };
            grpGeneral.Controls.Add(chkAutoHide);

            chkClipboard = new CheckBox
            {
                Text = "Show animated Dynamic Island toast on clipboard copy",
                Location = new Point(16, 88),
                Size = new Size(410, 24),
                ForeColor = Color.FromArgb(235, 235, 240),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Checked = parentNotch.ClipboardToastEnabled
            };
            grpGeneral.Controls.Add(chkClipboard);

            this.Controls.Add(grpGeneral);

            // Group 2: Shortcuts Reference
            GroupBox grpShortcuts = new GroupBox
            {
                Text = "Global Shortcuts Reference",
                Location = new Point(20, 212),
                Size = new Size(445, 165),
                ForeColor = Color.FromArgb(75, 142, 255),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };

            string[,] shortcuts = new string[,] {
                { "Ctrl + Alt + L", "Toggle Rectangular Lens Loupe" },
                { "Ctrl + Alt + Z", "Toggle Fullscreen Zoom" },
                { "Ctrl + Alt + X", "Eyedropper (Interactive Color Picker)" },
                { "Ctrl + Alt + C", "Open Clipboard History Drawer" },
                { "Ctrl + Alt + S", "Open Preferences Settings" },
                { "Ctrl + Alt + + / -", "Zoom In / Out (100 -> 125 -> 150%)" },
                { "Ctrl + Alt + 0", "Reset Zoom to Normal" }
            };

            int rowY = 22;
            for (int i = 0; i < shortcuts.GetLength(0); i++)
            {
                Label lblKey = new Label
                {
                    Text = shortcuts[i, 0],
                    Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(120, 180, 255),
                    Location = new Point(16, rowY),
                    Size = new Size(130, 18)
                };
                Label lblDesc = new Label
                {
                    Text = shortcuts[i, 1],
                    Font = new Font("Segoe UI", 8f, FontStyle.Regular),
                    ForeColor = Color.FromArgb(220, 220, 225),
                    Location = new Point(155, rowY),
                    Size = new Size(270, 18)
                };
                grpShortcuts.Controls.Add(lblKey);
                grpShortcuts.Controls.Add(lblDesc);
                rowY += 20;
            }

            this.Controls.Add(grpShortcuts);

            // Developer Credit Note
            Label lblCredit = new Label
            {
                Text = "⚡ Developed by Febin",
                Font = new Font("Segoe UI", 9f, FontStyle.Italic),
                ForeColor = Color.FromArgb(145, 150, 165),
                Location = new Point(22, 402),
                AutoSize = true
            };
            this.Controls.Add(lblCredit);

            // Action Buttons
            btnSave = new Button
            {
                Text = "Save & Apply",
                Location = new Point(245, 395),
                Size = new Size(110, 32),
                BackColor = Color.FromArgb(0, 122, 255),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) =>
            {
                SetStartup(chkStartup.Checked);
                parentNotch.AutoHideEnabled = chkAutoHide.Checked;
                parentNotch.ClipboardToastEnabled = chkClipboard.Checked;
                parentNotch.SaveSettings();
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(365, 395),
                Size = new Size(100, 32),
                BackColor = Color.FromArgb(40, 40, 48),
                ForeColor = Color.FromArgb(220, 220, 225),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular)
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnCancel);
        }

        private bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key == null) return false;
                    return (key.GetValue("PresentMagnifier") != null);
                }
            }
            catch { return false; }
        }

        private void SetStartup(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        key.SetValue("PresentMagnifier", "\"" + Application.ExecutablePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue("PresentMagnifier", false);
                    }
                }
            }
            catch { }
        }
    }
    #endregion
}
