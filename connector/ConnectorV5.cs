#if PICKUP
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;


internal static partial class ConnectorV2
{
    const string BaseUrl="https://fair-skyblue-meerkat-12.hostingersite.com/api/v5/";
    const string Symbols="ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Heypoint","Retiros");
    static readonly string Config=Path.Combine(Folder,"local.bin");
    static readonly string Catalog=Path.Combine(Folder,"productos.txt");
    static string LogFile=Path.Combine(Folder,"estado.txt");
    static readonly string RunID=RandomToken();
    static DateTime cooldown=DateTime.MinValue;

    static void Log(string s){
        string line=DateTime.Now.ToString("s")+" "+s;
        Console.WriteLine(line);
        if(File.Exists(LogFile)&&new FileInfo(LogFile).Length>1000000)File.WriteAllText(LogFile,"");
        File.AppendAllText(LogFile,line+Environment.NewLine);
    }
    static string HashTicket(string code){
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(code))).Replace("-","").ToLowerInvariant();
    }
    static string NewTicket(){
        byte[] bytes=new byte[12];
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
        char[] text=new char[12];
        for(int i=0;i<12;i++)text[i]=Symbols[bytes[i]&31];
        return new string(text);
    }
    static void Save(string path,string data){
        byte[] clear=Encoding.UTF8.GetBytes(data);
        try{
            byte[] blob=ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser);
            string temp=Path.Combine(Folder,Path.GetRandomFileName());
            File.WriteAllBytes(temp,blob);
            if(File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally {Array.Clear(clear,0,clear.Length);}
    }
    static string Read(string path){
        byte[] clear=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(clear);}
        finally{Array.Clear(clear,0,clear.Length);}
    }
    static string[] GetConfig(){
        string[] config=Read(Config).Split('\n');
        if(config.Length!=6||!PrivateIPv4(config[0])||!ValidMap(config[2])||
            !Regex.IsMatch(config[5],@"\A[a-f0-9]{64}\z"))throw new Exception("Configuracion invalida.");
        return config;
    }
    static Dictionary<string,int> Products(){
        var products=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in File.ReadAllLines(Catalog)){
            if(String.IsNullOrWhiteSpace(line)||line.StartsWith("#"))continue;
            string[] p=line.Split('=');
            if(p.Length!=2||!Regex.IsMatch(p[0],@"\A[A-Za-z0-9._-]{1,48}\z")||
                !Regex.IsMatch(p[1],@"\A[1-4]\z")||products.ContainsKey(p[0]))
                throw new Exception("Revise productos.txt. Use un SKU unico por linea, por ejemplo DEMO1=1.");
            products.Add(p[0],int.Parse(p[1]));
        }
        return products;
    }
    static void Setup(){
        if(File.Exists(Config)){
            Console.Write("Escriba CAMBIAR para reemplazar la configuracion e invalidar los retiros pendientes: ");
            if(Console.ReadLine()!="CAMBIAR")return;
        }
        Console.Write("IP privada del controlador: ");
        string ip=Console.ReadLine().Trim();
        if(!PrivateIPv4(ip))throw new Exception("IP invalida.");
        Console.Write("Puerto [37777]: ");
        string raw=Console.ReadLine().Trim();
        int port=37777;
        if(raw!=""&&(!int.TryParse(raw,out port)||port<1||port>65535))throw new Exception("Puerto invalido.");
        Console.Write("Canales SDK para puertas 1,2,3,4 [0132]: ");
        string mapping=Console.ReadLine().Trim();
        if(mapping=="")mapping="0132";
        if(!ValidMap(mapping))throw new Exception("Verifique la asignacion.");
        for(int i=0;i<4;i++)Console.WriteLine("Puerta {0} -> canal SDK {1}",i+1,mapping[i]);
        Console.Write("Usuario Dahua: ");
        string user=Console.ReadLine();
        if(String.IsNullOrWhiteSpace(user)||user.Length>63||Array.Exists(user.ToCharArray(), c=>c<32||c>126))
            throw new Exception("Usuario invalido.");
        char[] pass=new char[63];
        try{
            int n=Secret(pass);
            if(n==0)throw new OperationCanceledException();
            Console.Write("Escriba RETIROS para habilitar la apertura de una puerta por codigo: ");
            if(Console.ReadLine()!="RETIROS")return;
            string key=File.Exists(Config)?GetConfig()[5]:RandomToken()+RandomToken();
            foreach(string path in Directory.GetFiles(Folder,"*.ticket"))File.Move(path,path+".invalid");
            Save(Config,String.Join("\n",ip,port.ToString(),mapping,user,new string(pass,0,n),key));
            if(!File.Exists(Catalog))File.WriteAllText(Catalog,"# SKU=puerta. Sustituya estos ejemplos por sus productos.\r\nDEMO1=1\r\nDEMO2=2\r\nDEMO3=3\r\nDEMO4=4\r\n");
            Console.WriteLine("Variable privada de Hostinger HEYPOINT_CONNECTOR_KEY (copie solo el valor):");
            Console.WriteLine(key);
            Console.WriteLine("No la comparta ni la incluya en capturas. Catalogo: "+Catalog);
        }finally{Array.Clear(pass,0,pass.Length);}
    }
    static string[] Ticket(string path){
        string[] fields=Read(path).Split('|');
        if(fields.Length!=4||fields[0]!=Path.GetFileNameWithoutExtension(path)||
           !Regex.IsMatch(fields[0],@"\A[a-f0-9]{64}\z")||!Regex.IsMatch(fields[2],@"\A[1-4]\z"))
           throw new Exception("Retiro invalido.");
        return fields;
    }
    static List<string> Inventory(){
        var hashes=new List<string>();
        foreach(string path in Directory.GetFiles(Folder,"*.ticket")){
            var t=Ticket(path);
            if(long.Parse(t[3])<=DateTime.UtcNow.Ticks){
                try{File.Move(path,path+".expired");}catch(FileNotFoundException){}
                continue;
            }
            hashes.Add(t[0]);
        }
        return hashes;
    }
    static void Issue(){
        GetConfig();
        var products=Products();
        if(Inventory().Count>=32)throw new Exception("Maximo 32 pendientes.");
        foreach(var pair in products)Console.WriteLine("{0} -> puerta {1}",pair.Key,pair.Value);
        Console.Write("SKU del producto: ");
        string sku=Console.ReadLine().Trim();
        int door;
        if(!products.TryGetValue(sku,out door))throw new Exception("SKU desconocido.");
        Console.Write("Producto {0}, puerta {1}. Escriba SI para emitir un retiro REAL: ",sku,door);
        if(!Confirm(Console.ReadLine()))return;
        string code=NewTicket(),hash=HashTicket(code);
        var expires=DateTime.UtcNow.AddMinutes(15);
        Save(Path.Combine(Folder,hash+".ticket"),String.Join("|",hash,sku,door.ToString(),expires.Ticks.ToString()));
        Console.WriteLine("Codigo de un uso: {0}-{1}-{2} | Vence {3:HH:mm:ss}",code.Substring(0,4),code.Substring(4,4),code.Substring(8),expires.ToLocalTime());
        Console.WriteLine("Entregue el codigo solo al cliente. Espere unos segundos para la sincronizacion.");
    }
    static int Consume(string code,Dictionary<string,int> products){
        if(!Regex.IsMatch(code,@"\A[A-HJ-NP-Z2-9]{12}\z"))return 0;
        string path=Path.Combine(Folder,HashTicket(code)+".ticket");
        if(!File.Exists(path))return 0;
        string[] t=Ticket(path);
        int door;
        if(long.Parse(t[3])<=DateTime.UtcNow.Ticks||!products.TryGetValue(t[1],out door)||door.ToString()!=t[2])return 0;
        // Commit consumption before the single SDK call. Never replay after a crash.
        File.Move(path,path+".used");
        return door;
    }
    static string Post(string key,string action,string stock,string reference,int door){
        var req=(HttpWebRequest)WebRequest.Create(BaseUrl+action);
        req.Method="POST";req.ContentLength=0;req.AllowAutoRedirect=false;
        req.Timeout=5000;req.ReadWriteTimeout=5000;
        req.Headers["X-Heypoint"]="5";
        req.Headers["X-HP-Key"]=key;
        req.Headers["X-HP-Run"]=RunID;
        if(stock!="")req.Headers["X-HP-Stock"]=stock;
        if(reference!=null)req.Headers["X-HP-Ref"]=reference;
        if(door!=0)req.Headers["X-HP-Door"]=door.ToString();
        using(var response=(HttpWebResponse)req.GetResponse())
        using(var reader=new StreamReader(response.GetResponseStream())){
            if(response.StatusCode!=HttpStatusCode.OK)throw new WebException("HTTP");
            char[] buffer=new char[128];
            return new string(buffer,0,reader.ReadBlock(buffer,0,buffer.Length));
        }
    }
    static bool Stop(int delay){
        var timer=Stopwatch.StartNew();
        do{
            if(!Console.IsInputRedirected&&Console.KeyAvailable&&Console.ReadKey(true).Key==ConsoleKey.Escape)return true;
            Thread.Sleep(100);
        }while(timer.ElapsedMilliseconds<delay);
        return false;
    }
    static bool Serve(long session,string[] config,Control control,LastError last){
        string key=config[5];
        bool connected=false;
        int backoff=2000;
        var seen=new HashSet<string>();
        while(!disconnected){
            try{
                string stock=String.Join(",",Inventory());
                var timer=Stopwatch.StartNew();
                string msg=Post(key,"poll",stock,null,0);
                if(!connected)Log("Web en linea. Esperando retiros. Esc para detener.");
                connected=true;
                backoff=2000;
                if(msg!="WAIT"){
                    string[] parts=msg.Split('|');
                    if(parts.Length!=2||!Regex.IsMatch(parts[0],@"\A[a-f0-9]{32}\z"))throw new Exception("Respuesta invalida.");
                    int door=(disconnected||timer.ElapsedMilliseconds>=4500||DateTime.UtcNow<cooldown||seen.Contains(parts[0]))?0:Consume(parts[1],Products());
                    if(door==0)Post(key,"expired","",parts[0],0);
                    else{
                        cooldown=DateTime.UtcNow.AddSeconds(11);
                        Call report=delegate(string action,string reference){
                            Log("Puerta "+door+" | "+action+" | "+reference.Substring(0,8));
                            return Post(key,action,"",reference,door);
                        };
                        if(!ExecuteDirect(parts[0]+"|"+door+"|retiro",config[2],session,seen,report,control,last))
                            throw new Exception("Resultado incierto. Verifique el equipo antes de reiniciar.");
                        cooldown=DateTime.UtcNow.AddSeconds(10);
                    }
                }
                if(Stop(2000))return true;
            }catch(WebException ex){
                var response=ex.Response as HttpWebResponse;
                int status=response==null?0:(int)response.StatusCode;
                if(response!=null)response.Dispose();
                if(status==401)throw new Exception("Revise HEYPOINT_CONNECTOR_KEY en Hostinger.");
                if(connected||backoff==2000)Log("Web sin conexion ("+status+"). Reconectando sin repetir ordenes.");
                connected=false;
                if(Stop(backoff))return true;
                backoff=Math.Min(backoff*2,30000);
            }
        }
        return false;
    }
    static void RunAgent(){
        string[] c=GetConfig();
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"SmartPSSLite","dhnetsdk.dll");
        IntPtr module=LoadLibraryEx(path,IntPtr.Zero,0x100|0x800);
        if(module==IntPtr.Zero)throw new Exception("No se pudo cargar SmartPSSLite.");
        try{
            var init=Bind<Init>(module,"CLIENT_Init");
            var cleanup=Bind<Cleanup>(module,"CLIENT_Cleanup");
            var login=Bind<Login>(module,"CLIENT_LoginWithHighLevelSecurity");
            var logout=Bind<Logout>(module,"CLIENT_Logout");
            var control=Bind<Control>(module,"CLIENT_ControlDeviceEx");
            var last=Bind<LastError>(module,"CLIENT_GetLastError");
            if(init(onDisconnect,IntPtr.Zero)==0)throw new Exception("Error de inicio SDK.");
            try{
                while(true){
                    disconnected=false;
                    int error;
                    long session=Authenticate(login,c[0],int.Parse(c[1]),c[3],c[4].ToCharArray(),c[4].Length,out error);
                    if(session==0){
                        // SDK login error 7: device connection failed. Other failures require review.
                        if(error!=7)throw new Exception("Login fallido "+error+". Revise el equipo. Sin reintentos de credenciales.");
                        Log("Controlador sin conexion. Esperando 60 segundos.");
                        if(Stop(60000))return;
                        continue;
                    }
                    try{
                        Log("Sesion del controlador iniciada.");
                        if(Serve(session,c,control,last))return;
                    }finally{
                        logout(session);
                        try{Post(c[5],"stop","",null,0);}catch(WebException){}
                    }
                    Log("Se perdio la conexion del controlador.");
                    if(Stop(30000))return;
                }
            }finally{cleanup();}
        }finally{FreeLibrary(module);}
    }
    static int TestPickup(){
        if(TestDirect()!=0||Symbols.Length!=32)return 1;
        Folder=Path.Combine(Path.GetTempPath(),Path.GetRandomFileName());
        Directory.CreateDirectory(Folder);
        var products=new Dictionary<string,int>{{"test",3}};
        string code=NewTicket(),hash=HashTicket(code);
        string path=Path.Combine(Folder,hash+".ticket");
        Save(path,hash+"|test|3|"+DateTime.UtcNow.AddMinutes(1).Ticks);
        if(Consume(code,new Dictionary<string,int>{{"test",4}})!=0)return 2;
        if(Consume(code,products)!=3||Consume(code,products)!=0)return 3;
        File.Delete(path+".used");
        Save(path,hash+"|test|3|"+DateTime.UtcNow.AddSeconds(-1).Ticks);
        if(Consume(code,products)!=0)return 4;
        File.Delete(path);
        Directory.Delete(Folder);
        Console.WriteLine("OK: DPAPI, catalogo, caducidad y uso unico sin hardware.");
        return 0;
    }
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--test")return TestPickup();
        Directory.CreateDirectory(Folder);
        Console.WriteLine("Heypoint V5 | RETIROS REALES | PC de SmartPSS");
        string mode=args.Length==1?args[0]:"--run";
        try{
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            if(mode=="--issue"){Issue();return 0;}
            bool first;
            using(var mutex=new Mutex(true,@"Local\HeypointPickupV5",out first)){
                if(!first)throw new Exception("Ya hay un conector activo. Use Emitir.cmd para crear retiros.");
                if(mode=="--setup")Setup();
                else if(mode=="--run")RunAgent();
                else throw new Exception("Opcion invalida.");
            }
            return 0;
        }catch(OperationCanceledException){Console.WriteLine("Cancelado.");return 1;}
        catch(Exception e){
            Log(e is FileNotFoundException?"Falta configuracion o catalogo. Revise Configurar.cmd.":e.Message);
            return 2;
        }finally{
            if(!Console.IsInputRedirected){Console.WriteLine("Fin. Presione Entrar para salir.");Console.ReadLine();}
        }
    }
}
#endif
