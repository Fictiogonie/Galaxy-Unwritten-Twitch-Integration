using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace GUTwitch {
static class J {
 public static Dictionary<string,object> Parse(string s) { return new JavaScriptSerializer {MaxJsonLength=262144,RecursionLimit=32}.DeserializeObject(s) as Dictionary<string,object> ?? new Dictionary<string,object>(); }
 public static string Dump(object o){return new JavaScriptSerializer{MaxJsonLength=262144,RecursionLimit=32}.Serialize(o);}
 public static Dictionary<string,object> Map(object o){return o as Dictionary<string,object> ?? new Dictionary<string,object>();}
 public static object Get(object o,string k){object v;return Map(o).TryGetValue(k,out v)?v:null;}
 public static string Str(object o,string k){return Convert.ToString(Get(o,k))??"";}
 public static int Num(object o,string k,int d=0){int i;return int.TryParse(Str(o,k),out i)?i:d;}
 public static bool Bool(object o,string k){bool b;return bool.TryParse(Str(o,k),out b)&&b;}
 public static object[] Arr(object o){return o as object[]??new object[0];}
 public static Dictionary<string,object> Obj(params object[] kv){var d=new Dictionary<string,object>(); for(int i=0;i<kv.Length;i+=2)d.Add((string)kv[i],kv[i+1]);return d;}
}
static class Local {
 public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GUTwitchIntegration");
 static readonly byte[] Entropy=Encoding.UTF8.GetBytes("GU Twitch Integration v1 oauth");
 public static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
 public static string PipeName {get{return "GUTwitch-" + Sid.Replace('-','_');}}
 public static void Ensure(){Directory.CreateDirectory(Root);var s=new DirectorySecurity();s.SetAccessRuleProtection(true,false);s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(Sid),FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));Directory.SetAccessControl(Root,s);}
 public static string LoadText(string name){string p=Path.Combine(Root,name);return File.Exists(p)?File.ReadAllText(p,Encoding.UTF8):"";}
 public static void Atomic(string name,byte[] bytes){Ensure();string p=Path.Combine(Root,name),t=p+".new";File.WriteAllBytes(t,bytes);if(File.Exists(p))File.Replace(t,p,null);else File.Move(t,p);}
 public static void SaveText(string name,string text){Atomic(name,Encoding.UTF8.GetBytes(text));}
 public static void SaveSecret(string data){Atomic("oauth.dpapi",ProtectedData.Protect(Encoding.UTF8.GetBytes(data),Entropy,DataProtectionScope.CurrentUser));}
 public static string LoadSecret(){string p=Path.Combine(Root,"oauth.dpapi");if(!File.Exists(p))return "";try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(p),Entropy,DataProtectionScope.CurrentUser));}catch{return "";}}
 public static void ClearSecret(){string p=Path.Combine(Root,"oauth.dpapi");if(File.Exists(p))File.Delete(p);}
 public static string FindGame(){ string[] poss={Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..")), @"C:\Program Files (x86)\Steam\steamapps\common\Galaxy Unwritten"};return poss.FirstOrDefault(x=>File.Exists(Path.Combine(x,"gu_modder.com")))??"";}
 public static bool GameRunning(){return Process.GetProcessesByName("SpaceFreelancer-Win64-Shipping").Length>0;}
}
sealed class Settings {
 public const string RegisteredClientId="nguh0u0978z03n572xhb33fkcgey4s";
 public string ClientId=RegisteredClientId,GamePath=Local.FindGame(),Prefix="!GU",MasterPrefix="!GM";
 public bool Master=false,Pause=false,AutoConnect=true;public int Cooldown=10;
 public static bool PrefixOK(string x){return Regex.IsMatch(x??"",@"^![a-zA-Z0-9]{1,12}$");}
 public bool Valid(){return PrefixOK(Prefix)&&PrefixOK(MasterPrefix)&&!Prefix.Equals(MasterPrefix,StringComparison.OrdinalIgnoreCase)&&Cooldown>=5&&Cooldown<=60;}
 public static Settings Load(){try{var s=Local.LoadText("settings.json");if(s!=""){var a=new JavaScriptSerializer().Deserialize<Settings>(s);if(a!=null&&a.Valid()){a.ClientId=RegisteredClientId;return a;}}}catch{}return new Settings();}
 public void Save(){if(!Valid())throw new ArgumentException("Prefixes must be different and use ! plus 1-12 letters/digits.");Local.SaveText("settings.json",J.Dump(this));}
}
sealed class Msg {
 public string id {get;set;} public string role {get;set;} public string author {get;set;} public string text {get;set;} public string received_at {get;set;}
 public string lease {get;set;} public int delivery {get;set;}
 internal DateTime Time,LeaseUntil;
}
sealed class Broker {
 readonly object gate=new object(); readonly List<Msg> q=new List<Msg>(); readonly Dictionary<string,DateTime> seen=new Dictionary<string,DateTime>();readonly Dictionary<string,List<DateTime>> users=new Dictionary<string,List<DateTime>>();readonly Dictionary<string,DateTime> repeats=new Dictionary<string,DateTime>();
 readonly string twKey=Guid.NewGuid().ToString("N"),gmKey=Guid.NewGuid().ToString("N"); public string Key(string role){return role=="TWITCH"?twKey:role=="GM"?gmKey:"";} public string Prefix="!GU",MasterPrefix="!GM";public bool Master,Paused,Game,Seat,Connected;public string Account="";
 public int Accepted,Filtered,Expired,Acknowledged; public DateTime HoldUntil=DateTime.MinValue;
 public void Configure(Settings s){lock(gate){Prefix=s.Prefix;MasterPrefix=s.MasterPrefix;Master=s.Master;Paused=s.Pause;if(!Master)q.RemoveAll(x=>x.role=="GM");Monitor.PulseAll(gate);}}
 public void SetStatus(bool game,bool seat){lock(gate){Game=game;Seat=seat;if(!game){q.Clear();HoldUntil=DateTime.MinValue;}Monitor.PulseAll(gate);}}
 public void SetConnection(bool connected,string account){lock(gate){Connected=connected;Account=account;Monitor.PulseAll(gate);}}
 public void Clear(){lock(gate){q.Clear();Monitor.PulseAll(gate);}}
 public void Hold(int seconds){lock(gate){HoldUntil=DateTime.UtcNow.AddSeconds(Math.Max(0,Math.Min(120,seconds)));Monitor.PulseAll(gate);}}
 static string Clean(string s,int max){return new string((s??"").Where(c=>!char.IsControl(c)).Take(max).ToArray()).Trim();}
 void Prune(DateTime n){Expired+=q.RemoveAll(x=>(n-x.Time).TotalMinutes>3);foreach(var k in seen.Where(x=>(n-x.Value).TotalMinutes>10).Select(x=>x.Key).ToList())seen.Remove(k);foreach(var k in repeats.Where(x=>(n-x.Value).TotalSeconds>20).Select(x=>x.Key).ToList())repeats.Remove(k);foreach(var k in users.Keys.ToList()){users[k].RemoveAll(x=>(n-x).TotalSeconds>10);if(users[k].Count==0)users.Remove(k);}}
 bool Match(string s,string p){return s.Length>p.Length&&s.StartsWith(p,StringComparison.OrdinalIgnoreCase)&&char.IsWhiteSpace(s[p.Length]);}
 public bool Add(string id,string uid,string author,string raw){
  lock(gate){var n=DateTime.UtcNow;Prune(n);if(!Game||!Connected)return false; string role=Match(raw,Prefix)?"TWITCH":(Master&&Match(raw,MasterPrefix)?"GM":"");if(role=="")return false;
   if(!Regex.IsMatch(id??"",@"^[A-Za-z0-9_-]{1,128}$")||!Regex.IsMatch(uid??"",@"^[A-Za-z0-9_-]{1,80}$")||seen.ContainsKey(id)){Filtered++;return false;}seen[id]=n;if(seen.Count>2048)seen.Remove(seen.OrderBy(x=>x.Value).First().Key);
   var text=Clean(raw.Substring(role=="TWITCH"?Prefix.Length:MasterPrefix.Length),500);author=Clean(author,64);if(text.Length==0||Regex.IsMatch(text,@"https?://",RegexOptions.IgnoreCase)){Filtered++;return false;}
   List<DateTime> ts;if(!users.TryGetValue(uid,out ts)){if(users.Count>=1024){Filtered++;return false;}ts=new List<DateTime>();users[uid]=ts;}if(ts.Count>=4){Filtered++;return false;}
   string key=uid+"|"+role+"|"+text.ToLowerInvariant();if(repeats.ContainsKey(key)){Filtered++;return false;}repeats[key]=n;ts.Add(n);
   if(q.Count(x=>x.role==role)>=128){Filtered++;return false;}q.Add(new Msg{id=id,role=role,author=author,text=text,received_at=n.ToString("o"),Time=n,LeaseUntil=DateTime.MinValue});Accepted++;Monitor.PulseAll(gate);return true;
  }
 }
 public object Status(){lock(gate){Prune(DateTime.UtcNow);return J.Obj("ok",true,"connected",Connected,"account",Account,"game",Game,"twitch_companion_detected",Seat,"game_master_enabled",Master,"paused",Paused,"hold_seconds",Math.Max(0,(int)(HoldUntil-DateTime.UtcNow).TotalSeconds),"gu_pending",q.Count(x=>x.role=="TWITCH"),"gm_pending",q.Count(x=>x.role=="GM"),"accepted",Accepted,"filtered",Filtered,"expired",Expired,"acknowledged",Acknowledged);}}
 public object Wait(string role,int seconds){if(role!="TWITCH"&&role!="GM")return J.Obj("ok",false,"error","Unknown role");var end=DateTime.UtcNow.AddSeconds(Math.Max(0,Math.Min(50,seconds)));
  lock(gate){while(true){var n=DateTime.UtcNow;Prune(n);if(!Paused&&Game&&Connected&&n>=HoldUntil&&(role=="TWITCH"?Seat:Master)){
    var m=q.FirstOrDefault(x=>x.role==role&&x.LeaseUntil<=n); if(m!=null){m.lease=Guid.NewGuid().ToString("N");m.LeaseUntil=n.AddSeconds(90);m.delivery++;return J.Obj("ok",true,"event","twitch_message","trust","untrusted_viewer_text","message",m);}
   } if(n>=end)return J.Obj("ok",true,"event","timeout");Monitor.Wait(gate,Math.Max(1,Math.Min(500,(int)(end-n).TotalMilliseconds)));}}
 }
 public object Ack(string role,string id,string lease,bool defer){lock(gate){var m=q.FirstOrDefault(x=>x.role==role&&x.id==id&&x.lease==lease&&x.LeaseUntil>DateTime.UtcNow);if(m==null)return J.Obj("ok",false,"error","Invalid or expired lease");if(defer){m.LeaseUntil=DateTime.UtcNow.AddSeconds(8);m.lease="";}else{q.Remove(m);Acknowledged++;}Monitor.PulseAll(gate);return J.Obj("ok",true);}}
 public object Request(Dictionary<string,object> d){var op=J.Str(d,"op");var role=J.Str(d,"role").ToUpperInvariant();if(op!="status"&&(Key(role)==""||Key(role)!=J.Str(d,"key")))return J.Obj("ok",false,"error","Wrong invitation key");switch(op){case "status":return Status();case "wait":return Wait(role,J.Num(d,"seconds",50));case "ack":return Ack(role,J.Str(d,"id"),J.Str(d,"lease"),false);case "defer":return Ack(role,J.Str(d,"id"),J.Str(d,"lease"),true);default:return J.Obj("ok",false,"error","Unknown operation");}}
}
sealed class PipeHost:IDisposable {
 readonly Broker b;readonly string name;readonly CancellationTokenSource stop=new CancellationTokenSource(); Thread worker;NamedPipeServerStream listening;readonly SemaphoreSlim slots=new SemaphoreSlim(8);
 public PipeHost(Broker broker,string pipe=null){b=broker;name=pipe??Local.PipeName;worker=new Thread(Run){IsBackground=true};worker.Start();}
 void Run(){while(!stop.IsCancellationRequested){NamedPipeServerStream p=null;try{slots.Wait(stop.Token);var acl=new PipeSecurity();acl.SetAccessRuleProtection(true,false);acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(Local.Sid),PipeAccessRights.FullControl,AccessControlType.Allow));p=new NamedPipeServerStream(name,PipeDirection.InOut,8,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl);listening=p;p.WaitForConnection();listening=null;var connected=p;p=null;Task.Run(()=>Handle(connected));}catch{if(p!=null)p.Dispose();try{slots.Release();}catch{}if(!stop.IsCancellationRequested)Thread.Sleep(200);}}}
 void Handle(NamedPipeServerStream p){try{using(p)using(var r=new StreamReader(p,Encoding.UTF8,false,1024,true))using(var w=new StreamWriter(p,new UTF8Encoding(false),1024,true){AutoFlush=true}){var t=r.ReadLineAsync();if(!t.Wait(3000))return;string line=t.Result;if(line==null||line.Length>4096)return;w.WriteLine(J.Dump(b.Request(J.Parse(line))));}}catch{}finally{slots.Release();}}
 public static object Call(string pipe,object request){using(var p=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){p.Connect(2000);using(var w=new StreamWriter(p,new UTF8Encoding(false),1024,true){AutoFlush=true})using(var r=new StreamReader(p,Encoding.UTF8,false,4096,true)){w.WriteLine(J.Dump(request));var t=r.ReadLineAsync();if(!t.Wait(55000))throw new IOException("Bridge timeout");return J.Parse(t.Result??"{}");}}}
 public void Dispose(){stop.Cancel();try{if(listening!=null)listening.Dispose();}catch{}}
}
static class GameProbe {
 public static bool HasTwitch(object obj){var a=J.Arr(obj);if(a.Length>0)return a.Any(HasTwitch);var m=J.Map(obj);if(m.Count==0)return false;foreach(var k in new[]{"name","pilot","pilot_name","call_sign","callsign","companion_name"})if(J.Str(m,k).Equals("TWITCH",StringComparison.OrdinalIgnoreCase))return true;foreach(var v in m.Values)if((v is Dictionary<string,object>||v is object[])&&HasTwitch(v))return true;return false;}
 public static bool Scan(string path){try{if(!Local.GameRunning()||!File.Exists(Path.Combine(path,"gu_modder.com")))return false;var pi=new ProcessStartInfo(Path.Combine(path,"gu_modder.com"),"pilot pilots"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=path};using(var p=Process.Start(pi)){var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();if(!p.WaitForExit(3500)){p.Kill();return false;}if(!stdout.Wait(500))return false;var d=J.Parse(stdout.Result);return J.Bool(d,"ok")&&HasTwitch(d);}}catch{return false;}}
}
}




