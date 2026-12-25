// Per-user installer for the ATK mouse battery tray app.
// Installs to %LOCALAPPDATA%\Programs\AtkMouseBatteryTray, writes HKCU Run and
// HKCU Uninstall entries only - no admin rights, no UAC prompt (asInvoker).
//
// Build (see build-installer.cmd):
//   csc /nologo /codepage:65001 /target:winexe /optimize+
//       /win32manifest:app.manifest /out:..\dist\ATK鼠标电量-安装包.exe
//       /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
//       /resource:build\payload-uninstaller.exe,payload-uninstaller.exe
//       /resource:..\dist\鼠标电量.exe,payload.exe
//       /resource:..\使用说明.md,payload.md Installer.cs

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("ATK 鼠标电量 安装程序")]
[assembly: AssemblyProduct("ATK Mouse Battery Tray")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

internal static class Program
{
    private const string ProductName = "ATK 鼠标电量";
    private const string DisplayName = "ATK 鼠标电量托盘";
    private const string ExeName = "鼠标电量.exe";
    private const string DocName = "使用说明.md";
    private const string UninstallerName = "卸载鼠标电量.exe";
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
            string installDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "AtkMouseBatteryTray");

            if (!silent)
            {
                string message = "将把「" + ProductName + "」安装到当前用户目录：\r\n" + installDir +
                    "\r\n\r\n• 不需要管理员权限，不会弹出 UAC\r\n" +
                    "• 设置开机自动启动\r\n" +
                    "• 在「设置 → 应用」中生成卸载入口\r\n\r\n是否继续安装？";
                if (MessageBox.Show(message, ProductName + " 安装", MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes)
                    return 1;
            }

            Install(installDir);

            if (!silent)
                MessageBox.Show(
                    "安装完成！\r\n\r\n托盘图标已出现在任务栏右下角，右键图标可以切换样式、立即刷新或退出。\r\n" +
                    "卸载：设置 → 应用 → " + DisplayName + " → 卸载。",
                    ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            if (!silent)
                MessageBox.Show("安装失败：" + ex.Message, ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }

    private static void Install(string installDir)
    {
        Directory.CreateDirectory(installDir);
        string exePath = Path.Combine(installDir, ExeName);
        string docPath = Path.Combine(installDir, DocName);
        string uninstallerPath = Path.Combine(installDir, UninstallerName);

        KillRunning(exePath);

        WriteResource("payload.exe", exePath);
        WriteResource("payload.md", docPath);
        WriteResource("payload-uninstaller.exe", uninstallerPath);

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (key == null) throw new InvalidOperationException("无法写入注册表启动项。");
            key.SetValue(RunValue, "\"" + exePath + "\"", RegistryValueKind.String);
        }

        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            if (key == null) throw new InvalidOperationException("无法写入卸载注册表项。");
            key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", "1.0.0", RegistryValueKind.String);
            key.SetValue("Publisher", "ATK Mouse Battery Tray（本地安装）", RegistryValueKind.String);
            key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
            key.SetValue("DisplayIcon", exePath, RegistryValueKind.String);
            key.SetValue("UninstallString", "\"" + uninstallerPath + "\" --uninstall", RegistryValueKind.String);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
            try
            {
                long size = 0;
                foreach (string file in new string[] { exePath, docPath, uninstallerPath })
                    if (File.Exists(file)) size += new FileInfo(file).Length;
                key.SetValue("EstimatedSize", (int)Math.Max(1, size / 1024), RegistryValueKind.DWord);
            }
            catch { }
        }

        // Legacy cleanup: earlier builds created a per-user scheduled task and a
        // self-signed certificate. Remove the task silently if it happens to exist.
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", "/Delete /TN AtkMouseBatteryTray /F")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using (Process task = Process.Start(psi))
            {
                if (task != null) task.WaitForExit(2000);
            }
        }
        catch { }

        Process.Start(new ProcessStartInfo(exePath)
        {
            UseShellExecute = true,
            WorkingDirectory = installDir,
        });
    }

    private static void WriteResource(string name, string path)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (stream == null) throw new InvalidOperationException("安装包缺少资源：" + name);
            using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                stream.CopyTo(file);
        }
        try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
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
