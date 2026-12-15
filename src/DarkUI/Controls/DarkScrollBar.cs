using DarkUI.Config;
using DarkUI.Icons;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace DarkUI.Controls
{
    public class DarkScrollBar : Control
    {
        #region Event Region

        public event EventHandler<ScrollValueEventArgs> ValueChanged;

        #endregion

        #region Field Region

        private DarkScrollOrientation _scrollOrientation;

        private int _value;
        private int _minimum = 0;
        private int _maximum = 100;

        private int _viewSize;

        private Rectangle _trackArea;
        private float _viewContentRatio;

        private Rectangle _thumbArea;
        private Rectangle _upArrowArea;
        private Rectangle _downArrowArea;

        private bool _thumbHot;
        private bool _upArrowHot;
        private bool _downArrowHot;

        private bool _upArrowClicked;
        private bool _downArrowClicked;

        private bool _isScrolling;
        private int _initialValue;
        private Point _initialContact;

        private Timer _scrollTimer;

        #endregion

        #region Property Region

        [Category("Behavior")]
        [Description("The orientation type of the scrollbar.")]
        [DefaultValue(DarkScrollOrientation.Vertical)]
        public DarkScrollOrientation ScrollOrientation
        {
            get { return _scrollOrientation; }
            set
            {
                _scrollOrientation = value;
                UpdateScrollBar();
            }
        }

        [Category("Behavior")]
        [Description("The value that the scroll thumb position represents.")]
        [DefaultValue(0)]
        public int Value
        {
            get { return _value; }
            set
            {
                // When the content fits, Maximum - ViewSize is negative: never clamp below Minimum.
                var maximumValue = Math.Max(Minimum, Maximum - ViewSize);
                if (value > maximumValue)
                    value = maximumValue;

                if (value < Minimum)
                    value = Minimum;

                if (_value == value)
                    return;

                _value = value;

                UpdateThumb(true);

                if (ValueChanged != null)
                    ValueChanged(this, new ScrollValueEventArgs(Value));
            }
        }

        [Category("Behavior")]
        [Description("The lower limit value of the scrollable range.")]
        [DefaultValue(0)]
        public int Minimum
        {
            get { return _minimum; }
            set
            {
                _minimum = value;
                UpdateScrollBar();
            }
        }

        [Category("Behavior")]
        [Description("The upper limit value of the scrollable range.")]
        [DefaultValue(100)]
        public int Maximum
        {
            get { return _maximum; }
            set
            {
                _maximum = value;
                UpdateScrollBar();
            }
        }

        [Category("Behavior")]
        [Description("The view size for the scrollable area.")]
        [DefaultValue(0)]
        public int ViewSize
        {
            get { return _viewSize; }
            set
            {
                _viewSize = value;
                UpdateScrollBar();
            }
        }

        public new bool Visible
        {
            get { return base.Visible; }
            set
            {
                if (base.Visible == value)
                    return;

                base.Visible = value;
            }
        }

        // How far (in content pixels) one press / one repeat of an arrow button scrolls. 0 = about one line (the bar's own thickness).
        [Category("Behavior")]
        [Description("Content pixels scrolled per arrow-button step (0 = about one line).")]
        [DefaultValue(0)]
        public int SmallChange { get; set; }

        private int ArrowStep
        {
            get { return SmallChange > 0 ? SmallChange : Math.Max(1, Consts.ScrollSize(this)); }
        }

        #endregion

        #region Constructor Region

        public DarkScrollBar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint, true);

            SetStyle(ControlStyles.Selectable, false);

            _scrollTimer = new Timer();
            _scrollTimer.Interval = ArrowRepeatDelay;
            _scrollTimer.Tick += ScrollTimerTick;
        }

        // Arrow buttons: one step on press, then after a short delay one step per repeat interval while held.
        private const int ArrowRepeatDelay = 400;
        private const int ArrowRepeatInterval = 50;

        protected override void Dispose(bool disposing)
        {
            if (disposing && _scrollTimer != null)
            {
                _scrollTimer.Stop();
                _scrollTimer.Tick -= ScrollTimerTick;
                _scrollTimer.Dispose();
                _scrollTimer = null;
            }

            base.Dispose(disposing);
        }

        #endregion

        #region Event Handler Region

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            UpdateScrollBar();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (_thumbArea.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                _isScrolling = true;
                _initialContact = e.Location;

                if (_scrollOrientation == DarkScrollOrientation.Vertical)
                    _initialValue = _thumbArea.Top;
                else
                    _initialValue = _thumbArea.Left;

                Invalidate();
                return;
            }

            if (_upArrowArea.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                _upArrowClicked = true;
                StartArrowRepeat(-1);

                Invalidate();
                return;
            }

            if (_downArrowArea.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                _downArrowClicked = true;
                StartArrowRepeat(1);

                Invalidate();
                return;
            }

            if (_trackArea.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                // Step 1. Check if our input is at least aligned with the thumb
                if (_scrollOrientation == DarkScrollOrientation.Vertical)
                {
                    var modRect = new Rectangle(_thumbArea.Left, _trackArea.Top, _thumbArea.Width, _trackArea.Height);
                    if (!modRect.Contains(e.Location))
                        return;
                }
                else if (_scrollOrientation == DarkScrollOrientation.Horizontal)
                {
                    var modRect = new Rectangle(_trackArea.Left, _thumbArea.Top, _trackArea.Width, _thumbArea.Height);
                    if (!modRect.Contains(e.Location))
                        return;
                }

                // Step 2. Scroll to the area initially clicked.
                if (_scrollOrientation == DarkScrollOrientation.Vertical)
                {
                    var loc = e.Location.Y;
                    loc -= _upArrowArea.Bottom - 1;
                    loc -= _thumbArea.Height / 2;
                    ScrollToPhysical(loc);
                }
                else
                {
                    var loc = e.Location.X;
                    loc -= _upArrowArea.Right - 1;
                    loc -= _thumbArea.Width / 2;
                    ScrollToPhysical(loc);
                }

                // Step 3. Initiate a thumb drag.
                _isScrolling = true;
                _initialContact = e.Location;
                _thumbHot = true;

                if (_scrollOrientation == DarkScrollOrientation.Vertical)
                    _initialValue = _thumbArea.Top;
                else
                    _initialValue = _thumbArea.Left;

                Invalidate();
                return;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            _isScrolling = false;

            _upArrowClicked = false;
            _downArrowClicked = false;
            _scrollTimer?.Stop();

            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (!_isScrolling)
            {
                var thumbHot = _thumbArea.Contains(e.Location);
                if (_thumbHot != thumbHot)
                {
                    _thumbHot = thumbHot;
                    Invalidate();
                }

                var upArrowHot = _upArrowArea.Contains(e.Location);
                if (_upArrowHot != upArrowHot)
                {
                    _upArrowHot = upArrowHot;
                    Invalidate();
                }

                var downArrowHot = _downArrowArea.Contains(e.Location);
                if (_downArrowHot != downArrowHot)
                {
                    _downArrowHot = downArrowHot;
                    Invalidate();
                }
            }

            if (_isScrolling)
            {
                if (e.Button != MouseButtons.Left)
                {
                    OnMouseUp(null);
                    return;
                }

                var difference = new Point(e.Location.X - _initialContact.X, e.Location.Y - _initialContact.Y);

                if (_scrollOrientation == DarkScrollOrientation.Vertical)
                {
                    var thumbPos = (_initialValue - _trackArea.Top);
                    var newPosition = thumbPos + difference.Y;

                    ScrollToPhysical(newPosition);
                }
                else if (_scrollOrientation == DarkScrollOrientation.Horizontal)
                {
                    var thumbPos = (_initialValue - _trackArea.Left);
                    var newPosition = thumbPos + difference.X;

                    ScrollToPhysical(newPosition);
                }

                UpdateScrollBar();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);

            _thumbHot = false;
            _upArrowHot = false;
            _downArrowHot = false;

            Invalidate();
        }

        private void StartArrowRepeat(int direction)
        {
            ScrollBy(direction * ArrowStep);

            if (_scrollTimer == null)
                return;

            _scrollTimer.Stop();
            _scrollTimer.Interval = ArrowRepeatDelay;
            _scrollTimer.Start();
        }

        private void ScrollTimerTick(object sender, EventArgs e)
        {
            if (!_upArrowClicked && !_downArrowClicked)
            {
                _scrollTimer.Enabled = false;
                return;
            }

            if (_scrollTimer.Interval != ArrowRepeatInterval)
                _scrollTimer.Interval = ArrowRepeatInterval;

            if (_upArrowClicked)
                ScrollBy(-ArrowStep);
            else if (_downArrowClicked)
                ScrollBy(ArrowStep);
        }

        #endregion

        #region Method Region

        public void ScrollTo(int position)
        {
            Value = position;
        }

        public void ScrollToPhysical(int positionInPixels)
        {
            var isVert = _scrollOrientation == DarkScrollOrientation.Vertical;

            var trackAreaSize = isVert ? _trackArea.Height - _thumbArea.Height : _trackArea.Width - _thumbArea.Width;
            if (trackAreaSize <= 0)
                return;

            var positionRatio = (float)positionInPixels / (float)trackAreaSize;
            var viewScrollSize = (Maximum - ViewSize);

            var newValue = (int)(positionRatio * viewScrollSize);
            Value = newValue;
        }

        public void ScrollBy(int offset)
        {
            var newValue = Value + offset;
            ScrollTo(newValue);
        }

        public void ScrollByPhysical(int offsetInPixels)
        {
            var isVert = _scrollOrientation == DarkScrollOrientation.Vertical;

            var thumbPos = isVert ? (_thumbArea.Top - _trackArea.Top) : (_thumbArea.Left - _trackArea.Left);

            var newPosition = thumbPos - offsetInPixels;

            ScrollToPhysical(newPosition);
        }

        public void UpdateScrollBar()
        {
            var area = ClientRectangle;
            var arrow = Consts.ArrowSize(this);   // one walk up the parents, not eight

            // Arrow buttons
            if (_scrollOrientation == DarkScrollOrientation.Vertical)
            {
                _upArrowArea = new Rectangle(area.Left, area.Top, arrow, arrow);
                _downArrowArea = new Rectangle(area.Left, area.Bottom - arrow, arrow, arrow);
            }
            else if (_scrollOrientation == DarkScrollOrientation.Horizontal)
            {
                _upArrowArea = new Rectangle(area.Left, area.Top, arrow, arrow);
                _downArrowArea = new Rectangle(area.Right - arrow, area.Top, arrow, arrow);
            }

            // Track
            if (_scrollOrientation == DarkScrollOrientation.Vertical)
            {
                _trackArea = new Rectangle(area.Left, area.Top + arrow, area.Width, area.Height - (arrow * 2));
            }
            else if (_scrollOrientation == DarkScrollOrientation.Horizontal)
            {
                _trackArea = new Rectangle(area.Left + arrow, area.Top, area.Width - (arrow * 2), area.Height);
            }

            // Thumb
            UpdateThumb();

            Invalidate();
        }

        private void UpdateThumb(bool forceRefresh = false)
        {
            if (ViewSize >= Maximum)
            {
                // Everything fits: nothing to scroll, so the value goes back to the start.
                if (_value != Minimum)
                    Value = Minimum;
                return;
            }

            // Cap to maximum value
            var maximumValue = Maximum - ViewSize;
            if (Value > maximumValue)
                Value = maximumValue;

            // Calculate size ratio
            _viewContentRatio = (float)ViewSize / (float)Maximum;
            var viewAreaSize = Maximum - ViewSize;
            var positionRatio = (float)Value / (float)viewAreaSize;

            // Sizes for this window's zoom, worked out once (each is a walk up the parents)
            var thumbMin = Consts.ThumbMin(this);
            var scrollSize = Consts.ScrollSize(this);

            // Update area
            if (_scrollOrientation == DarkScrollOrientation.Vertical)
            {
                var thumbSize = (int)(_trackArea.Height * _viewContentRatio);

                if (thumbSize < thumbMin)
                    thumbSize = thumbMin;

                var trackAreaSize = _trackArea.Height - thumbSize;
                var thumbPosition = (int)(trackAreaSize * positionRatio);

                _thumbArea = new Rectangle(_trackArea.Left + 3, _trackArea.Top + thumbPosition, scrollSize - 6, thumbSize);
            }
            else if (_scrollOrientation == DarkScrollOrientation.Horizontal)
            {
                var thumbSize = (int)(_trackArea.Width * _viewContentRatio);

                if (thumbSize < thumbMin)
                    thumbSize = thumbMin;

                var trackAreaSize = _trackArea.Width - thumbSize;
                var thumbPosition = (int)(trackAreaSize * positionRatio);

                _thumbArea = new Rectangle(_trackArea.Left + thumbPosition, _trackArea.Top + 3, thumbSize, scrollSize - 6);
            }

            if (forceRefresh)
            {
                Invalidate();
                Update();
            }
        }

        #endregion

        #region Paint Region

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;

            // DEBUG: Scrollbar bg
            /*using (var b = new SolidBrush(Colors.MediumBackground))
            {
                g.FillRectangle(b, ClientRectangle);
            }*/

            // DEBUG: Arrow backgrounds
            /*using (var b = new SolidBrush(Color.White))
            {
                g.FillRectangle(b, _upArrowArea);
                g.FillRectangle(b, _downArrowArea);
            }*/

            // Arrow bitmaps come from a static cache, already rotated (never rotate a cached bitmap here: RotateFlip changes it in place).
            var isVertical = _scrollOrientation == DarkScrollOrientation.Vertical;

            // Up arrow
            var upState = _upArrowHot ? ArrowIconCache.Hot : ArrowIconCache.Standard;

            if (_upArrowClicked)
                upState = ArrowIconCache.Clicked;

            if (!Enabled)
                upState = ArrowIconCache.Disabled;

            var upIcon = ArrowIconCache.Large(upState, isVertical ? ArrowIconCache.Up : ArrowIconCache.Left);

            g.DrawImageUnscaled(upIcon,
                                _upArrowArea.Left + (_upArrowArea.Width / 2) - (upIcon.Width / 2),
                                _upArrowArea.Top + (_upArrowArea.Height / 2) - (upIcon.Height / 2));

            // Down arrow
            var downState = _downArrowHot ? ArrowIconCache.Hot : ArrowIconCache.Standard;

            if (_downArrowClicked)
                downState = ArrowIconCache.Clicked;

            if (!Enabled)
                downState = ArrowIconCache.Disabled;

            var downIcon = ArrowIconCache.Large(downState, isVertical ? ArrowIconCache.Down : ArrowIconCache.Right);

            g.DrawImageUnscaled(downIcon,
                                _downArrowArea.Left + (_downArrowArea.Width / 2) - (downIcon.Width / 2),
                                _downArrowArea.Top + (_downArrowArea.Height / 2) - (downIcon.Height / 2));

            // Draw thumb
            if (Enabled)
            {
                var scrollColor = _thumbHot ? Colors.GreyHighlight : Colors.GreySelection;

                if (_isScrolling)
                    scrollColor = Colors.ActiveControl;

                using (var b = new SolidBrush(scrollColor))
                {
                    g.FillRectangle(b, _thumbArea);
                }
            }
        }

        #endregion
    }

    // The ScrollIcons resource getters build a NEW Bitmap on every call, so painting straight from them leaks GDI handles
    // (until the finalizer runs). These are built once, already rotated, and live for the whole process: callers must
    // neither dispose nor RotateFlip them.
    internal static class ArrowIconCache
    {
        public const int Standard = 0, Hot = 1, Clicked = 2, Disabled = 3;
        public const int Down = 0, Up = 1, Left = 2, Right = 3;

        private static readonly Bitmap[,] _large = new Bitmap[4, 4];
        private static readonly Bitmap[,] _small = new Bitmap[3, 2];

        // The 7 px scroll arrows (scroll bars, combo box). The resource image points down.
        public static Bitmap Large(int state, int direction)
        {
            var bmp = _large[state, direction];
            if (bmp != null)
                return bmp;

            switch (state)
            {
                case Hot: bmp = ScrollIcons.scrollbar_arrow_hot; break;
                case Clicked: bmp = ScrollIcons.scrollbar_arrow_clicked; break;
                case Disabled: bmp = ScrollIcons.scrollbar_arrow_disabled; break;
                default: bmp = ScrollIcons.scrollbar_arrow_standard; break;
            }

            Rotate(bmp, direction);
            _large[state, direction] = bmp;
            return bmp;
        }

        // The small up/down arrows (numeric up-down). Only Down and Up; Standard, Hot and Clicked.
        public static Bitmap Small(int state, int direction)
        {
            if (state > Clicked) state = Standard;
            if (direction > Up) direction = Down;

            var bmp = _small[state, direction];
            if (bmp != null)
                return bmp;

            switch (state)
            {
                case Hot: bmp = ScrollIcons.scrollbar_arrow_small_hot; break;
                case Clicked: bmp = ScrollIcons.scrollbar_arrow_small_clicked; break;
                default: bmp = ScrollIcons.scrollbar_arrow_small_standard; break;
            }

            Rotate(bmp, direction);
            _small[state, direction] = bmp;
            return bmp;
        }

        private static void Rotate(Bitmap bmp, int direction)
        {
            switch (direction)
            {
                case Up: bmp.RotateFlip(RotateFlipType.RotateNoneFlipY); break;
                case Left: bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                case Right: bmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
            }
        }
    }
}
