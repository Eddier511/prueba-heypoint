#if BRIDGE
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class ConnectorV2
{
#if DIRECT
    const string Endpoint="https://fair-skyblue-meerkat-12.hostingersite.com/api/v4/";
#else
    const string Endpoint="https://fair-skyblue-meerkat-12.hostingersite.com/api/v3/";
#endif
    const int AccessOpen=254;
    [StructLayout(LayoutKind.Explicit,Size=80)]
    struct OpenRequest {
        [FieldOffset(0)] public int size;
        [FieldOffset(4)] public int channel;
        [FieldOffset(8)] public IntPtr target;
        // Bytes 16..47 user ID (empty); 52..79 direction, check, short ID and padding (zero).
        [FieldOffset(48)] public int method;
    }
    delegate int Control(long session,int command,ref OpenRequest input,IntPtr output,int timeout);
    delegate string Call(string action,string id);
    static string RandomToken(){
        byte[] bytes=new byte[16];
        using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        return BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    }
    static string Send(string key,string action,string id,int door,string web){
        var req=(HttpWebRequest)WebRequest.Create(Endpoint+action);
        req.Method="POST";
        req.ContentLength=0;
        req.AllowAutoRedirect=false;
        req.Timeout=5000;
        req.ReadWriteTimeout=5000;
#if DIRECT
        req.Headers["X-Heypoint"]="4";
#else
        req.Headers["X-Heypoint"]="3";
#endif
        req.Headers["X-HP-Key"]=key;
        if(action=="register"){
            req.Headers["X-HP-Web"]=web;
            req.Headers["X-HP-Door"]=door.ToString();
        }
        if(id!=null) req.Headers["X-HP-Id"]=id;
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var reader=new StreamReader(res.GetResponseStream())){
            if(res.StatusCode!=HttpStatusCode.OK) throw new Exception("Respuesta web inesperada.");
            char[] buf=new char[128];
            return new string(buf,0,reader.ReadBlock(buf,0,buf.Length));
        }
    }
#if !DIRECT
    static bool Approve(int door,string name,string reference){
        Console.WriteLine("Alias declarado: {0} | Ref: {1} | Puerta {2}",name,reference,door);
        Console.WriteLine("Compare la referencia con la web. Confirme que el acceso es seguro.");
        Console.WriteLine("Para accionar escriba ABRIR {0} y pulse Enter. Esc cancela. 25 segundos.",door);
        string input="";
        var timer=Stopwatch.StartNew();
        while(timer.ElapsedMilliseconds<25000 && !disconnected){
            if(!Console.KeyAvailable){ Thread.Sleep(80); continue; }
            ConsoleKeyInfo k=Console.ReadKey(true);
            if(k.Key==ConsoleKey.Escape) break;
            if(k.Key==ConsoleKey.Enter){Console.WriteLine(); return input=="ABRIR "+door;}
            if(k.Key==ConsoleKey.Backspace && input.Length>0){
                input=input.Substring(0,input.Length-1); Console.Write("\b \b");
            }else if(k.KeyChar>=32 && k.KeyChar<127 && input.Length<10){
                input+=k.KeyChar; Console.Write(k.KeyChar);
            }
        }
        return false;
    }
    static int ProcessRequest(string message,int door,int channel,long session,Call api,
                              Func<int,string,string,bool> approve,Control control,LastError last){
        string[] p=message.Split('|');
        if(p.Length!=3 || !Regex.IsMatch(p[0],@"\A[a-f0-9]{32}\z") ||
           p[1]!=door.ToString() || !Regex.IsMatch(p[2],@"\A[A-Za-z0-9_.-]{2,24}\z") ||
           door<1 || door>4 || channel<0 || channel>3 || session==0 || disconnected) return 2;
        string request=p[0];
        if(!approve(door,p[2],request.Substring(0,6)) || disconnected){
            Console.WriteLine("Cancelada. Sin orden al controlador.");
            api("cancel",request);
            return 1;
        }
        var timer=Stopwatch.StartNew();
        if(api("claim",request)!="GO|"+request+"|"+door || timer.ElapsedMilliseconds>=5000 || disconnected)
            return 2;
        OpenRequest data=new OpenRequest{size=Marshal.SizeOf(typeof(OpenRequest)),channel=channel,method=1};
        Console.WriteLine("Enviando una sola orden. Si se interrumpe, verifique en el lugar.");
        int ok=control(session,AccessOpen,ref data,IntPtr.Zero,4000);
        if(ok==0) Console.WriteLine("Sin confirmar. SDK 0x{0:X8}. No se reintentara.",last());
        else Console.WriteLine("SDK acepto la orden. Estado fisico desconocido.");
        api(ok!=0?"accepted":"unknown",request);
        return ok!=0 ? 0 : 4;
    }
