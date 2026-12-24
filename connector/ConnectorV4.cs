#if DIRECT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;

internal static partial class ConnectorV2
{
    static bool ValidMap(string mapping){
        return mapping!=null && Regex.IsMatch(mapping,@"\A[0-3]{4}\z") && new HashSet<char>(mapping).Count==4;
    }
    static bool StopRequested(){
        while(Console.KeyAvailable) if(Console.ReadKey(true).Key==ConsoleKey.Escape) return true;
        return disconnected;
    }
    static bool ExecuteDirect(string message,string mapping,long session,HashSet<string> seen,
                              Call api,Control control,LastError last){
        string[] p=message.Split('|');
        if(!ValidMap(mapping)||session==0||disconnected||p.Length!=3||
           !Regex.IsMatch(p[0],@"\A[a-f0-9]{32}\z")||!Regex.IsMatch(p[1],@"\A[1-4]\z")||
           !Regex.IsMatch(p[2],@"\A[A-Za-z0-9_.-]{2,24}\z")||!seen.Add(p[0]))return false;
        int door=p[1][0]-'0';
        int channel=mapping[door-1]-'0';
        OpenRequest data=new OpenRequest{size=80,channel=channel,method=1};
        Console.WriteLine("{0:HH:mm:ss} | {1} | Puerta {2} | Canal {3} | Ref {4}",
                          DateTime.Now,p[2],door,channel,p[0].Substring(0,8));
        int ok=control(session,AccessOpen,ref data,IntPtr.Zero,4000);
        if(ok==0)Console.WriteLine("Resultado incierto. SDK 0x{0:X8}. Sesion detenida.",last());
        else Console.WriteLine("Orden aceptada por SDK. Sin sensor fisico.");
        return api(ok!=0?"accepted":"unknown",p[0])=="OK" && ok!=0;
    }
    static int DirectSession(string mapping,long session,Control control,LastError last){
        string key=RandomToken(),web=RandomToken();
        Call api=(action,id)=>Send(key,action,id,0,web);
        if(api("register",null)!="OK")throw new Exception("No se pudo vincular.");
        Console.WriteLine("https://fair-skyblue-meerkat-12.hostingersite.com/directo");
        Console.WriteLine("Codigo privado para un navegador (5 min): "+web);
        Console.WriteLine("No comparta el codigo. Esc para detener.");
        var seen=new HashSet<string>();
        var timer=Stopwatch.StartNew();
        var latency=new Stopwatch();
        var sinceAction=new Stopwatch();
        bool paired=false;
        while(timer.Elapsed.TotalMinutes<(paired?30:5)){
            if(StopRequested())break;
            latency.Restart();
            string response=api("poll",null);
            if(StopRequested()||timer.Elapsed.TotalMinutes>=(paired?30:5))break;
            if(response!="WAIT"&&!paired){
                Console.Clear();
                Console.WriteLine("Sesion directa activa | Esc detiene | Maximo 30 minutos");
                paired=true;
                timer.Restart();
            }
            if(response!="READY" && response!="WAIT"){
                if(latency.ElapsedMilliseconds>=4500 || (sinceAction.IsRunning&&sinceAction.ElapsedMilliseconds<10000)){
                    Console.WriteLine("Orden descartada por demora o intervalo insuficiente.");
                    return 2;
                }
                if(!ExecuteDirect(response,mapping,session,seen,api,control,last))return 2;
                sinceAction.Restart();
            }
            Thread.Sleep(1100);
        }
        try{api("stop",null);}catch(Exception){Console.WriteLine("Enlace finalizado localmente.");}
        return 0;
    }
    static int TestDirect(){
        int count=0;
        string map="2031";
        var seen=new HashSet<string>();
        if(ValidMap("0000")||ValidMap("0124")||ValidMap("")||!ValidMap(map))return 1;
        Control fake=delegate(long session,int cmd,ref OpenRequest input,IntPtr output,int timeout){
            if(session!=23||cmd!=254||input.channel!=map[count]-'0'||input.method!=1||input.size!=80)
                throw new Exception("Orden incorrecta");
            count++;
            return 1;
        };
        Call api=(action,id)=>action=="accepted"?"OK":"FAIL";
        for(int i=1;i<=4;i++){
            string msg=RandomToken()+"|"+i+"|test";
            if(!ExecuteDirect(msg,map,23,seen,api,fake,()=>0))return 2;
            if(ExecuteDirect(msg,map,23,seen,api,fake,()=>0))return 3;
        }
        if(ExecuteDirect(RandomToken()+"|5|test",map,23,seen,api,fake,()=>0)||count!=4)return 4;
        Console.WriteLine("OK: cuatro puertas, asignacion personalizada y duplicados. Todo simulado.");
        return 0;
    }
}
#endif
