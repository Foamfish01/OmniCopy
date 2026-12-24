using System;
using System.Text;
using System.IO;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

[assembly:TargetFramework(".NETFramework,Version=v4.8")]

namespace OmniCopy {
    internal static class Program {
        internal const string Origin = "chrome-extension://hhjeheiehpnodliafmmfbofncibgbmgc/";
        internal const string Host = "io.github.foamfish01.omnicopy";
        internal static readonly string Home =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OmniCopy");
        internal static readonly string Cache = Path.Combine(Home, "Cache");
        internal static string Addon {
            get { return Path.Combine(Home, "extension"); }
        }
        internal static string Installed {
            get { return Path.Combine(Home, "OmniCopy.exe"); }
        }
        internal static readonly string[] Browsers = { @"Google\Chrome", @"Microsoft\Edge", "Chromium" };
        internal static JavaScriptSerializer Json() {
            return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 12 };
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        internal static void PrepareGraphics() {
            // Keep the system PDF renderer loaded until after WPF tears down its graphics resources.
            // Loading it after the first WPF render can fail fast (0xc0000409) at process exit.
            const uint SearchSystem32 = 0x800;
            LoadLibraryEx("Windows.Data.Pdf.dll", IntPtr.Zero, SearchSystem32);
        }

        [STAThread]
        static int Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == Origin) {
                using (var app = new NativeSession(Console.OpenStandardInput(), Console.OpenStandardOutput())) {
                    Application.Run(app);
                }
                return 0;
            }
            if (args.Length != 0)
                return 2;
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            PrepareGraphics();
            var shell =
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose };
            shell.Run(new Setup().Window);
            return 0;
        }
        internal static string Manifest(string path) {
            return Json().Serialize(new { name = Host, description = "OmniCopy smart paste", path = path,
                                          type = "stdio", allowed_origins = new[] { Origin } });
        }
        internal static Stream FontStream() {
            var app = Assembly.GetExecutingAssembly();
            return new System.Resources.ResourceManager(app.GetName().Name + ".g", app)
                .GetStream("fonts/misans-medium.ttf");
        }
        internal static int Unpack(string dir) {
            var assembly = Assembly.GetExecutingAssembly();
            int count = 0;
            foreach (string name in assembly.GetManifestResourceNames()) {
                if (!name.StartsWith("addon/", StringComparison.Ordinal))
                    continue;
                string file = Path.GetFullPath(Path.Combine(dir, name.Substring(6).Replace('/', '\\')));
                if (!file.StartsWith(Path.GetFullPath(dir) + Path.DirectorySeparatorChar,
                                     StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Invalid resource path");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using (var input = assembly.GetManifestResourceStream(name)) using (
                    var output = new FileStream(file, FileMode.Create, FileAccess.Write)) input.CopyTo(output);
                count++;
            }
            if (count < 1 || !File.Exists(Path.Combine(dir, "manifest.json")))
                throw new InvalidDataException("Missing packaged extension");
            // The launcher and the installed extension share a single embedded MiSans face.
            using (var input = FontStream()) using (
                var output = File.Create(Path.Combine(dir, "MiSans-Medium.ttf"))) input.CopyTo(output);
            return count + 1;
        }
        internal static void CleanCache(bool all) {
            if (!Directory.Exists(Cache))
                return;
            foreach (var d in Directory.GetDirectories(Cache)) {
                Guid ignored;
                if (!Guid.TryParseExact(Path.GetFileName(d), "N", out ignored))
                    continue;
                try {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0)
                        continue;
                    if (!all && Directory.GetLastWriteTimeUtc(d) > DateTime.UtcNow.AddDays(-1))
                        continue;
                    foreach (var f in Directory.GetFiles(d, "OmniCopy-*.png"))
                        File.Delete(f);
                    if (Directory.GetFileSystemEntries(d).Length == 0)
                        Directory.Delete(d);
                } catch (IOException) {
                } catch (UnauthorizedAccessException) {
                }
            }
        }
    }
    internal sealed partial class Setup {
        static readonly string config = Path.Combine(Program.Home, Program.Host + ".json");
        readonly string source = Application.ExecutablePath;
        internal static string RegistryPath(string browser) {
            return @"Software\" + browser + @"\NativeMessagingHosts\" + Program.Host;
        }
        internal static void InstallFrom(string source) {
            Directory.CreateDirectory(Program.Home);
            if (!string.Equals(source, Program.Installed, StringComparison.OrdinalIgnoreCase))
                File.Copy(source, Program.Installed, true);
            Program.Unpack(Program.Addon);
            File.WriteAllText(config, Program.Manifest(Program.Installed), new UTF8Encoding(false));
            foreach (var browser in Program.Browsers)
                using (var key = Registry.CurrentUser.CreateSubKey(RegistryPath(browser)))
                    key.SetValue("", config);
        }
        internal static void Unregister() {
            foreach (var browser in Program.Browsers) {
                string path = RegistryPath(browser);
                bool own;
                using (var key = Registry.CurrentUser.OpenSubKey(path)) own =
                    key != null && (string)key.GetValue("") == config;
                if (own)
                    Registry.CurrentUser.DeleteSubKey(path, false);
            }
            Program.CleanCache(true);
            File.Delete(config);
        }
    }
}
