using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using DeskFocus.Core;

namespace DeskFocus.UI
{
    internal class HotkeyBox : Control
    {
        private bool _capturing;
        private uint _modifiers;
        private uint _vk;

        public uint Modifiers { get { return _modifiers; } }
        public uint VirtualKey { get { return _vk; } }

        public event EventHandler HotkeyCaptured;

        public HotkeyBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(150, 28);
            Font = Theme.FontMono;
        }

        public void SetHotkey(uint modifiers, uint vk)
        {
            _modifiers = modifiers;
            _vk = vk;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            _capturing = true;
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            _capturing = false;
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            _capturing = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (!_capturing) return;

            Keys keyCode = e.KeyCode;
            if (keyCode == Keys.Escape && !e.Alt && !e.Control && !e.Shift)
            {
                _capturing = false;
                Invalidate();
                return;
            }

            if (HotkeyManager.IsModifierOnlyKey(keyCode))
            {
                return;
            }

            uint mods = 0;
            if (e.Control) mods |= NativeMethods.MOD_CONTROL;
            if (e.Alt) mods |= NativeMethods.MOD_ALT;
            if (e.Shift) mods |= NativeMethods.MOD_SHIFT;

            bool isFunctionKey = (keyCode >= Keys.F1 && keyCode <= Keys.F12) ||
                                 keyCode == Keys.Pause || keyCode == Keys.Insert || keyCode == Keys.Scroll;

            if (mods == 0 && !isFunctionKey)
            {
                return;
            }

            _modifiers = mods;
            _vk = (uint)keyCode;
            _capturing = false;
            Invalidate();

            EventHandler handler = HotkeyCaptured;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.ResolveOpaqueBackColor(this));

            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color border = _capturing ? Theme.AccentBlue : Theme.BorderControl;
            Color bg = _capturing ? Theme.BgSelected : Theme.BgSurface;

            using (GraphicsPath path = Theme.CreateRoundedRect(rect, 5))
            using (SolidBrush fill = new SolidBrush(bg))
            using (Pen pen = new Pen(border, _capturing ? 1.5f : 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            string text = _capturing
                ? "按下组合键..."
                : HotkeyManager.FormatHotkey(_modifiers, _vk);
            Color fg = _capturing ? Theme.AccentBlue : Theme.TextPrimary;
            Font f = _capturing ? Theme.FontSmall : Theme.FontMono;
            TextRenderer.DrawText(g, text, f, rect, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
