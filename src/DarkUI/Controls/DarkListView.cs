using DarkUI.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DarkUI.Controls
{
    public class DarkListView : DarkScrollView
    {
        #region Event Region

        public event EventHandler SelectedIndicesChanged;

        #endregion

        #region Field Region

        private int _itemHeight = 20;
        private bool _multiSelect;

        private readonly int _iconSize = 16;

        private ObservableCollection<DarkListItem> _items;
        private List<int> _selectedIndices;
        private int _anchoredItemStart = -1;
        private int _anchoredItemEnd = -1;

        // The items whose TextChanged we are hooked to. ObservableCollection.Clear() raises Reset WITHOUT the old items,
        // so this is how they get unhooked.
        private readonly List<DarkListItem> _hooked = new List<DarkListItem>();

        // Set while SetItems refills the collection, so the per-item CollectionChanged work is skipped.
        private bool _bulkUpdating;

        // Row text: one shared format, and one font per style (built from the control font, rebuilt when it changes).
        private static readonly StringFormat _rowFormat = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };

        private readonly Dictionary<FontStyle, Font> _styledFonts = new Dictionary<FontStyle, Font>();
        private Font _styledFontsBase;

        #endregion

        #region Property Region

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ObservableCollection<DarkListItem> Items
        {
            get { return _items; }
            set
            {
                if (_items != null)
                    _items.CollectionChanged -= Items_CollectionChanged;

                UnhookAll();

                _items = value ?? new ObservableCollection<DarkListItem>();

                _items.CollectionChanged += Items_CollectionChanged;

                HookAll();
                ResetAnchors();

                if (_selectedIndices != null && _selectedIndices.Count > 0)
                {
                    _selectedIndices.Clear();
                    SelectedIndicesChanged?.Invoke(this, null);
                }

                UpdateListBox();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<int> SelectedIndices
        {
            get { return _selectedIndices; }
        }

        [Category("Appearance")]
        [Description("Determines the height of the individual list view items.")]
        [DefaultValue(20)]
        public int ItemHeight
        {
            get { return _itemHeight; }
            set
            {
                _itemHeight = value;
                WheelContentPixels = value * 7 / 2;   // a notch of the wheel moves 3.5 rows, whatever the length of the list
                _vScrollBar.SmallChange = Math.Max(1, value);   // an arrow-button step moves one row
                UpdateListBox();
            }
        }

        [Category("Behaviour")]
        [Description("Determines whether multiple list view items can be selected at once.")]
        [DefaultValue(false)]
        public bool MultiSelect
        {
            get { return _multiSelect; }
            set { _multiSelect = value; }
        }

        [Category("Appearance")]
        [Description("Determines whether icons are rendered with the list items.")]
        [DefaultValue(false)]
        public bool ShowIcons { get; set; }

        #endregion

        #region Constructor Region

        public DarkListView()
        {
            _selectedIndices = new List<int>();
            Items = new ObservableCollection<DarkListItem>();
            _vScrollBar.SmallChange = _itemHeight;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnhookAll();
                DisposeStyledFonts();
            }

            base.Dispose(disposing);
        }

        #endregion

        #region Event Handler Region

        private void Items_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (_bulkUpdating)
                return;

            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                // Clear(): the event carries no old items, so unhook from our own record, then hook whatever is there now.
                UnhookAll();
                HookAll();
                ResetAnchors();
                PruneSelection();
                UpdateListBox();
                Invalidate();
                return;
            }

            var newCount = e.NewItems != null ? e.NewItems.Count : 0;
            var appendOnly = e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex >= _items.Count - newCount;

            if (e.OldItems != null)
            {
                foreach (DarkListItem item in e.OldItems)
                {
                    item.TextChanged -= Item_TextChanged;
                    _hooked.Remove(item);
                }
            }

            var newRight = 0;

            if (e.NewItems != null)
            {
                // Widths only matter when the list can scroll sideways; otherwise skip the Graphics and MeasureString entirely.
                var g = MeasuresWidths && newCount > 0 ? CreateGraphics() : null;
                try
                {
                    foreach (DarkListItem item in e.NewItems)
                    {
                        item.TextChanged += Item_TextChanged;
                        _hooked.Add(item);
                        UpdateItemSize(item, g);
                    }
                }
                finally
                {
                    g?.Dispose();
                }
            }

            // Re-number the rows from the first one that moved
            var start = int.MaxValue;
            if (e.NewItems != null && e.NewStartingIndex >= 0) start = Math.Min(start, e.NewStartingIndex);
            if (e.OldItems != null && e.OldStartingIndex >= 0) start = Math.Min(start, e.OldStartingIndex);
            if (start == int.MaxValue) start = 0;

            for (var i = start; i < _items.Count; i++)
            {
                var item = _items[i];
                UpdateItemPosition(item, i);
                if (appendOnly && item.Area.Right + 1 > newRight)
                    newRight = item.Area.Right + 1;
            }

            if (!appendOnly)
            {
                // Rows were removed, replaced or moved: the anchors may now point past the end (Up/Down would crash) or at other rows.
                ResetAnchors();
                PruneSelection();
                UpdateContentSize();
            }
            else
            {
                // Appending: the widest row can only grow, so no need to walk every item again.
                var width = Math.Max(ContentSize.Width, newRight);
                var height = _items.Count * ItemHeight;

                if (ContentSize.Width != width || ContentSize.Height != height)
                    ContentSize = new Size(width, height);
            }

            Invalidate();
        }

        private void Item_TextChanged(object sender, EventArgs e)
        {
            var item = (DarkListItem)sender;

            // No horizontal scrolling: widths don't matter, just repaint.
            if (!MeasuresWidths)
            {
                Invalidate();
                return;
            }

            UpdateItemSize(item);
            UpdateContentSize(item);
            Invalidate();
        }

        protected override void OnHorizontalScrollChanged()
        {
            base.OnHorizontalScrollChanged();

            // Widths were skipped while horizontal scrolling was off; measure them now.
            if (HorizontalScroll && _items != null)
                UpdateListBox();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);

            DisposeStyledFonts();

            if (_items != null)
                UpdateListBox();

            Invalidate();
        }

        // The row the last mouse press landed on (-1 when it was below the rows or not a left/right press): lets a double-click tell a row from empty space.
        public int LastDownIndex { get; private set; } = -1;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            LastDownIndex = -1;

            if (Items.Count == 0 || ItemHeight <= 0)
                return;

            if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)
                return;

            // The row under the mouse, straight from its position in the content
            var x = e.X + Viewport.Left;
            var y = e.Y + Viewport.Top;
            var width = Math.Max(ContentSize.Width, Viewport.Width);

            if (y < 0 || x < 0 || x >= width)
                return;

            var i = y / ItemHeight;

            if (i >= Items.Count)
                return;
            LastDownIndex = i;

            // A right-click on a row that is already picked keeps the whole selection (for a right-click menu acting on all of it).
            if (e.Button == MouseButtons.Right && SelectedIndices.Contains(i))
                return;

            if (MultiSelect && ModifierKeys == Keys.Shift)
                SelectAnchoredRange(i);
            else if (MultiSelect && ModifierKeys == Keys.Control)
                ToggleItem(i);
            else
                SelectItem(i);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (Items.Count == 0)
                return;

            if (e.KeyCode != Keys.Down && e.KeyCode != Keys.Up)
                return;

            // The anchors may be stale (rows removed since): bring them back into range before stepping from them.
            NormalizeAnchors();

            var last = Items.Count - 1;
            var target = e.KeyCode == Keys.Up ? _anchoredItemEnd - 1 : _anchoredItemEnd + 1;

            if (target >= 0 && target <= last)
            {
                if (MultiSelect && ModifierKeys == Keys.Shift)
                    SelectAnchoredRange(target);
                else
                    SelectItem(target);
            }

            EnsureVisible();
        }

        #endregion

        #region Method Region

        public int GetItemIndex(DarkListItem item)
        {
            return Items.IndexOf(item);
        }

        // Replaces every item in one pass (instead of one Items.Add each, which re-measures and re-lays out the list every time).
        // Selection is cleared; the vertical scroll position is kept (clamped to the new length), so a refreshed list doesn't jump
        // back to the top. SelectedIndicesChanged is raised once, only if something was selected before.
        public void SetItems(IEnumerable<DarkListItem> items)
        {
            // Copy first: the caller may pass our own Items (or something built from it), which is about to be cleared.
            var newItems = items != null ? new List<DarkListItem>(items) : new List<DarkListItem>();

            var oldScroll = _vScrollBar.Visible ? _vScrollBar.Value : 0;
            var hadSelection = _selectedIndices.Count > 0;

            UnhookAll();

            _bulkUpdating = true;
            try
            {
                _items.Clear();
                foreach (var item in newItems)
                    _items.Add(item);
            }
            finally
            {
                _bulkUpdating = false;
            }

            HookAll();

            _selectedIndices.Clear();
            ResetAnchors();

            // Sizes and positions: one Graphics, and only when the widths are needed.
            var highestRight = 0;
            var g = MeasuresWidths && newItems.Count > 0 ? CreateGraphics() : null;
            try
            {
                for (var i = 0; i < newItems.Count; i++)
                {
                    var item = newItems[i];
                    var w = MeasureItemWidth(item, g);
                    item.Area = new Rectangle(2, i * ItemHeight, w, ItemHeight);

                    if (item.Area.Right + 1 > highestRight)
                        highestRight = item.Area.Right + 1;
                }
            }
            finally
            {
                g?.Dispose();
            }

            // One content-size change = one scroll bar update
            ContentSize = new Size(highestRight, newItems.Count * ItemHeight);

            // Back to where the list was, as far as the new length allows (the scroll bar clamps it)
            VScrollTo(oldScroll);

            if (hadSelection)
                SelectedIndicesChanged?.Invoke(this, null);

            Invalidate();
        }

        // After the picked rows went away (moved or removed): pick the row that took the first one's place, so the keyboard can carry on.
        public void SelectInPlaceOf(int index)
        {
            if (index < 0 || SelectedIndices.Count > 0 || Items.Count == 0) return;
            SelectItem(Math.Min(index, Items.Count - 1));
            EnsureVisible();
        }

        public void SelectItem(int index)
        {
            if (index < 0 || index > Items.Count - 1)
                throw new IndexOutOfRangeException($"Value '{index}' is outside of valid range.");

            _selectedIndices.Clear();
            _selectedIndices.Add(index);

            if (SelectedIndicesChanged != null)
                SelectedIndicesChanged(this, null);

            _anchoredItemStart = index;
            _anchoredItemEnd = index;

            Invalidate();
        }

        public void SelectItems(IEnumerable<int> indexes)
        {
            _selectedIndices.Clear();

            var list = indexes.ToList();

            foreach (var index in list)
            {
                if (index < 0 || index > Items.Count - 1)
                    throw new IndexOutOfRangeException($"Value '{index}' is outside of valid range.");

                _selectedIndices.Add(index);
            }

            if (SelectedIndicesChanged != null)
                SelectedIndicesChanged(this, null);

            if (list.Count > 0)
            {
                _anchoredItemStart = list[list.Count - 1];
                _anchoredItemEnd = list[list.Count - 1];
            }
            else
            {
                ResetAnchors();
            }

            Invalidate();
        }

        public void ToggleItem(int index)
        {
            if (_selectedIndices.Contains(index))
            {
                _selectedIndices.Remove(index);

                // If we just removed both the anchor start AND end then reset them
                if (_anchoredItemStart == index && _anchoredItemEnd == index)
                {
                    if (_selectedIndices.Count > 0)
                    {
                        _anchoredItemStart = _selectedIndices[0];
                        _anchoredItemEnd = _selectedIndices[0];
                    }
                    else
                    {
                        _anchoredItemStart = -1;
                        _anchoredItemEnd = -1;
                    }
                }

                // If we just removed the anchor start then update it accordingly
                if (_anchoredItemStart == index)
                {
                    if (_anchoredItemEnd < index)
                        _anchoredItemStart = index - 1;
                    else if (_anchoredItemEnd > index)
                        _anchoredItemStart = index + 1;
                    else
                        _anchoredItemStart = _anchoredItemEnd;
                }

                // If we just removed the anchor end then update it accordingly
                if (_anchoredItemEnd == index)
                {
                    if (_anchoredItemStart < index)
                        _anchoredItemEnd = index - 1;
                    else if (_anchoredItemStart > index)
                        _anchoredItemEnd = index + 1;
                    else
                        _anchoredItemEnd = _anchoredItemStart;
                }
            }
            else
            {
                _selectedIndices.Add(index);
                _anchoredItemStart = index;
                _anchoredItemEnd = index;
            }

            if (SelectedIndicesChanged != null)
                SelectedIndicesChanged(this, null);

            Invalidate();
        }

        public void SelectItems(int startRange, int endRange)
        {
            _selectedIndices.Clear();

            if (startRange == endRange)
                _selectedIndices.Add(startRange);

            if (startRange < endRange)
            {
                for (var i = startRange; i <= endRange; i++)
                    _selectedIndices.Add(i);
            }
            else if (startRange > endRange)
            {
                for (var i = startRange; i >= endRange; i--)
                    _selectedIndices.Add(i);
            }

            if (SelectedIndicesChanged != null)
                SelectedIndicesChanged(this, null);

            Invalidate();
        }

        private void SelectAnchoredRange(int index)
        {
            // No (valid) start anchor yet: the range starts at the row itself, never at -1.
            if (_anchoredItemStart < 0 || _anchoredItemStart > Items.Count - 1)
                _anchoredItemStart = index;

            _anchoredItemEnd = index;
            SelectItems(_anchoredItemStart, index);
        }

        private void ResetAnchors()
        {
            _anchoredItemStart = -1;
            _anchoredItemEnd = -1;
        }

        // Anchors outside the list fall back to the last selected row still in the list (or -1 if there is none).
        private void NormalizeAnchors()
        {
            var count = Items.Count;
            var endOk = _anchoredItemEnd >= 0 && _anchoredItemEnd < count;
            var startOk = _anchoredItemStart >= 0 && _anchoredItemStart < count;

            if (endOk && startOk)
                return;

            var fallback = -1;
            for (var i = _selectedIndices.Count - 1; i >= 0; i--)
            {
                var s = _selectedIndices[i];
                if (s >= 0 && s < count)
                {
                    fallback = s;
                    break;
                }
            }

            if (!endOk)
                _anchoredItemEnd = fallback >= 0 ? fallback : (startOk ? _anchoredItemStart : -1);

            if (!startOk)
                _anchoredItemStart = _anchoredItemEnd;
        }

        // Drops selected indices that no longer exist; raises SelectedIndicesChanged if any were dropped.
        private void PruneSelection()
        {
            var count = _items.Count;
            var removed = _selectedIndices.RemoveAll(i => i < 0 || i >= count);

            if (removed > 0)
                SelectedIndicesChanged?.Invoke(this, null);
        }

        private void HookAll()
        {
            foreach (var item in _items)
            {
                item.TextChanged += Item_TextChanged;
                _hooked.Add(item);
            }
        }

        private void UnhookAll()
        {
            foreach (var item in _hooked)
                item.TextChanged -= Item_TextChanged;

            _hooked.Clear();
        }

        // Item widths are only needed for the horizontal scroll range.
        private bool MeasuresWidths
        {
            get { return HorizontalScroll; }
        }

        private void UpdateListBox()
        {
            var g = MeasuresWidths && Items.Count > 0 ? CreateGraphics() : null;
            try
            {
                for (var i = 0; i <= Items.Count - 1; i++)
                {
                    var item = Items[i];
                    UpdateItemSize(item, g);
                    UpdateItemPosition(item, i);
                }
            }
            finally
            {
                g?.Dispose();
            }

            UpdateContentSize();
        }

        private void UpdateItemSize(DarkListItem item)
        {
            if (!MeasuresWidths)
            {
                UpdateItemSize(item, null);
                return;
            }

            using (var g = CreateGraphics())
            {
                UpdateItemSize(item, g);
            }
        }

        private void UpdateItemSize(DarkListItem item, Graphics g)
        {
            item.Area = new Rectangle(item.Area.Left, item.Area.Top, MeasureItemWidth(item, g), item.Area.Height);
        }

        // g == null: widths aren't needed (no horizontal scrolling), so no MeasureString.
        private int MeasureItemWidth(DarkListItem item, Graphics g)
        {
            if (g == null)
                return 0;

            var size = g.MeasureString(item.Text, Font);
            size.Width++;

            if (ShowIcons)
                size.Width += _iconSize + 8;

            return (int)size.Width;
        }

        private void UpdateItemPosition(DarkListItem item, int index)
        {
            item.Area = new Rectangle(2, (index * ItemHeight), item.Area.Width, ItemHeight);
        }

        private void UpdateContentSize()
        {
            var highestWidth = 0;

            foreach (var item in Items)
            {
                if (item.Area.Right + 1 > highestWidth)
                    highestWidth = item.Area.Right + 1;
            }

            var width = highestWidth;
            var height = Items.Count * ItemHeight;

            if (ContentSize.Width != width || ContentSize.Height != height)
            {
                ContentSize = new Size(width, height);
                Invalidate();
            }
        }

        private void UpdateContentSize(DarkListItem item)
        {
            var itemWidth = item.Area.Right + 1;

            if (itemWidth == ContentSize.Width)
            {
                UpdateContentSize();
                return;
            }

            if (itemWidth > ContentSize.Width)
            {
                ContentSize = new Size(itemWidth, ContentSize.Height);
                Invalidate();
            }
        }

        public void EnsureVisible()
        {
            if (SelectedIndices.Count == 0)
                return;

            var index = MultiSelect ? _anchoredItemEnd : SelectedIndices[0];

            if (index < 0 || index >= Items.Count)
                index = SelectedIndices[0];

            if (index < 0 || index >= Items.Count)
                return;

            var itemTop = index * ItemHeight;
            var itemBottom = itemTop + ItemHeight;

            if (itemTop < Viewport.Top)
                VScrollTo(itemTop);

            if (itemBottom > Viewport.Bottom)
                VScrollTo((itemBottom - Viewport.Height));
        }

        // The control font in the given style, cached (one per style per base font) instead of a new Font per row per paint.
        private Font RowFont(FontStyle style)
        {
            var baseFont = Font;

            if (style == baseFont.Style)
                return baseFont;

            if (!ReferenceEquals(_styledFontsBase, baseFont))
            {
                DisposeStyledFonts();
                _styledFontsBase = baseFont;
            }

            if (!_styledFonts.TryGetValue(style, out var font))
            {
                font = new Font(baseFont, style);
                _styledFonts[style] = font;
            }

            return font;
        }

        private void DisposeStyledFonts()
        {
            foreach (var f in _styledFonts.Values)
                f.Dispose();

            _styledFonts.Clear();
            _styledFontsBase = null;
        }

        #endregion

        #region Paint Region

        protected override void PaintContent(Graphics g)
        {
            if (Items.Count == 0 || ItemHeight <= 0)
                return;

            // Only the rows in view (plus one either side, as before)
            var top = Math.Max(0, (Viewport.Top / ItemHeight) - 1);
            var bottom = Math.Min(Items.Count - 1, ((Viewport.Top + Viewport.Height) / ItemHeight));

            if (bottom < top)
                return;

            var width = Math.Max(ContentSize.Width, Viewport.Width);
            var hasSelection = SelectedIndices.Count > 0;

            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (var bg = new SolidBrush(Colors.HeaderBackground))
            using (var fg = new SolidBrush(Colors.LightText))
            {
                for (var i = top; i <= bottom; i++)
                {
                    var item = Items[i];
                    var rect = new Rectangle(0, i * ItemHeight, width, ItemHeight);

                    // Background
                    var odd = i % 2 != 0;
                    var bgColor = !odd ? Colors.HeaderBackground : Colors.GreyBackground;

                    if (hasSelection && SelectedIndices.Contains(i))
                        bgColor = Focused ? Colors.BlueSelection : Colors.GreySelection;

                    bg.Color = bgColor;
                    g.FillRectangle(bg, rect);

                    // Icon
                    if (ShowIcons && item.Icon != null)
                    {
                        g.DrawImageUnscaled(item.Icon, new Point(rect.Left + 5, rect.Top + (rect.Height / 2) - (_iconSize / 2)));
                    }

                    // Text
                    var modRect = new Rectangle(rect.Left + 2, rect.Top, rect.Width, rect.Height);

                    if (ShowIcons)
                        modRect.X += _iconSize + 8;

                    fg.Color = item.TextColor;
                    g.DrawString(item.Text, RowFont(item.FontStyle), fg, modRect, _rowFormat);
                }
            }
        }

        #endregion
    }
}
