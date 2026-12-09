using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClipboardWinSetup
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (args[0] == "--uninstall")
                {
                    Uninstaller.Run(args.Length > 1 && args[1] == "--yes");
                    return;
                }
                if (args[0] == "--install-silent")
                {
                    try
                    {
                        Installer.Install(Installer.DefaultDir, true, true, false, false);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("安装失败：" + ex.Message, "剪贴板",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return;
                }
                if (args[0] == "--extract" && args.Length > 1)
                {
                    try
                    {
                        Installer.ExtractTo(args[1]);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("提取失败：" + ex.Message, "剪贴板", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }

    internal static class Installer
    {
        public const string ShortcutName = "剪贴板.lnk";
        public const string RunValueName = "ClipboardWin";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ClipboardWin";

        public static string DefaultDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\ClipboardWin");
            }
        }

        public static string AppExe(string dir)
        {
            return Path.Combine(dir, "ClipboardWin.exe");
        }

        public static void ExtractTo(string dir)
        {
            Directory.CreateDirectory(dir);
            string target = AppExe(dir);
            Exception lastError = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream("ClipboardWin.exe"))
                    {
                        if (source == null) throw new Exception("安装包中缺少主程序。");
                        using (FileStream file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            source.CopyTo(file);
                        }
                    }
                    return;
                }
                catch (IOException ex)
                {
                    lastError = ex;
                    System.Threading.Thread.Sleep(200);
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                    System.Threading.Thread.Sleep(200);
                }
            }
            if (lastError != null) throw lastError;
        }

        public static void StopRunningApp()
        {
            foreach (Process process in Process.GetProcessesByName("ClipboardWin"))
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(2000);
                }
                catch
                {
                }
            }
        }

        public static void Install(string dir, bool desktop, bool startMenu, bool startup, bool launch)
        {
            StopRunningApp();
            Directory.CreateDirectory(dir);
            ExtractTo(dir);

            string target = AppExe(dir);
            string self = Application.ExecutablePath;
            string uninstaller = Path.Combine(dir, "卸载.exe");
            if (!string.Equals(self, uninstaller, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Copy(self, uninstaller, true); } catch { }
            }

            if (desktop)
            {
                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ShortcutName),
                    target, dir);
            }
            if (startMenu)
            {
                CreateShortcut(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName),
                    target, dir);
            }
            if (startup)
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null) run.SetValue(RunValueName, "\"" + target + "\" --silent");
                }
            }

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "剪贴板");
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("Publisher", "本地离线");
                key.SetValue("InstallLocation", dir);
                key.SetValue("DisplayIcon", target + ",0");
                key.SetValue("UninstallString", "\"" + uninstaller + "\" --uninstall");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }

            if (launch)
            {
                try { Process.Start(target); } catch { }
            }
        }

        public static void CreateShortcut(string lnkPath, string target, string workDir)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type type = shortcut.GetType();
                type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { target });
                type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
                type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { target + ",0" });
                type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut,
                    new object[] { "剪贴板 - 本地离线剪贴板历史" });
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }
    }

    internal static class Uninstaller
    {
        public static void Run(bool skipConfirm)
        {
            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (!skipConfirm)
            {
                DialogResult result = MessageBox.Show(
                    "确定要卸载“剪贴板”吗？\n\n程序文件和快捷方式会被删除，剪贴板历史记录会保留。",
                    "卸载剪贴板", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }

            try
            {
                foreach (Process process in Process.GetProcessesByName("ClipboardWin"))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(2000);
                    }
                    catch
                    {
                    }
                }

                try
                {
                    File.Delete(Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Installer.ShortcutName));
                }
                catch
                {
                }
                try
                {
                    File.Delete(Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        Installer.ShortcutName));
                }
                catch
                {
                }

                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (run != null) run.DeleteValue(Installer.RunValueName, false);
                }
                Registry.CurrentUser.DeleteSubKeyTree(Installer.UninstallKey, false);

                string self = Application.ExecutablePath;
                foreach (string file in Directory.GetFiles(dir))
                {
                    if (string.Equals(file, self, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(file); } catch { }
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    try { Directory.Delete(sub, true); } catch { }
                }

                string command = "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + dir + "\"";
                ProcessStartInfo info = new ProcessStartInfo("cmd.exe", command);
                info.CreateNoWindow = true;
                info.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(info);

                if (!skipConfirm)
                {
                    MessageBox.Show(
                        "卸载完成。\n\n历史记录保留在：\n" +
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardWin"),
                        "剪贴板", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("卸载时出现错误：" + ex.Message, "剪贴板",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal class SetupForm : Form
    {
        private readonly CheckBox desktop;
        private readonly CheckBox startMenu;
        private readonly CheckBox startup;
        private readonly Button install;
        private readonly TextBox pathBox;

        public SetupForm()
        {
            Text = "剪贴板 安装程序";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(480, 330);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch
            {
            }

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 64;
            header.BackColor = Color.FromArgb(247, 247, 250);
            Controls.Add(header);

            Label title = new Label();
            title.Text = "剪贴板";
            title.Font = new Font(Font.FontFamily, 17F, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(34, 34, 38);
            title.AutoSize = true;
            title.Location = new Point(66, 12);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "本地离线剪贴板历史管理器";
            subtitle.ForeColor = Color.FromArgb(130, 130, 140);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(68, 40);
            header.Controls.Add(subtitle);

            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null)
                {
                    PictureBox picture = new PictureBox();
                    picture.Image = appIcon.ToBitmap();
                    picture.SizeMode = PictureBoxSizeMode.StretchImage;
                    picture.Location = new Point(22, 15);
                    picture.Size = new Size(32, 32);
                    header.Controls.Add(picture);
                }
            }
            catch
            {
            }

            Label pathLabel = new Label();
            pathLabel.Text = "安装位置";
            pathLabel.ForeColor = Color.FromArgb(100, 100, 110);
            pathLabel.AutoSize = true;
            pathLabel.Location = new Point(24, 82);
            Controls.Add(pathLabel);

            pathBox = new TextBox();
            pathBox.Text = Installer.DefaultDir;
            pathBox.ReadOnly = true;
            pathBox.BorderStyle = BorderStyle.FixedSingle;
            pathBox.BackColor = Color.White;
            pathBox.Location = new Point(24, 104);
            pathBox.Width = 432;
            Controls.Add(pathBox);

            desktop = new CheckBox();
            desktop.Text = "创建桌面快捷方式";
            desktop.Checked = true;
            desktop.AutoSize = true;
            desktop.Location = new Point(24, 142);
            Controls.Add(desktop);

            startMenu = new CheckBox();
            startMenu.Text = "创建开始菜单快捷方式";
            startMenu.Checked = true;
            startMenu.AutoSize = true;
            startMenu.Location = new Point(24, 170);
            Controls.Add(startMenu);

            startup = new CheckBox();
            startup.Text = "开机自动启动（后台静默运行）";
            startup.AutoSize = true;
            startup.Location = new Point(24, 198);
            Controls.Add(startup);

            Label note = new Label();
            note.Text = "安装到当前用户目录，无需管理员权限。历史记录保存在 %APPDATA%\\ClipboardWin。";
            note.ForeColor = Color.FromArgb(130, 130, 140);
            note.Location = new Point(24, 234);
            note.Size = new Size(432, 32);
            Controls.Add(note);

            install = new Button();
            install.Text = "安装";
            install.Size = new Size(106, 34);
            install.Location = new Point(350, 280);
            install.FlatStyle = FlatStyle.Flat;
            install.FlatAppearance.BorderSize = 0;
            install.BackColor = Color.FromArgb(232, 93, 130);
            install.ForeColor = Color.White;
            install.UseVisualStyleBackColor = false;
            install.Click += InstallClick;
            Controls.Add(install);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Size = new Size(88, 34);
            cancel.Location = new Point(252, 280);
            cancel.FlatStyle = FlatStyle.Flat;
            cancel.FlatAppearance.BorderColor = Color.FromArgb(215, 215, 222);
            cancel.BackColor = Color.White;
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = install;
            CancelButton = cancel;
        }

        private void InstallClick(object sender, EventArgs e)
        {
            install.Enabled = false;
            install.Text = "正在安装…";
            try
            {
                Installer.Install(Installer.DefaultDir, desktop.Checked, startMenu.Checked, startup.Checked, false);
                install.Text = "安装";
                MessageBox.Show(this,
                    "安装完成！\n\n安装位置：\n" + Installer.DefaultDir +
                    "\n\n正在启动剪贴板。之后可按热键或双击托盘图标打开。",
                    "剪贴板", MessageBoxButtons.OK, MessageBoxIcon.Information);
                try { Process.Start(Installer.AppExe(Installer.DefaultDir)); } catch { }
                Close();
            }
            catch (Exception ex)
            {
                install.Enabled = true;
                install.Text = "安装";
                MessageBox.Show(this,
                    "安装失败：" + ex.Message +
                    "\n\n如果剪贴板正在运行，请先在托盘右键退出后再试。",
                    "剪贴板", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
