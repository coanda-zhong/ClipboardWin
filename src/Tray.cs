using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ClipboardWin
{
    internal class TrayIcon : IDisposable
    {
        private readonly NotifyIcon notifyIcon;
        private readonly ContextMenuStrip menu;
        private readonly Action show;
        private readonly Action exit;
        private readonly ToolStripMenuItem openItem;
        private bool disposed;

        public TrayIcon(Action show, Action exit)
        {
            this.show = show;
            this.exit = exit;

            menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            menu.Renderer = new ToolStripProfessionalRenderer(new FlatColors());
            menu.ShowImageMargin = false;

            openItem = new ToolStripMenuItem("打开剪贴板");
            openItem.Click += delegate { if (this.show != null) this.show(); };
            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { if (this.exit != null) this.exit(); };
            menu.Items.Add(exitItem);

            notifyIcon = new NotifyIcon();
            notifyIcon.Icon = LoadIcon();
            notifyIcon.Text = "剪贴板";
            notifyIcon.ContextMenuStrip = menu;
            notifyIcon.Visible = true;
            notifyIcon.DoubleClick += delegate { if (this.show != null) this.show(); };
        }

        public void SetHotkey(string hotkey)
        {
            if (disposed) return;
            string text = "剪贴板";
            if (!string.IsNullOrEmpty(hotkey))
            {
                text += " · " + hotkey;
                openItem.Text = "打开剪贴板  (" + hotkey + ")";
            }
            if (text.Length > 62) text = text.Substring(0, 62);
            notifyIcon.Text = text;
        }

        public void NotifyHidden()
        {
            if (disposed) return;
            try
            {
                notifyIcon.BalloonTipTitle = "剪贴板已在后台运行";
                notifyIcon.BalloonTipText = "双击托盘图标，或按热键随时打开。";
                notifyIcon.ShowBalloonTip(2600);
            }
            catch
            {
            }
        }

        /// <summary>Short balloon message, used when copying fails.</summary>
        public void Notify(string message)
        {
            if (disposed || string.IsNullOrEmpty(message)) return;
            try
            {
                notifyIcon.BalloonTipTitle = "剪贴板";
                notifyIcon.BalloonTipText = message;
                notifyIcon.ShowBalloonTip(2600);
            }
            catch
            {
            }
        }

        private static Icon LoadIcon()
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Icon icon = Icon.ExtractAssociatedIcon(exe);
                if (icon != null) return icon;
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
                menu.Dispose();
            }
            catch
            {
            }
        }

        private class FlatColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected
            {
                get { return Color.FromArgb(241, 244, 250); }
            }

            public override Color MenuItemBorder
            {
                get { return Color.FromArgb(226, 232, 242); }
            }

            public override Color MenuBorder
            {
                get { return Color.FromArgb(226, 228, 234); }
            }

            public override Color ToolStripDropDownBackground
            {
                get { return Color.White; }
            }

            public override Color ImageMarginGradientBegin
            {
                get { return Color.White; }
            }

            public override Color ImageMarginGradientMiddle
            {
                get { return Color.White; }
            }

            public override Color ImageMarginGradientEnd
            {
                get { return Color.White; }
            }

            public override Color SeparatorDark
            {
                get { return Color.FromArgb(232, 232, 238); }
            }

            public override Color SeparatorLight
            {
                get { return Color.White; }
            }
        }
    }
}