#endif
    static int Bridge(IntPtr module){
        var init=Bind<Init>(module,"CLIENT_Init");
        var cleanup=Bind<Cleanup>(module,"CLIENT_Cleanup");
        var login=Bind<Login>(module,"CLIENT_LoginWithHighLevelSecurity");
        var control=Bind<Control>(module,"CLIENT_ControlDeviceEx");
        var logout=Bind<Logout>(module,"CLIENT_Logout");
        var last=Bind<LastError>(module,"CLIENT_GetLastError");
        Console.Write("IP privada del controlador: ");
        string ip=Console.ReadLine().Trim();
        if(!PrivateIPv4(ip)) throw new Exception("IPv4 privada invalida.");
        Console.Write("Puerto [37777]: ");
        string value=Console.ReadLine().Trim();
        int port=37777;
        if(value!="" && (!int.TryParse(value,out port)||port<1||port>65535)) throw new Exception("Puerto invalido.");
#if DIRECT
        Console.WriteLine("Equipo {0}:{1} | Cuatro puertas | Apertura directa desde su navegador",ip,port);
        Console.Write("Canales SDK verificados para puertas 1, 2, 3 y 4 en orden (4 digitos distintos del 0 al 3): ");
        string mapping=Console.ReadLine().Trim();
        if(!ValidMap(mapping)) throw new Exception("Asignacion de canales invalida.");
        for(int i=0;i<4;i++)Console.WriteLine("Puerta {0} -> canal SDK {1}",i+1,mapping[i]);
        Console.Write("Escriba DIRECTO para permitir aperturas desde su sesion web por 30 minutos: ");
        if(Console.ReadLine()!="DIRECTO") throw new OperationCanceledException();
#else
        Console.Write("Numero de puerta autorizada en la web (1 a 4): ");
        int door,channel;
        if(!int.TryParse(Console.ReadLine(),out door)||door<1||door>4) throw new Exception("Puerta invalida.");
        Console.Write("Canal SDK confirmado para esa puerta (0 a 3, Enter cancela): ");
        if(!int.TryParse(Console.ReadLine(),out channel)||channel<0||channel>3) throw new OperationCanceledException();
        Console.WriteLine("Equipo {0}:{1} | Puerta web {2} | Canal SDK {3}",ip,port,door,channel);
        Console.Write("Solo con permiso y puerta supervisada, escriba SI para iniciar la sesion: ");
        if(!Confirm(Console.ReadLine())) throw new OperationCanceledException();
#endif
        Console.Write("Usuario del controlador: ");
        string user=Console.ReadLine();
        if(String.IsNullOrWhiteSpace(user)||user.Length>63||Array.Exists(user.ToCharArray(),c=>c<32||c>126))
            throw new Exception("Usuario invalido.");
        if(init(onDisconnect,IntPtr.Zero)==0) throw new Exception("Error de inicio del SDK.");
        long session=0;
        char[] pass=new char[63];
        try{
            int n=Secret(pass),error;
            if(n==0) throw new OperationCanceledException();
            session=Authenticate(login,ip,port,user,pass,n,out error);
            if(session==0) throw new Exception("Login "+error+" SDK 0x"+last().ToString("X8"));
#if DIRECT
            return DirectSession(mapping,session,control,last);
#else
            string key=RandomToken(),web=RandomToken();
            Call api=(action,id)=>Send(key,action,id,door,web);
            if(api("register",null)!="OK") throw new Exception("No se pudo registrar la sesion.");
            Console.WriteLine("Abra https://fair-skyblue-meerkat-12.hostingersite.com/prueba");
            Console.WriteLine("Codigo privado de una sola prueba (5 min): "+web);
            Console.WriteLine("No comparta capturas del codigo. Esc para salir.");
            var timer=Stopwatch.StartNew();
            while(timer.Elapsed.TotalMinutes<5 && !disconnected){
                if(Console.KeyAvailable && Console.ReadKey(true).Key==ConsoleKey.Escape) return 1;
                string message=api("poll",null);
                if(message!="WAIT"){
                    Console.Clear();
                    Console.WriteLine("PRUEBA REAL | {0}:{1} | Puerta {2} | Canal SDK {3}",ip,port,door,channel);
                    return ProcessRequest(message,door,channel,session,api,Approve,control,last);
                }
                Thread.Sleep(1800);
            }
            Console.WriteLine("Tiempo agotado o desconexion. Sin apertura.");
            return 1;
#endif
        } finally {
            Array.Clear(pass,0,pass.Length);
            try { if(session!=0) logout(session); } finally { cleanup(); }
        }
    }
