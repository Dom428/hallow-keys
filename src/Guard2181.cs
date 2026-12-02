// Hallow Keys 2.18.1 - the guard that keeps test builds away from the real vault (%APPDATA%\HallowKeys).
// The real folder is only ever used by the installed app: HallowKeys.exe running from %LOCALAPPDATA%\Programs\Hallow Keys, with no
// developer test variable set. Everything else either has its own test folder (HALLOW_KEYS_TESTDIR, which may never be or sit inside the
// real folder) or is refused with a clear message - a test run that forgot its test folder stops instead of opening, changing or
// replacing the real vault. --snap (screenshots of made-up data) without a test folder uses a throwaway folder in %TEMP%.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace HallowKeys
{
    public class KeysGuardException : InvalidOperationException
    {
        public KeysGuardException(string m) : base(m) { }
    }

    public static class KeysGuard
    {
        public const int ExitRefused = 3;
        // set by a test run: any of these without HALLOW_KEYS_TESTDIR means "a test that forgot its test folder"
        static readonly string[] TestVars = { "HALLOW_KEYS_CRASHTEST", "HALLOW_KEYS_HELLO_STUB", "HALLOW_KEYS_API", "HALLOW_KEYS_REGROOT",
            "HALLOW_KEYS_PWNED", "HALLOW_KEYS_BREACH_API", "HALLOW_KEYS_STANDIN" };   // the last three point the network at test stand-ins
        public static bool IsTestVar(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var n = name.ToUpperInvariant();
            return n != "HALLOW_KEYS_TESTDIR" && (n.StartsWith("HALLOW_KEYS_TEST") || TestVars.Contains(n));
        }
        // the decision itself, with everything it depends on passed in (the tests call this directly)
        //   env: the environment (name -> value), exe: the running program's full path, snap: --snap given
        //   returns the folder to use, or null with why in error
        public static string Decide(Func<string, string> env, string exe, bool snap, string appData, string localAppData, string temp, out string error)
        {
            error = null;
            var real = Full(Path.Combine(appData, "HallowKeys"));
            var td = env("HALLOW_KEYS_TESTDIR");
            if (!string.IsNullOrEmpty(td))
            {
                string dir;
                try { dir = Full(Path.Combine(td, "HallowKeys")); td = Full(td); }
                catch (Exception e) { error = "HALLOW_KEYS_TESTDIR isn't a usable folder (" + e.Message + ")."; return null; }
                if (Same(td, real) || Inside(td, real) || Same(dir, real) || Inside(dir, real) || LooksReal(td) || LooksReal(dir))
                { error = "HALLOW_KEYS_TESTDIR points at the real Hallow Keys folder (" + real + "). Tests need their own empty folder somewhere else."; return null; }
                return dir;
            }
            var set = AllTestVars(env);
            if (set.Length > 0)
            { error = "Hallow Keys refused to start: " + string.Join(", ", set) + " is set but HALLOW_KEYS_TESTDIR isn't, so this looks like a test run without its test folder. Set HALLOW_KEYS_TESTDIR to an empty temp folder - the real vault is never used by tests."; return null; }
            if (snap) return Full(Path.Combine(temp, "HallowKeysSnap"));   // made-up data only; nothing real is read or written
            var installed = Full(Path.Combine(localAppData, "Programs", "Hallow Keys"));
            string exeDir = null;
            try { exeDir = string.IsNullOrEmpty(exe) ? null : Full(Path.GetDirectoryName(exe)); } catch { }
            if (exeDir == null || !Same(exeDir, installed))
            { error = "Hallow Keys refused to start: this copy runs from " + (exeDir ?? "an unknown folder") + ", not from the installed app's folder (" + installed + "). Only the installed Hallow Keys opens your vault; to try a build, set HALLOW_KEYS_TESTDIR to an empty temp folder."; return null; }
            return real;
        }
        static string[] AllTestVars(Func<string, string> env)
        {
            // the named ones, plus any HALLOW_KEYS_TEST* in the real environment
            var names = new System.Collections.Generic.List<string>(TestVars);
            if (env == RealEnv)
            {
                names.AddRange(Environment.GetEnvironmentVariables().Keys.Cast<object>().Select(k => k.ToString()).Where(IsTestVar));
            }
            else foreach (var n in KnownTestVars) names.Add(n);
            return names.Distinct(StringComparer.OrdinalIgnoreCase).Where(n => IsTestVar(n) && !string.IsNullOrEmpty(env(n))).OrderBy(n => n).ToArray();
        }
        // the test hooks the app knows (for Decide called with a made-up environment)
        public static readonly string[] KnownTestVars = { "HALLOW_KEYS_TEST_UNLOCK", "HALLOW_KEYS_TEST_NOSHOW", "HALLOW_KEYS_TEST_FOREGROUND", "HALLOW_KEYS_TEST_CHOOSE", "HALLOW_KEYS_TEST_ICONS",
            "HALLOW_KEYS_TEST_DEVICE", "HALLOW_KEYS_TEST_WELLKNOWN", "HALLOW_KEYS_TEST_STRICTCALLER", "HALLOW_KEYS_TEST_BROWSERS" };
        public static readonly Func<string, string> RealEnv = Environment.GetEnvironmentVariable;

        static string Full(string p) { return Path.GetFullPath(p).TrimEnd('\\', '/'); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Inside(string a, string b) { return a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase); }
        // the same folder reached another way (\\localhost\c$\...\AppData\Roaming\HallowKeys, a mapped drive...)
        static bool LooksReal(string p) { return p.EndsWith(@"\AppData\Roaming\HallowKeys", StringComparison.OrdinalIgnoreCase) || p.IndexOf(@"\AppData\Roaming\HallowKeys\", StringComparison.OrdinalIgnoreCase) >= 0; }

        // ---- the running app
        static string exePath;
        public static bool SnapMode;   // set by Main for --snap (before anything asks for the folder)
        static string Exe()
        {
            if (exePath != null) return exePath;
            return exePath = FindExe();
        }
        static string FindExe()
        {
            try { var a = System.Reflection.Assembly.GetEntryAssembly(); if (a != null) return a.Location; } catch { }
            try { return System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName; } catch { return null; }
        }
        // worked out on every call: the tests change HALLOW_KEYS_TESTDIR while running
        static string Run(out string err)
        {
            return Decide(RealEnv, Exe(), SnapMode || Snap.On, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Path.GetTempPath(), out err);
        }
        // null when this process may use its data folder; otherwise the clear message
        public static string Error { get { string err; Run(out err); return err; } }
        // the data folder (KeysSettings.Dir) - throws instead of ever falling back to the real folder
        public static string Dir { get { string err; var d = Run(out err); if (d == null) throw new KeysGuardException(err); return d; } }

        // Main's check: says why on stderr when someone is reading it (tests, a console), otherwise in a message box; never a box for
        // the browser host or the command line
        [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
        public static int Refuse(string why, bool quiet)
        {
            var h = GetStdHandle(-12);
            bool redirected = h != IntPtr.Zero && h != new IntPtr(-1);
            if (redirected) { try { using (var e = new StreamWriter(Console.OpenStandardError())) e.WriteLine(why); } catch { } }
            else if (!quiet) { try { System.Windows.MessageBox.Show(   // last resort, allowed: no Application or theme yet (see Dialog2263.cs)
                why, "Hallow Keys - test build", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning); } catch { } }
            return ExitRefused;
        }
    }
}
