using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Va3mw
{
    // Installs a single-exe program in Program Files, with a Start menu entry in the
    // "VA3MW Tools" folder and an optional desktop shortcut. The same file is used by all
    // VA3MW tools written in C#, so they install alike. C# 5, for the compiler in Windows.
    public class Setup
    {
        public const string Group = "VA3MW Tools";
        const string ElevatedFlag = "--elevated-install", WaitFlag = "--wait-pid";

        readonly string name, description;

        public Setup(string name, string description) { this.name = name; this.description = description; }

        public string Target
        {
            get
            {
                string root = Environment.GetEnvironmentVariable("ProgramW6432");
                if (string.IsNullOrEmpty(root)) root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                return Path.Combine(Path.Combine(root, name), name + ".exe");
            }
        }

        public bool Installed { get { return SamePath(Application.ExecutablePath, Target); } }

        // Call first in Main. Returns true if this process was only the elevated installer and
        // must exit now. Otherwise it waits for the copy that started this one to exit.
        public static bool HandleArguments(string[] args)
        {
            if (args.Length == 4 && args[0] == ElevatedFlag)
            {
                try { CopyProgram(args[1], args[2]); }
                catch (Exception e)
                {
                    Environment.ExitCode = 1;
                    try { File.WriteAllText(args[3], e.Message); } catch (Exception) { }
                }
                return true;
            }
            int at = Array.IndexOf(args, WaitFlag), id;
            if (at >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out id))
            {
                try { using (var p = Process.GetProcessById(id)) p.WaitForExit(15000); }
                catch (Exception e) { if (!(e is ArgumentException || e is InvalidOperationException || e is Win32Exception)) throw; }
            }
            return false;
        }

        // Asks, installs and adds the shortcuts. Returns true if it is installed and the caller
        // should now call StartInstalled and close.
        public bool Install(IWin32Window owner, string warning)
        {
            if (Installed) { Tell(owner, name + " is already installed."); return false; }
            if (!Ask(owner, "Install " + name + " in " + Path.GetDirectoryName(Target) + " and add it to " + Group + " in the Start menu?\n\n" +
                "Windows asks for administrator permission. Your settings are kept. " + name + " then restarts. " + warning +
                "\n\nIf Windows Firewall asks again, allow private networks only.")) return false;
            bool desktop = Ask(owner, "Add a desktop shortcut too?");
            try { CopyElevated(Application.ExecutablePath, Target); }
            catch (Exception e) { Tell(owner, name + " was not installed: " + e.Message); return false; }
            try
            {
                Shortcut(MenuLink, Target);
                // an existing shortcut must not keep starting the old copy
                if (desktop || File.Exists(DesktopLink)) Shortcut(DesktopLink, Target);
            }
            catch (Exception e) { Tell(owner, name + " is installed, but a shortcut could not be created: " + e.Message); }
            return true;
        }

        public void StartInstalled(string arguments)
        {
            Process.Start(new ProcessStartInfo(Target, WaitFlag + " " + Process.GetCurrentProcess().Id + " " + arguments) { UseShellExecute = true });
        }

        public void AddToTools(IWin32Window owner) { AddShortcut(owner, MenuLink, "Added to " + Group + " in the Start menu."); }

        public void AddToDesktop(IWin32Window owner) { AddShortcut(owner, DesktopLink, "Desktop shortcut created."); }

        void AddShortcut(IWin32Window owner, string link, string done)
        {
            try { Shortcut(link, Application.ExecutablePath); }
            catch (Exception e) { done = "The shortcut could not be created: " + e.Message; }
            Tell(owner, done);
        }

        string MenuLink { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Group), name + ".lnk"); } }

        string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk"); } }

        public static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }

        // A program that is running cannot be overwritten, but it can be renamed.
        public static void CopyProgram(string source, string target)
        {
            if (SamePath(source, target)) throw new InvalidOperationException("It is already running from there.");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string fresh = target + ".new", old = target + ".old";
            File.Copy(source, fresh, true);
            if (File.Exists(target))
            {
                File.Delete(old);
                File.Move(target, old);
            }
            try { File.Move(fresh, target); }
            catch (Exception)
            {
                if (File.Exists(old) && !File.Exists(target)) File.Move(old, target);
                throw;
            }
            // Fails while the old copy still runs; the next install removes it.
            try { File.Delete(old); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        static void CopyElevated(string source, string target)
        {
            string result = Path.GetTempFileName();
            try
            {
                var start = new ProcessStartInfo(source, ElevatedFlag + " " + Quote(source) + " " + Quote(target) + " " + Quote(result))
                { Verb = "runas", UseShellExecute = true };
                using (var p = Process.Start(start))
                {
                    p.WaitForExit();
                    if (p.ExitCode == 0) return;
                    string why = File.ReadAllText(result);
                    throw new InvalidOperationException(why.Length > 0 ? why : "the installer failed (code " + p.ExitCode + ")");
                }
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) throw new InvalidOperationException("administrator permission was not given.");
                throw;
            }
            finally { File.Delete(result); }
        }

        // Windows paths cannot contain quotes, and none of these ends in a backslash.
        static string Quote(string path) { return "\"" + path + "\""; }

        public void Shortcut(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            Type type = Type.GetTypeFromProgID("WScript.Shell", true);
            object shell = Activator.CreateInstance(type);
            object s = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
            Set(s, "TargetPath", target);
            Set(s, "WorkingDirectory", Path.GetDirectoryName(target));
            Set(s, "IconLocation", target + ",0");
            Set(s, "Description", description);
            s.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }

        static void Set(object o, string property, string value)
        {
            o.GetType().InvokeMember(property, BindingFlags.SetProperty, null, o, new object[] { value });
        }

        bool Ask(IWin32Window owner, string text)
        {
            return MessageBox.Show(owner, text, "Install " + name, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        void Tell(IWin32Window owner, string text) { MessageBox.Show(owner, text, name); }
    }
}
