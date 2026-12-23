using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

internal static class HeypointConnector
{
    const uint SearchDllDirectory = 0x100, SearchSystem32 = 0x800;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll")]
    static extern bool FreeLibrary(IntPtr module);

    static int Inspect(string path, string[] names)
    {
        if (!File.Exists(path)) {
            Console.WriteLine("No se encontro la biblioteca en " + path);
            return 2;
        }
        Console.WriteLine("Version del archivo: " + FileVersionInfo.GetVersionInfo(path).FileVersion);
        IntPtr module = LoadLibraryEx(path, IntPtr.Zero, SearchDllDirectory | SearchSystem32);
        if (module == IntPtr.Zero) {
            int code = Marshal.GetLastWin32Error();
            Console.WriteLine("Error de carga {0}: {1}", code, new Win32Exception(code).Message);
            if (code == 126) Console.WriteLine("Puede faltar una dependencia de la DLL.");
            return 3;
        }
        try {
            Console.WriteLine("Carga x64 correcta");
            int found = 0;
            foreach (string name in names) {
                bool present = GetProcAddress(module, name) != IntPtr.Zero;
                if (present) found++;
                Console.WriteLine("{0}: {1}", name, present ? "disponible" : "ausente");
            }
            Console.WriteLine("Funciones detectadas: {0}/{1}", found, names.Length);
            return found == names.Length ? 0 : 4;
        } finally {
            FreeLibrary(module);
        }
    }

    static int Main(string[] args)
    {
        Console.WriteLine("Heypoint | Diagnostico local x64 | Sin conexion al controlador");
        if (!Environment.Is64BitProcess) return 1;
        if (args.Length == 1 && args[0] == "--test") {
            string kernel = Path.Combine(Environment.SystemDirectory, "kernel32.dll");
            return Inspect(kernel, new[]{"GetProcAddress"}) == 0 &&
                Inspect(kernel, new[]{"HeypointMissingExport"}) == 4 &&
                Inspect("", new string[0]) == 2 ? 0 : 1;
        }
        string dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "SmartPSSLite", "dhnetsdk.dll");
        int result = Inspect(dll, new[]{"CLIENT_Init", "CLIENT_GetSDKVersion",
            "CLIENT_LoginWithHighLevelSecurity", "CLIENT_LoginEx2",
            "CLIENT_QueryDevState", "CLIENT_Logout", "CLIENT_Cleanup"});
        Console.WriteLine("Fin del diagnostico. Presione Entrar para salir.");
        if (!Console.IsInputRedirected) Console.ReadLine();
        return result;
    }
}
