// Wechseldatenträger (USB-Stick, SD-Karte) sicher auswerfen – wie "Auswerfen" im Explorer
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SeamlessSlicer
{
    public static class DriveEject
    {
        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
        const uint FSCTL_LOCK_VOLUME = 0x00090018, FSCTL_DISMOUNT_VOLUME = 0x00090020;
        const uint IOCTL_STORAGE_MEDIA_REMOVAL = 0x002D4804, IOCTL_STORAGE_EJECT_MEDIA = 0x002D4808;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ovl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        /// <summary>Liegt der Pfad auf einem Wechseldatenträger? Liefert den Laufwerksbuchstaben ("E:") oder null.</summary>
        public static string RemovableDriveOf(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return null;
                var di = new DriveInfo(root);
                return di.DriveType == DriveType.Removable ? root.TrimEnd('\\') : null;
            }
            catch { return null; }
        }

        /// <summary>Laufwerk sperren, abmelden und auswerfen. true = kann jetzt entfernt werden.</summary>
        public static bool Eject(string drive, out string error)
        {
            error = null;
            if (TryIoctlEject(drive, out error)) return true;
            // Rückfall: Explorer-Befehl "Auswerfen"
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                object shell = Activator.CreateInstance(t);
                object folder = t.InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { 17 });
                object item = folder.GetType().InvokeMember("ParseName", System.Reflection.BindingFlags.InvokeMethod, null, folder, new object[] { drive + "\\" });
                if (item != null)
                {
                    item.GetType().InvokeMember("InvokeVerb", System.Reflection.BindingFlags.InvokeMethod, null, item, new object[] { "Eject" });
                    for (int i = 0; i < 20; i++)
                    {
                        Thread.Sleep(250);
                        try { if (!new DriveInfo(drive + "\\").IsReady) return true; } catch { return true; }
                    }
                }
            }
            catch (Exception ex) { error = error ?? ex.Message; }
            return false;
        }

        static bool TryIoctlEject(string drive, out string error)
        {
            error = null;
            IntPtr h = CreateFile(@"\\.\" + drive, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == new IntPtr(-1)) { error = L10n.F("Laufwerk lässt sich nicht öffnen (Fehler {0}).", Marshal.GetLastWin32Error()); return false; }
            try
            {
                int ret; bool locked = false;
                // Sperren klappt nur, wenn kein Programm mehr eine Datei darauf offen hat -> einige Male versuchen
                for (int i = 0; i < 20 && !locked; i++)
                {
                    locked = DeviceIoControl(h, FSCTL_LOCK_VOLUME, null, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero);
                    if (!locked) Thread.Sleep(250);
                }
                if (!locked) { error = L10n.T("Das Laufwerk wird noch von einem anderen Programm verwendet (z. B. ein offenes Explorer-Fenster)."); return false; }
                if (!DeviceIoControl(h, FSCTL_DISMOUNT_VOLUME, null, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero)) { error = L10n.T("Abmelden fehlgeschlagen."); return false; }
                DeviceIoControl(h, IOCTL_STORAGE_MEDIA_REMOVAL, new byte[] { 0 }, 1, IntPtr.Zero, 0, out ret, IntPtr.Zero);
                if (!DeviceIoControl(h, IOCTL_STORAGE_EJECT_MEDIA, null, 0, IntPtr.Zero, 0, out ret, IntPtr.Zero)) { error = L10n.T("Auswerfen fehlgeschlagen."); return false; }
                return true;
            }
            finally { CloseHandle(h); }
        }
    }
}
