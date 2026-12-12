using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

// Per-user installer / uninstaller (no admin rights needed).
static class Setup
{
    const string AppName = "Screenshot Board";
    const string ExeName = "ScreenshotBoard.exe";
    const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ScreenshotBoard";

    static string InstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName); }
    }
    static string ShortcutPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); }
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        try
        {
            if (args.Length > 0 && args[0].ToLowerInvariant() == "/uninstall") Uninstall();
            else Install();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, AppName + " setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static void Install()
    {
        if (MessageBox.Show("Install " + AppName + "?", AppName + " setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

        foreach (var p in Process.GetProcessesByName("ScreenshotBoard")) { try { p.Kill(); p.WaitForExit(2000); } catch { } }

        Directory.CreateDirectory(InstallDir);
        string exe = Path.Combine(InstallDir, ExeName);
        string unins = Path.Combine(InstallDir, "Uninstall.exe");

        using (var res = Assembly.GetExecutingAssembly().GetManifestResourceStream(ExeName))
        using (var f = File.Create(exe))
            res.CopyTo(f);
        File.Copy(Application.ExecutablePath, unins, true);

        // Start Menu shortcut
        var t = Type.GetTypeFromProgID("WScript.Shell");
        object sh = Activator.CreateInstance(t);
        object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { ShortcutPath });
        Type lt = lnk.GetType();
        lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
        lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { InstallDir });
        lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { AppName });
        lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);

        // "Installed apps" entry
        using (var k = Registry.CurrentUser.CreateSubKey(RegKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", "1.0");
            k.SetValue("Publisher", AppName);
            k.SetValue("InstallLocation", InstallDir);
            k.SetValue("DisplayIcon", exe);
            k.SetValue("UninstallString", "\"" + unins + "\" /uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        if (MessageBox.Show(AppName + " is installed. Launch it now?", AppName + " setup", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            Process.Start(exe);
    }

    static void Uninstall()
    {
        if (MessageBox.Show("Remove " + AppName + "? Your saved screenshot folders are not touched.", AppName + " setup", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

        foreach (var p in Process.GetProcessesByName("ScreenshotBoard")) { try { p.Kill(); p.WaitForExit(2000); } catch { } }
        if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
        Registry.CurrentUser.DeleteSubKeyTree(RegKey, false);

        // This process lives in the install folder, so delete it after we exit.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + InstallDir + "\"")
        { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
        MessageBox.Show(AppName + " was removed.", AppName + " setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
