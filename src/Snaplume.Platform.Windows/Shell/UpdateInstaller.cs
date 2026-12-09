using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Snaplume.Core;

namespace Snaplume.Platform.Windows.Shell;

/// <summary>
/// Updates on Windows. The kind of installation is read from the folder of the executable: the "portable" marker
/// of the zip, the uninstaller Inno Setup leaves in {app} (unins000.exe / unins000.dat), or the MSI product
/// registered with the UpgradeCode of installer/Snaplume.wxs and installed in this folder.
/// </summary>
internal sealed class UpdateInstaller : IUpdateInstaller
{
    /// <summary>UpgradeCode of installer/Snaplume.wxs (never changes).</summary>
    private const string MsiUpgradeCode = "{EF28C5BC-363E-4A3D-A742-48FCC76F3FCF}";

    private readonly Lazy<InstallKind> _kind = new(Detect);

    public InstallKind InstallKind => _kind.Value;

    /// <summary>
    /// installer/Snaplume.iss starts Snaplume again after a silent update started with /RELAUNCH=1; msiexec cannot, so
    /// a hidden PowerShell waits for it and starts Snaplume (see <see cref="StartRelauncher"/>).
    /// </summary>
    public bool InstallerRestartsSnaplume => InstallKind is InstallKind.InnoSetup or InstallKind.Msi;

    private static InstallKind Detect()
    {
        try
        {
            if (AppSettings.IsPortable) return InstallKind.Portable;
            var folder = AppContext.BaseDirectory;
            if (Directory.EnumerateFiles(folder, "unins*.exe").Any() && Directory.EnumerateFiles(folder, "unins*.dat").Any())
                return InstallKind.InnoSetup;
            if (IsMsiInstallation(folder)) return InstallKind.Msi;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Type d'installation de Snaplume", ex);
        }
        return InstallKind.Unknown;
    }

    /// <summary>
    /// An MSI product of Snaplume whose installation folder is this one. Packages built before ARPINSTALLLOCATION
    /// was set do not record their folder: the default one (%ProgramFiles%\Snaplume) is assumed for them.
    /// </summary>
    private static bool IsMsiInstallation(string folder)
    {
        var product = new StringBuilder(39);
        for (uint i = 0; i < 16 && MsiEnumRelatedProducts(MsiUpgradeCode, 0, i, product) == 0; i++)
        {
            var location = ProductInfo(product.ToString(), "InstallLocation");
            if (string.IsNullOrEmpty(location))
                location = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Snaplume");
            if (PathRules.SamePath(location, folder)) return true;
        }
        return false;
    }

    private static string? ProductInfo(string product, string property)
    {
        uint length = 260;
        var value = new StringBuilder((int)length);
        return MsiGetProductInfo(product, property, value, ref length) == 0 ? value.ToString() : null;
    }

    /// <summary>
    /// Inno Setup: silent, with its progress window and no Cancel button (/SP- /SILENT /NOCANCEL); it keeps the
    /// folder, tasks and privileges of the previous installation, closes what still runs from the folder, and
    /// starts Snaplume again (/RELAUNCH=1, see installer/Snaplume.iss). Started through the shell, so that an
    /// installation for all users can ask for elevation.
    /// MSI: msiexec with its basic interface (progress only, /passive); the per-machine package asks for elevation.
    /// Snaplume is started again once msiexec is done (<see cref="StartRelauncher"/>), whether it installed or not.
    /// The package is opened without sharing write, delete or rename, checked against <paramref name="sha256"/> through
    /// that handle, and kept open until the process has started: it cannot be replaced between the check and the start.
    /// </summary>
    public void StartInstaller(string package, string sha256)
    {
        package = Path.GetFullPath(package);
        using var locked = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!HasSha256(locked, sha256))
            throw new UpdateVerificationException($"Somme SHA-256 de {Path.GetFileName(package)} différente avant l'installation");
        switch (InstallKind)
        {
            case InstallKind.InnoSetup:
                Process.Start(new ProcessStartInfo(package)
                {
                    UseShellExecute = true,
                    Arguments = "/SP- /SILENT /NOCANCEL /NORESTART /RELAUNCH=1",
                    WorkingDirectory = Path.GetDirectoryName(package)!,
                })?.Dispose();
                break;
            case InstallKind.Msi:
                var info = new ProcessStartInfo(MsiExec) { UseShellExecute = false };
                foreach (var argument in new[] { "/i", package, "/passive", "/norestart" }) info.ArgumentList.Add(argument);
                using (var msiexec = Process.Start(info))
                {
                    if (msiexec != null) StartRelauncher(msiexec.Id);
                }
                break;
            default:
                throw new NotSupportedException(Loc.T("Errors.NoInstaller", InstallKind));
        }
    }

    /// <summary>
    /// Starts Snaplume again once msiexec (<paramref name="msiexecId"/>) is done: a hidden PowerShell, running as the
    /// user who started the update (never elevated, unlike the installation), waits for it, then starts this executable
    /// with "--restarted" (it waits for this instance to quit). The installation goes on without it if it cannot start.
    /// </summary>
    private static void StartRelauncher(int msiexecId)
    {
        if (Environment.ProcessPath is not { } executable) return;
        try
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Environment.SystemDirectory,
            };
            foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand" })
                info.ArgumentList.Add(argument);
            info.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(RelaunchScript(msiexecId, "msiexec", executable))));
            Process.Start(info)?.Dispose();
        }
        catch (Exception ex)
        {
            ErrorLog.Write("Redémarrage après la mise à jour", ex);
        }
    }

    /// <summary>
    /// Waits while process <paramref name="processId"/> is still <paramref name="processName"/> (an identifier reused by
    /// another program after it ended is not waited for), then starts <paramref name="executable"/> "--restarted".
    /// </summary>
    internal static string RelaunchScript(int processId, string processName, string executable) =>
        $"$p = Get-Process -Id {processId} -ErrorAction SilentlyContinue; " +
        $"if ($p -and $p.ProcessName -eq {PowerShellString(processName)}) {{ $p.WaitForExit() }}; " +
        $"Start-Process -FilePath {PowerShellString(executable)} -ArgumentList '--restarted'";

    /// <summary>Single-quoted PowerShell string: nothing in it is expanded, a quote is doubled.</summary>
    private static string PowerShellString(string value) => "'" + value.Replace("'", "''") + "'";

    /// <summary>SHA-256 of what the stream reads, compared in constant time with the expected hexadecimal value.</summary>
    private static bool HasSha256(Stream stream, string expectedHex)
    {
        byte[] expected;
        try
        {
            expected = Convert.FromHexString(expectedHex);
        }
        catch (FormatException)
        {
            return false;
        }
        return expected.Length == SHA256.HashSizeInBytes && CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), expected);
    }

    public Task<bool> InstallPackageAsync(string package, string sha256) => throw new NotSupportedException(Loc.T("Errors.NotOnThisSystem"));

    public string ManualInstallCommand(string package) =>
        InstallKind == InstallKind.Msi ? $"\"{MsiExec}\" /i \"{package}\"" : $"\"{package}\"";

    /// <summary>By its full path, never an msiexec.exe found in the current folder.</summary>
    private static string MsiExec => Path.Combine(Environment.SystemDirectory, "msiexec.exe");

    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, EntryPoint = "MsiEnumRelatedProductsW")]
    private static extern uint MsiEnumRelatedProducts(string upgradeCode, uint reserved, uint index, StringBuilder productCode);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, EntryPoint = "MsiGetProductInfoW")]
    private static extern uint MsiGetProductInfo(string product, string property, StringBuilder value, ref uint length);
}
