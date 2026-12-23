using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

internal static class ConnectorV2
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);

    delegate void Disconnect(long id, IntPtr ip, int port, IntPtr user);
    delegate int Init(Disconnect callback, IntPtr user);
    delegate void Cleanup();
    delegate long Login(IntPtr input, IntPtr output);
    delegate int Query(long id, int type, ref Door info, int size, out int returned, int timeout);
    delegate int Logout(long id);
    delegate uint LastError();
    [StructLayout(LayoutKind.Sequential)]
    struct Door { public int size, channel, state; }
    static volatile bool disconnected;
    static readonly Disconnect onDisconnect = delegate { disconnected = true; };
    static T Bind<T>(IntPtr module, string name) where T:class {
        IntPtr address = GetProcAddress(module, name);
        if (address == IntPtr.Zero) throw new Exception("Falta " + name);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address, typeof(T));
    }

    static bool PrivateIPv4(string value) {
        IPAddress ip;
        if (!IPAddress.TryParse(value,out ip) || ip.AddressFamily != AddressFamily.InterNetwork ||
            ip.ToString()!=value) return false;
        byte[] b=ip.GetAddressBytes();
        return b[0]==10 || (b[0]==172 && b[1]>=16 && b[1]<=31) || (b[0]==192 && b[1]==168);
    }
    static void CheckSite() {
        try {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create("https://fair-skyblue-meerkat-12.hostingersite.com/api/health");
            req.Timeout=5000;
            req.ReadWriteTimeout=5000;
            req.AllowAutoRedirect=false;
            using (var res=(HttpWebResponse)req.GetResponse())
            using (var reader=new StreamReader(res.GetResponseStream())) {
                char[] buf=new char[256];
                string body=new string(buf,0,reader.ReadBlock(buf,0,buf.Length));
                Console.WriteLine(res.StatusCode==HttpStatusCode.OK && body.Trim()=="{\"simulated\":true,\"status\":\"ok\"}"
                  ? "Heypoint web: en linea, simulacion." : "Heypoint web: respuesta inesperada.");
            }
        } catch (WebException ex) {
            using (var response=ex.Response as HttpWebResponse) {
                Console.WriteLine("Heypoint web: {0}. La prueba local puede continuar.",
                    response==null ? ex.Status.ToString() : "HTTP "+(int)response.StatusCode);
            }
        }
    }
    static int Secret(char[] chars) {
        int n=0;
        Console.Write("Clave del controlador (oculta, Esc cancela): ");
        for (;;) {
            var key=Console.ReadKey(true);
            if (key.Key==ConsoleKey.Escape) throw new OperationCanceledException();
            if (key.Key==ConsoleKey.Enter) { Console.WriteLine(); return n; }
            if (key.Key==ConsoleKey.Backspace) { if(n>0) chars[--n]='\0'; continue; }
            if (key.KeyChar==0) continue;
            if (key.KeyChar<32 || key.KeyChar>126 || n>=63)
                throw new Exception("Prueba limitada a 63 caracteres ASCII imprimibles. No se intento el acceso.");
            chars[n++]=key.KeyChar;
        }
    }
    // NetSDK x64: IP[64], port, user[64], password[64], TCP, padding, pointer, TLS.
    const int InputSize=224, OutputSize=240, DoorState=0x0159;
    static long Authenticate(Login login, string ip, int port, string user, char[] password, int count, out int error) {
        byte[] input=new byte[InputSize], output=new byte[OutputSize];
        GCHandle a=GCHandle.Alloc(input,GCHandleType.Pinned);
        GCHandle b=GCHandle.Alloc(output,GCHandleType.Pinned);
        try {
            Buffer.BlockCopy(BitConverter.GetBytes(InputSize),0,input,0,4);
            Encoding.ASCII.GetBytes(ip,0,ip.Length,input,4);
            Buffer.BlockCopy(BitConverter.GetBytes(port),0,input,68,4);
            Encoding.ASCII.GetBytes(user,0,user.Length,input,72);
            Encoding.ASCII.GetBytes(password,0,count,input,136);
            Buffer.BlockCopy(BitConverter.GetBytes(OutputSize),0,output,0,4);
            long id=login(a.AddrOfPinnedObject(),b.AddrOfPinnedObject());
            error=BitConverter.ToInt32(output,104);
            return id;
        } finally {
            Array.Clear(input,0,input.Length);
            Array.Clear(output,0,output.Length);
            Array.Clear(password,0,password.Length);
            b.Free(); a.Free();
        }
    }
    static string State(int channel, Door d, int length) {
        if (d.channel!=channel) return "sin confirmar (canal distinto)";
        if (d.size!=12) return "sin confirmar (estructura)";
        if (length!=12) return "sin confirmar (longitud)";
        switch(d.state) {
            case 1: return "abierta";
            case 2: return "cerrada";
            case 3: return "apertura anormal";
            case 0: return "sin confirmar (estado 0)";
            default: return "sin confirmar (codigo desconocido)";
        }
    }
    static int ReadDoors(Query query, LastError last, long id) {
        int confirmed=0;
        for (int i=0;i<4 && !disconnected;i++) {
            Door d=new Door {size=12,channel=i};
            int len;
            int ok=query(id,DoorState,ref d,12,out len,3000);
            string status=ok==0 ? "sin confirmar, SDK 0x"+last().ToString("X8") :
                disconnected ? "sin confirmar" : State(i,d,len);
            if (!status.StartsWith("sin confirmar")) confirmed++;
            Console.WriteLine("Canal SDK {0} | sensor: {1}",i,status);
            if (ok!=0) Console.WriteLine("  len={0} size={1} canal={2} estado={3}",len,d.size,d.channel,d.state);
        }
        if (disconnected) Console.WriteLine("Conexion interrumpida.");
        Console.WriteLine("Sensores con lectura: {0}/4. Verifique los canales en SmartPSS.",confirmed);
        return confirmed==4 && !disconnected ? 0 : 4;
    }
    static bool Confirm(string value) {
        string answer=(value ?? "").Trim();
        return String.Equals(answer,"si",StringComparison.OrdinalIgnoreCase) ||
               String.Equals(answer,"s\u00ed",StringComparison.OrdinalIgnoreCase);
    }
    static int Run(IntPtr module) {
        var init=Bind<Init>(module,"CLIENT_Init");
        var cleanup=Bind<Cleanup>(module,"CLIENT_Cleanup");
        var login=Bind<Login>(module,"CLIENT_LoginWithHighLevelSecurity");
        var query=Bind<Query>(module,"CLIENT_QueryDevState");
        var logout=Bind<Logout>(module,"CLIENT_Logout");
        var last=Bind<LastError>(module,"CLIENT_GetLastError");
        CheckSite();
        Console.Write("IP privada del controlador: ");
        string ip=Console.ReadLine().Trim();
        if (!PrivateIPv4(ip)) throw new Exception("IPv4 privada invalida.");
        Console.Write("Puerto [37777]: ");
        string value=Console.ReadLine().Trim();
        int port=37777;
        if (value!="" && (!int.TryParse(value,out port) || port<1 || port>65535))
            throw new Exception("Puerto invalido.");
        Console.WriteLine("Destino: {0}:{1}. Escriba SI para consultar solo sensores.",ip,port);
        if (!Confirm(Console.ReadLine())) throw new OperationCanceledException();
        Console.Write("Usuario del controlador: ");
        string user=Console.ReadLine();
        if (String.IsNullOrWhiteSpace(user) || user.Length>63 || Array.Exists(user.ToCharArray(), c=>c<32 || c>126))
            throw new Exception("Usuario invalido. Use hasta 63 caracteres ASCII.");
        if (init(onDisconnect,IntPtr.Zero)==0) throw new Exception("Fallo CLIENT_Init: 0x"+last().ToString("X8"));
        char[] password=new char[63];
        long id=0;
        try {
            int count=Secret(password);
            if(count==0) throw new OperationCanceledException();
            int error;
            id=Authenticate(login,ip,port,user,password,count,out error);
            if(id==0) {
                Console.WriteLine("Acceso fallido. Login {0}, SDK 0x{1:X8}. Sin reintentos.",error,last());
                return 3;
            }
            Console.WriteLine("Sesion iniciada. Consultando sensores una vez.");
            return ReadDoors(query,last,id);
        } finally {
            Array.Clear(password,0,password.Length);
            try {
                if(id!=0) Console.WriteLine(logout(id)!=0 ? "Sesion cerrada." : "Cierre de sesion sin confirmar.");
            } finally { cleanup(); }
        }
    }
    static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--test") return Test();
        Console.WriteLine("Heypoint V2.1 | Windows x64 | Solo lectura | Sin aperturas");
        IntPtr module=IntPtr.Zero;
        try {
            if(!Environment.Is64BitProcess || Console.IsInputRedirected) throw new Exception("Use una consola x64 interactiva.");
            string dll=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SmartPSSLite","dhnetsdk.dll");
            module=LoadLibraryEx(dll,IntPtr.Zero,0x100|0x800);
            if(module==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            return Run(module);
        } catch(OperationCanceledException) { Console.WriteLine("Cancelado."); return 1; }
          catch(Exception ex) { Console.WriteLine("Error: "+ex.Message); return 2; }
        finally {
            if(module!=IntPtr.Zero) FreeLibrary(module);
            Console.WriteLine("Fin. Presione Entrar para salir.");
            if(!Console.IsInputRedirected) Console.ReadLine();
        }
    }
    static int Test() {
        if (!PrivateIPv4("192.168.1.2") || PrivateIPv4("8.8.8.8") || PrivateIPv4("127.0.0.1") ||
            Marshal.SizeOf(typeof(Door))!=12 || IntPtr.Size!=8) return 1;
        int err,calls=0;
        char[] pass="demo".ToCharArray();
        long id=Authenticate(delegate(IntPtr a,IntPtr b) {
            calls++;
            if (Marshal.ReadInt32(a)!=224 || Marshal.ReadInt32(b)!=240 || Marshal.ReadInt32(a,68)!=37777 ||
                Marshal.PtrToStringAnsi(IntPtr.Add(a,72))!="test" || Marshal.PtrToStringAnsi(IntPtr.Add(a,136))!="demo") return 0;
            Marshal.WriteInt32(b,104,17);
            return 42;
        },"10.0.0.1",37777,"test",pass,4,out err);
        if(id!=42 || err!=17 || calls!=1 || pass[0]!=0) return 2;
        int index=0;
        Query fake=delegate(long handle,int type,ref Door d,int size,out int len,int wait) {
            if(handle!=42 || type!=0x159 || index++!=d.channel) throw new Exception();
            len=size; d.state=d.channel%3+1; return 1;
        };
        if(ReadDoors(fake,delegate{return 0;},id)!=0 || index!=4) return 3;
        Door sample=new Door{size=12,channel=0,state=2};
        if(State(0,sample,0)!="sin confirmar (longitud)" || State(1,sample,12)!="sin confirmar (canal distinto)" || State(0,sample,12)!="cerrada") return 4;
        sample.state=0;
        if(State(0,sample,12)!="sin confirmar (estado 0)") return 5;
        sample.size=4;
        if(State(0,sample,12)!="sin confirmar (estructura)") return 6;
        if(!Confirm(" si ") || !Confirm("S\u00cd") || Confirm("no") || Confirm(null)) return 7;
        Query unknown=delegate(long handle,int type,ref Door d,int size,out int len,int wait) {
            len=d.channel==0 ? 0 : size;
            return 1;
        };
        if(ReadDoors(unknown,delegate{return 0;},id)!=4) return 8;
        Console.WriteLine("OK: pruebas simuladas sin red.");
        return 0;
    }
}
