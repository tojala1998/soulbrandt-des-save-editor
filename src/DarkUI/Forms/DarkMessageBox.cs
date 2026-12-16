using DarkUI.Icons;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace DarkUI.Forms
{
    public partial class DarkMessageBox : DarkDialog
    {
        #region Field Region

        private string _message;
        private int _maximumWidth = 350;

        #endregion

        #region Property Region

        [Description("Determines the maximum width of the message box when it autosizes around the displayed message.")]
        [DefaultValue(350)]
        public int MaximumWidth
        {
            get { return _maximumWidth; }
            set
            {
                _maximumWidth = value;
                CalculateSize();
            }
        }

        #endregion

        #region Constructor Region

        public DarkMessageBox()
        {
            InitializeComponent();
        }

        public DarkMessageBox(string message, string title, DarkMessageBoxIcon icon, DarkDialogButton buttons)
            : this()
        {
            Text = title;
            _message = message;

            DialogButtons = buttons;
            SetIcon(icon);
            if (icon == DarkMessageBoxIcon.Error) ErrorShown?.Invoke(title, message);
        }

        // Raised for every error message box, so the program using these boxes can keep a log of the errors it has shown.
        public static event Action<string, string> ErrorShown;

        public DarkMessageBox(string message)
            : this(message, null, DarkMessageBoxIcon.None, DarkDialogButton.Ok)
        { }

        public DarkMessageBox(string message, string title)
            : this(message, title, DarkMessageBoxIcon.None, DarkDialogButton.Ok)
        { }

        public DarkMessageBox(string message, string title, DarkDialogButton buttons)
            : this(message, title, DarkMessageBoxIcon.None, buttons)
        { }

        public DarkMessageBox(string message, string title, DarkMessageBoxIcon icon)
            : this(message, title, icon, DarkDialogButton.Ok)
        { }

        #endregion

        #region Static Method Region

        public static DialogResult ShowInformation(string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
        {
            return ShowDialog(message, caption, DarkMessageBoxIcon.Information, buttons);
        }

        public static DialogResult ShowWarning(string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
        {
            return ShowDialog(message, caption, DarkMessageBoxIcon.Warning, buttons);
        }

        public static DialogResult ShowError(string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
        {
            return ShowDialog(message, caption, DarkMessageBoxIcon.Error, buttons);
        }

        private static DialogResult ShowDialog(string message, string caption, DarkMessageBoxIcon icon, DarkDialogButton buttons)
        {
            using (var dlg = new DarkMessageBox(message, caption, icon, buttons))
            {
                var result = dlg.ShowDialog();
                return result;
            }
        }

        #endregion

        #region Method Region

        private void SetIcon(DarkMessageBoxIcon icon)
        {
            switch (icon)
            {
                case DarkMessageBoxIcon.None:
                    picIcon.Visible = false;
                    lblText.Left = 10;
                    break;
                case DarkMessageBoxIcon.Information:
                    picIcon.Image = MessageBoxIcons.info;
                    break;
                case DarkMessageBoxIcon.Warning:
                    picIcon.Image = MessageBoxIcons.warning;
                    break;
                case DarkMessageBoxIcon.Error:
                    picIcon.Image = MessageBoxIcons.error;
                    break;
            }
        }

        private void CalculateSize()
        {
            // Sizes come from the controls themselves (already scaled for the screen's DPI), and the height is measured
            // from the wrapped text, so the footer buttons are never cut off.
            int maxWidth = LogicalToDeviceUnits(_maximumWidth);
            int minWidth = Math.Max(LogicalToDeviceUnits(260), TotalButtonSize + LogicalToDeviceUnits(15));
            int pad = LogicalToDeviceUnits(10), right = LogicalToDeviceUnits(25);

            lblText.AutoSize = false;
            lblText.Left = picIcon.Visible ? picIcon.Right + pad : pad;
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl;

            // One line if it fits, else wrap at the maximum width.
            var oneLine = TextRenderer.MeasureText(_message ?? "", lblText.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            int clientWidth = Math.Max(minWidth, Math.Min(maxWidth, lblText.Left + oneLine.Width + right + LogicalToDeviceUnits(24)));
            int textWidth = clientWidth - lblText.Left - right;
            var wrapped = TextRenderer.MeasureText(_message ?? "", lblText.Font, new Size(textWidth, int.MaxValue), flags);

            lblText.Text = _message;
            lblText.Width = textWidth;
            lblText.Height = wrapped.Height + LogicalToDeviceUnits(6);

            int bodyHeight = Math.Max(picIcon.Visible ? picIcon.Height : 0, lblText.Height);
            lblText.Top = pad + (bodyHeight - lblText.Height) / 2;
            if (picIcon.Visible) picIcon.Top = pad + (bodyHeight - picIcon.Height) / 2;
            ClientSize = new Size(clientWidth, pad + bodyHeight + pad + pnlFooter.Height);
        }

        #endregion

        #region Event Handler Region

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            CalculateSize();
        }

        #endregion
    }
}
