using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace DeskFocus.Core
{
    public sealed class HotkeyManager : NativeWindow, IDisposable
    {
        private const int HotkeyId = 0x514D;
        private bool _registered;
        private bool _disposed;

        public uint Modifiers { get; private set; }
        public uint VirtualKey { get; private set; }
        public bool IsRegistered { get { return _registered; } }

        public event EventHandler HotkeyPressed;

        public HotkeyManager()
        {
            CreateParams cp = new CreateParams();
            cp.Caption = "DeskFocus_HotkeyHost";
            CreateHandle(cp);
        }

        public bool Register(uint modifiers, uint vk)
        {
            Unregister();
            if (vk == 0) return false;

            uint mods = modifiers | NativeMethods.MOD_NOREPEAT;
            bool ok = NativeMethods.RegisterHotKey(Handle, HotkeyId, mods, vk);
            if (!ok)
            {
                // Fallback without MOD_NOREPEAT just in case
                ok = NativeMethods.RegisterHotKey(Handle, HotkeyId, modifiers, vk);
            }

            if (ok)
            {
                Modifiers = modifiers;
                VirtualKey = vk;
                _registered = true;
            }
            return ok;
        }

        public void Unregister()
        {
            if (_registered && Handle != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(Handle, HotkeyId);
                _registered = false;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                EventHandler handler = HotkeyPressed;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Unregister();
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }

        public static string FormatHotkey(uint modifiers, uint vk)
        {
            List<string> parts = new List<string>();
            if ((modifiers & NativeMethods.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((modifiers & NativeMethods.MOD_ALT) != 0) parts.Add("Alt");
            if ((modifiers & NativeMethods.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((modifiers & NativeMethods.MOD_WIN) != 0) parts.Add("Win");

            parts.Add(FormatKeyName((Keys)vk));
            return string.Join(" + ", parts.ToArray());
        }

        public static string FormatKeyName(Keys key)
        {
            switch (key)
            {
                case Keys.Oemtilde: return "~";
                case Keys.OemMinus: return "-";
                case Keys.Oemplus: return "=";
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case Keys.Oemcomma: return ",";
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Space: return "Space";
                case Keys.Escape: return "Esc";
                case Keys.Back: return "Backspace";
                case Keys.Return: return "Enter";
                case Keys.Capital: return "CapsLock";
                case Keys.D0: return "0";
                case Keys.D1: return "1";
                case Keys.D2: return "2";
                case Keys.D3: return "3";
                case Keys.D4: return "4";
                case Keys.D5: return "5";
                case Keys.D6: return "6";
                case Keys.D7: return "7";
                case Keys.D8: return "8";
                case Keys.D9: return "9";
                default: return key.ToString();
            }
        }

        public static bool IsModifierOnlyKey(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
                   key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu ||
                   key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
                   key == Keys.LWin || key == Keys.RWin || key == Keys.None;
        }
    }
}