#if !PICKUP
    static int Main(string[] args){
#if DIRECT
        if(args.Length==1 && args[0]=="--test") return TestDirect();
        Console.WriteLine("Heypoint V4 | Control REAL desde la web | Esc detiene la sesion");
#else
        if(args.Length==1 && args[0]=="--test") return TestBridge();
        Console.WriteLine("Heypoint V3 | Prueba REAL supervisada | Una sola solicitud");
#endif
        IntPtr module=IntPtr.Zero;
        try{
            if(!Environment.Is64BitProcess||Console.IsInputRedirected||Console.IsOutputRedirected)
                throw new Exception("Se requiere una consola interactiva x64.");
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SmartPSSLite","dhnetsdk.dll");
            module=LoadLibraryEx(path,IntPtr.Zero,0x100|0x800);
            if(module==IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            return Bridge(module);
        } catch(OperationCanceledException){Console.WriteLine("Cancelado.");return 1;}
          catch(WebException ex){
            var res=ex.Response as HttpWebResponse;
            Console.WriteLine("Fallo de enlace: "+(res==null?ex.Status.ToString():"HTTP "+(int)res.StatusCode));
            return 2;
        } catch(Exception ex){Console.WriteLine("Error: "+ex.Message); return 2;}
        finally{
            if(module!=IntPtr.Zero) FreeLibrary(module);
            Console.WriteLine("Fin de prueba. Presione Entrar para salir.");
            if(!Console.IsInputRedirected) Console.ReadLine();
        }
    }
#endif
#if !DIRECT
    static int TestBridge(){
        int calls=0;
        string id=RandomToken(), msg=id+"|2|operador";
        string result="";
        Control mock=delegate(long session,int cmd,ref OpenRequest data,IntPtr output,int timeout){
            calls++;
            if(session!=42||cmd!=254||data.channel!=3||data.size!=80||data.method!=1||data.target!=IntPtr.Zero)
                throw new Exception("Formato incorrecto");
            return 1;
        };
        Call api=(action,refId)=>{result=action;return "GO|"+refId+"|2";};
        Func<int,string,string,bool> yes=(d,n,r)=>d==2&&r==id.Substring(0,6);
        if(ProcessRequest(msg,1,3,42,api,yes,mock,()=>0)!=2) return 1;
        if(ProcessRequest(msg,2,3,42,api,(d,n,r)=>false,mock,()=>0)!=1||result!="cancel") return 2;
        if(ProcessRequest(msg,2,3,42,(a,b)=>"NO",yes,mock,()=>0)!=2||calls!=0) return 3;
        if(ProcessRequest(msg,2,3,42,api,yes,mock,()=>0)!=0||calls!=1||result!="accepted") return 4;
        Console.WriteLine("OK: control simulado, sin DLL ni red.");
        return 0;
    }
#endif
}
#endif
