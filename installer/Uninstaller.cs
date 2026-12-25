// Per-user uninstaller for the ATK mouse battery tray app.
// Removes the tray process, HKCU Run / Uninstall entries, the icon-style
// setting and the install directory. No admin rights, no UAC prompt.
//
// Build (see build-installer.cmd):
//   csc /nologo /codepage:65001 /target:winexe /optimize+
//       /win32manifest:app.manifest /out:build\payload-uninstaller.exe
//       /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
//       Uninstaller.cs

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("ATK 鼠标电量 卸载程序")]
[assembly: AssemblyProduct("ATK Mouse Battery Tray")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

internal static class Program
{
    private const string ProductName = "ATK 鼠标电量";
    private const string ExeName = "鼠标电量.exe";
    private const string DocName = "使用说明.md";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "AtkMouseBatteryTray";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\AtkMouseBatteryTray";
    private const string SettingsKey = @"Software\AtkMouseBatteryTray";

    [STAThread]
    private static int Main(string[] args)
    {
        bool silent = Array.IndexOf(args, "--silent") >= 0 || Array.IndexOf(args, "/S") >= 0;
        try
        {
            if (!silent)
            {
                string message = "将从当前用户账户中卸载「" + ProductName + "」：\r\n" +
                    "• 结束托盘程序\r\n• 删除开机启动项与卸载入口\r\n• 删除安装目录和图标样式设置\r\n\r\n" +
                    "不会影响鼠标设置和源码目录。\r\n是否继续？";
                if (MessageBox.Show(message, ProductName + " 卸载", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return 1;
            }

            string installDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string exePath = Path.Combine(installDir, ExeName);
            string docPath = Path.Combine(installDir, DocName);

            KillRunning(exePath);

            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(SettingsKey, false); } catch { }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key != null) key.DeleteValue(RunValue, false);
                }
            }
            catch { }

            try { File.Delete(exePath); } catch { }
            try { File.Delete(docPath); } catch { }

            if (!silent)
                MessageBox.Show("卸载完成。", ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);

            // The uninstaller exe itself is running from installDir, so let a
            // hidden PowerShell remove the directory after this process exits.
            try
            {
                string escaped = installDir.Replace("'", "''");
                string script = "Start-Sleep -Milliseconds 500; " +
                    "for ($i = 0; $i -lt 20; $i++) { " +
                    "if (Test-Path -LiteralPath '" + escaped + "') { " +
                    "Remove-Item -LiteralPath '" + escaped + "' -Recurse -Force -ErrorAction SilentlyContinue }; " +
                    "if (-not (Test-Path -LiteralPath '" + escaped + "')) { break }; " +
                    "Start-Sleep -Milliseconds 300 }";
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                Process.Start(new ProcessStartInfo("powershell.exe",
                    "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + encoded)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                });
            }
            catch { }
            return 0;
        }
        catch (Exception ex)
        {
            if (!silent)
                MessageBox.Show("卸载失败：" + ex.Message, ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }

    private static void KillRunning(string exePath)
    {
        try
        {
            string name = Path.GetFileNameWithoutExtension(exePath);
            foreach (Process process in Process.GetProcessesByName(name))
            {
                try
                {
                    process.Kill();
                    process.WaitForExit(2000);
                }
                catch { }
            }
        }
        catch { }
        System.Threading.Thread.Sleep(300);
    }
}
