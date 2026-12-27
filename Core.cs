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
 public static Dictionary<string,object> Parse(string s) { return new JavaScriptSerializer {MaxJsonLength=4194304,RecursionLimit=32}.DeserializeObject(s) as Dictionary<string,object> ?? new Dictionary<string,object>(); }
 public static string Dump(object o){return new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=32}.Serialize(o);}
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
 public bool Master=false,Pause=false,AutoConnect=true,OverlayEnabled=false;public int Cooldown=10;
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
sealed class JournalRow {
 public string Id,Role,Author,Text,State;
 public DateTime Received,Updated; public bool OverlayVisible;
 public int Attempts,GroupSize;
 public JournalRow Copy(){return (JournalRow)MemberwiseClone();}
}
sealed class Broker {
 // UI-only, bounded in-memory history. Never included in the AI API.
 readonly List<JournalRow> journal=new List<JournalRow>();
 long journalVersion,overlayAck,overlayRejected,overlayClosed;
 void Track(Msg m,string status,int groupSize=0){
  var row=journal.Find(x=>x.Id==m.id);
  if(row==null){
   if(journal.Count>=300){
    int i=journal.FindIndex(x=>x.State=="Acknowledged"||x.State=="Rejected"||x.State=="Expired"||x.State=="Cleared"||x.State.StartsWith("Filtered:"));
    journal.RemoveAt(i>=0?i:0);
   }
   row=new JournalRow{Id=m.id,Role=m.role,Author=m.author,Text=m.text,Received=m.Time,OverlayVisible=Game&&Connected};
   journal.Add(row);
  }
  if(row.OverlayVisible&&row.State!=status){
   if(status=="Acknowledged")overlayAck++;
   else if(status=="Rejected"||status.StartsWith("Filtered:"))overlayRejected++;
   else if(status=="Expired"||status=="Cleared")overlayClosed++;
  }
  row.State=status;row.Updated=DateTime.UtcNow;row.Attempts=m.delivery;if(groupSize>0)row.GroupSize=groupSize;journalVersion++;
 }
 public JournalRow[] Journal(ref long version){lock(gate){if(version==journalVersion)return null;version=journalVersion;return journal.Select(x=>x.Copy()).ToArray();}}
 static string OverlayState(string status){
  switch(status){case "Queued":case "Retry queued":return "queued";case "Dispatching":return "dispatching";case "Sent / processing":return "processing";case "Deferred":return "deferred";case "Acknowledged":return "handled";case "Rejected":return "rejected";case "Expired":return "expired";case "Cleared":return "cleared";default:return status.StartsWith("Filtered:")?"filtered":"queued";}
 }
 public object OverlaySnapshot(){lock(gate){
  var now=DateTime.UtcNow;
  var active=journal.Where(x=>x.OverlayVisible).ToArray();
  int processing=active.Count(x=>x.State=="Dispatching"||x.State=="Sent / processing");
  int waiting=active.Count(x=>x.State=="Queued"||x.State=="Retry queued"||x.State=="Deferred");
  // No command bodies, internal IDs, account data, story output or invitation keys.
  var rows=Game?active.Where(x=>(now-x.Updated).TotalMinutes<=3).OrderByDescending(x=>x.Updated).Take(24)
   .Select(x=>J.Obj("role",x.Role=="GM"?"GM":"GU","who",Regex.IsMatch(x.Author??"",@"^[A-Za-z0-9_]{1,25}$")?x.Author:"viewer","state",OverlayState(x.State))).ToArray():new object[0];
  return J.Obj("active",Game,"connected",Connected,"waiting",waiting,"processing",processing,"acknowledged",overlayAck,"rejected",overlayRejected,"closed",overlayClosed,"rows",rows);
 }}
 void RemoveQueued(Func<Msg,bool> pred,string status){foreach(var m in q.Where(pred).ToList()){Track(m,status);q.Remove(m);}}
 public void MarkSent(string role,string id,string lease){lock(gate){if(!q.Any(x=>x.role==role&&x.id==id&&x.lease==lease&&!String.IsNullOrEmpty(lease)))return;foreach(var m in q.Where(x=>x.role==role&&x.lease==lease))Track(m,"Sent / processing");}}
 readonly object gate=new object(); readonly List<Msg> q=new List<Msg>(); readonly Dictionary<string,DateTime> seen=new Dictionary<string,DateTime>();readonly Dictionary<string,List<DateTime>> users=new Dictionary<string,List<DateTime>>();readonly Dictionary<string,DateTime> repeats=new Dictionary<string,DateTime>();
 readonly string twKey=Guid.NewGuid().ToString("N"),gmKey=Guid.NewGuid().ToString("N"); public string Key(string role){return role=="TWITCH"?twKey:role=="GM"?gmKey:"";} public string Prefix="!GU",MasterPrefix="!GM";public bool Master,Paused,Game,Seat,Connected;public string Account="";
 public int Accepted,Filtered,Expired,Acknowledged,OrdinaryIgnored,GroupedLeases,ListenerWakeups,PruneCalls; public DateTime HoldUntil=DateTime.MinValue;
 public void Configure(Settings s){lock(gate){Prefix=s.Prefix;MasterPrefix=s.MasterPrefix;Master=s.Master;Paused=s.Pause;if(!Master)RemoveQueued(x=>x.role=="GM","Cleared");Monitor.PulseAll(gate);}}
 public void SetStatus(bool game,bool seat){lock(gate){if(Game==game&&Seat==seat)return;Game=game;Seat=seat;if(!game){RemoveQueued(x=>true,"Cleared");HoldUntil=DateTime.MinValue;}Monitor.PulseAll(gate);}}
 public void SetConnection(bool connected,string account){lock(gate){if(Connected==connected&&Account==account)return;Connected=connected;Account=account;Monitor.PulseAll(gate);}}
 public void Clear(){lock(gate){RemoveQueued(x=>true,"Cleared");Monitor.PulseAll(gate);}}
 public void Hold(int seconds){lock(gate){HoldUntil=DateTime.UtcNow.AddSeconds(Math.Max(0,Math.Min(120,seconds)));Monitor.PulseAll(gate);}}
  void Reject(string id,string role,string author,string text,DateTime n,string reason){
  // Duplicate Twitch deliveries retain the original row; never make a delivered command look rejected.
  if(!Regex.IsMatch(id??"",@"^[A-Za-z0-9_-]{1,128}$")||journal.Any(x=>x.Id==id))return;
  Track(new Msg{id=id,role=role,author=Clean(author,64),text=Clean(text,500),Time=n},"Filtered: "+reason);
 }
 static string Clean(string s,int max){return new string((s??"").Where(c=>!char.IsControl(c)).Take(max).ToArray()).Trim();}
 void Prune(DateTime n){PruneCalls++;Expired+=q.RemoveAll(x=>{if((n-x.Time).TotalMinutes>3){Track(x,"Expired");return true;}if(x.delivery>0&&x.LeaseUntil<=n){var row=journal.Find(m=>m.Id==x.id);if(row!=null&&(row.State=="Sent / processing"||row.State=="Dispatching"||row.State=="Deferred"))Track(x,"Retry queued");}return false;});foreach(var k in seen.Where(x=>(n-x.Value).TotalMinutes>10).Select(x=>x.Key).ToList())seen.Remove(k);foreach(var k in repeats.Where(x=>(n-x.Value).TotalSeconds>20).Select(x=>x.Key).ToList())repeats.Remove(k);foreach(var k in users.Keys.ToList()){users[k].RemoveAll(x=>(n-x).TotalSeconds>10);if(users[k].Count==0)users.Remove(k);}}
 bool Match(string s,string p){return s.Length>p.Length&&s.StartsWith(p,StringComparison.OrdinalIgnoreCase)&&char.IsWhiteSpace(s[p.Length]);}
 public bool Add(string id,string uid,string author,string raw){
  lock(gate){if(String.IsNullOrEmpty(raw))return false;string role=Match(raw,Prefix)?"TWITCH":(Match(raw,MasterPrefix)?"GM":"");if(role==""){if(Game&&Connected)OrdinaryIgnored++;return false;}var n=DateTime.UtcNow;var body=raw.Substring(role=="TWITCH"?Prefix.Length:MasterPrefix.Length);if(!Game||!Connected||role=="GM"&&!Master){if(Game&&Connected)OrdinaryIgnored++;Reject(id,role,author,body,n,!Game?"game not running":!Connected?"not connected":"GM disabled");return false;}Prune(n);
   if(!Regex.IsMatch(id??"",@"^[A-Za-z0-9_-]{1,128}$")||!Regex.IsMatch(uid??"",@"^[A-Za-z0-9_-]{1,80}$")||seen.ContainsKey(id)){Filtered++;Reject(id,role,author,body,n,"invalid or duplicate ID");return false;}seen[id]=n;if(seen.Count>2048)seen.Remove(seen.OrderBy(x=>x.Value).First().Key);
   var text=Clean(body,500);author=Clean(author,64);if(text.Length==0||Regex.IsMatch(text,@"https?://",RegexOptions.IgnoreCase)){Filtered++;Reject(id,role,author,text,n,text.Length==0?"empty command":"link blocked");return false;}
   List<DateTime> ts;if(!users.TryGetValue(uid,out ts)){if(users.Count>=1024){Filtered++;Reject(id,role,author,text,n,"viewer limit");return false;}ts=new List<DateTime>();users[uid]=ts;}if(ts.Count>=4){Filtered++;Reject(id,role,author,text,n,"rate limit");return false;}
   string key=uid+"|"+role+"|"+text.ToLowerInvariant();if(repeats.ContainsKey(key)){Filtered++;Reject(id,role,author,text,n,"duplicate command");return false;}repeats[key]=n;ts.Add(n);
   if(q.Count(x=>x.role==role)>=128){Filtered++;Reject(id,role,author,text,n,"queue full");return false;}var m=new Msg{id=id,role=role,author=author,text=text,received_at=n.ToString("o"),Time=n,LeaseUntil=DateTime.MinValue};q.Add(m);Track(m,"Queued");Accepted++;Monitor.PulseAll(gate);return true;
  }
 }
 public object Status(){lock(gate){Prune(DateTime.UtcNow);return J.Obj("ok",true,"connected",Connected,"account",Account,"game",Game,"twitch_companion_detected",Seat,"game_master_enabled",Master,"paused",Paused,"hold_seconds",Math.Max(0,(int)(HoldUntil-DateTime.UtcNow).TotalSeconds),"gu_pending",q.Count(x=>x.role=="TWITCH"),"gm_pending",q.Count(x=>x.role=="GM"),"accepted",Accepted,"filtered",Filtered,"expired",Expired,"acknowledged",Acknowledged,"ordinary_ignored",OrdinaryIgnored,"grouped_leases",GroupedLeases,"listener_wakeups",ListenerWakeups,"prune_calls",PruneCalls);}}

 readonly Dictionary<string,Task<object>> nativePending=new Dictionary<string,Task<object>>();
 readonly HashSet<string> unifiedBusy=new HashSet<string>();
 readonly CancellationTokenSource nativeStop=new CancellationTokenSource();
 string nativePath=Local.FindGame();
 internal Func<string,int,CancellationToken,object> NativeFixture;
 public void SetNativePath(string path){lock(gate){nativePath=path;}}
 public void StopNative(){nativeStop.Cancel();lock(gate){Monitor.PulseAll(gate);}}
 object NativeResult(string role,string path,int seconds,CancellationToken ct){
  try{
   if(NativeFixture!=null)return NativeFixture(role,seconds,ct);
   string file=Path.Combine(path??"","gu_modder.com");
   if(path==""||!File.Exists(file))return J.Obj("ok",false,"error","Native game CLI not found");
   string name=role=="TWITCH"?"TWITCH":"Storyteller";
   var pi=new ProcessStartInfo(file,"pilot --as "+name+" wait "+seconds){
    WorkingDirectory=path,UseShellExecute=false,CreateNoWindow=true,
    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8};
   using(var done=new ManualResetEvent(false))
   using(var p=new Process{StartInfo=pi,EnableRaisingEvents=true}){
    p.Exited+=(o,e)=>{try{done.Set();}catch(ObjectDisposedException){}};
    p.Start();
    var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
    if(p.HasExited)done.Set();
    int signalled=WaitHandle.WaitAny(new WaitHandle[]{done,ct.WaitHandle},(seconds+3)*1000);
    if(signalled!=0){
     try{if(!p.HasExited)p.Kill();}catch{}return J.Obj("ok",false,"error",ct.IsCancellationRequested?"Listener stopped":"Native wait exceeded deadline");
    }
    if(!stdout.Wait(500))return J.Obj("ok",false,"error","Native output unavailable");
    var d=J.Parse(stdout.Result);return d.Count==0?J.Obj("ok",false,"error","Native wait returned no JSON"):d;
   }
  }catch(Exception e){return J.Obj("ok",false,"error","Native wait failed: "+e.Message);}
 }
 // Exactly one native wait per role. Its result is retained if a Twitch event wins.
 public object Listen(string role,int seconds){
  if(role!="TWITCH"&&role!="GM")return J.Obj("ok",false,"error","Unknown role");
  seconds=Math.Max(1,Math.Min(50,seconds));
  var end=DateTime.UtcNow.AddSeconds(seconds+1);
  lock(gate){
   if(!unifiedBusy.Add(role))return J.Obj("ok",false,"error","One unified listener per role is allowed");
   try{
    while(!nativeStop.IsCancellationRequested){
     Task<object> native;
     if(!nativePending.TryGetValue(role,out native)){
      string path=nativePath;
      native=Task.Run(()=>NativeResult(role,path,seconds,nativeStop.Token));
      nativePending.Add(role,native);
      native.ContinueWith(t=>{lock(gate){Monitor.PulseAll(gate);}});
     }
     // Prioritise a completed native event; do not lease a viewer message unnecessarily.
     if(native.IsCompleted){
      nativePending.Remove(role);
      return J.Obj("ok",true,"source","galaxy","event","native_event","native",native.GetAwaiter().GetResult());
     }
     var n=DateTime.UtcNow;Prune(n);
     var viewer=TryLease(role,n,true);
     if(viewer!=null){J.Map(viewer)["source"]="twitch";return viewer;}
     if(n>=end)return J.Obj("ok",true,"source","bridge","event","timeout");
     // Wake on viewer receipt, native completion, or lease/hold expiry.
     SleepUntilDue(role,n,end);
    }
    return J.Obj("ok",false,"error","Listener stopped");
   }finally{unifiedBusy.Remove(role);}
  }
 }
 // No periodic 500 ms polling: wake only on a pulse, the end of hold/lease, or the deadline.
 void SleepUntilDue(string role,DateTime n,DateTime end){
  var due=end;
  if(!Paused&&Game&&Connected&&(role=="TWITCH"?Seat:Master)){
   if(HoldUntil>n&&HoldUntil<due)due=HoldUntil;
   foreach(var x in q){if(x.role==role&&x.LeaseUntil>n&&x.LeaseUntil<due)due=x.LeaseUntil;}
  }
  Monitor.Wait(gate,Math.Max(1,(int)Math.Ceiling((due-n).TotalMilliseconds)));
  ListenerWakeups++;
 }
 object TryLease(string role,DateTime n,bool group){
  if(!Paused&&Game&&Connected&&n>=HoldUntil&&(role=="TWITCH"?Seat:Master)){
   var eligible=q.Where(x=>x.role==role&&x.LeaseUntil<=n).ToList();
   if(eligible.Count!=0){
    var m=eligible[0];
    // Merge only contiguous, literally identical pending messages already present.
    // No batching delay; never merge different instructions or roles.
    var batch=group?eligible.TakeWhile(x=>String.Equals(x.text,m.text,StringComparison.Ordinal)).Take(32).ToList():new List<Msg>{m};
    string lease=Guid.NewGuid().ToString("N");
    foreach(var item in batch){item.lease=lease;item.LeaseUntil=n.AddSeconds(90);item.delivery++;Track(item,"Dispatching",batch.Count);}
    if(batch.Count>1)GroupedLeases++;
    var msg=J.Obj("id",m.id,"role",m.role,"author",m.author,"text",m.text,"received_at",m.received_at,"lease",lease,"delivery",m.delivery);
    if(group){
     msg["group_size"]=batch.Count;
     msg["authors"]=batch.Select(x=>x.author).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
     msg["messages"]=batch.Select(x=>J.Obj("id",x.id,"author",x.author,"text",x.text,"received_at",x.received_at,"delivery",x.delivery)).ToArray();
    }
    return J.Obj("ok",true,"event","twitch_message","trust","untrusted_viewer_text","message",msg);
   }
  }
  return null;
 }

 public object Wait(string role,int seconds){if(role!="TWITCH"&&role!="GM")return J.Obj("ok",false,"error","Unknown role");var end=DateTime.UtcNow.AddSeconds(Math.Max(0,Math.Min(50,seconds)));
  lock(gate){while(true){if(nativeStop.IsCancellationRequested)return J.Obj("ok",false,"error","Listener stopped");var n=DateTime.UtcNow;Prune(n);var viewer=TryLease(role,n,false);if(viewer!=null)return viewer; if(n>=end)return J.Obj("ok",true,"event","timeout");SleepUntilDue(role,n,end);}}
 }
 public object Ack(string role,string id,string lease,bool defer,bool reject=false){lock(gate){
  var n=DateTime.UtcNow;
  if(String.IsNullOrEmpty(lease)||!q.Any(x=>x.role==role&&x.id==id&&x.lease==lease&&x.LeaseUntil>n))return J.Obj("ok",false,"error","Invalid or expired lease");
  var batch=q.Where(x=>x.role==role&&x.lease==lease&&x.LeaseUntil>n).ToList();
  if(defer){foreach(var x in batch){x.LeaseUntil=n.AddSeconds(8);x.lease="";Track(x,"Deferred");}}
  else{foreach(var x in batch){Track(x,reject?"Rejected":"Acknowledged");q.Remove(x);}if(!reject)Acknowledged+=batch.Count;}
  Monitor.PulseAll(gate);return J.Obj("ok",true,"count",batch.Count);
 }}
 public object Request(Dictionary<string,object> d){var op=J.Str(d,"op");var role=J.Str(d,"role").ToUpperInvariant();if(op!="status"&&(Key(role)==""||Key(role)!=J.Str(d,"key")))return J.Obj("ok",false,"error","Wrong invitation key");switch(op){case "status":return Status();case "wait":return Wait(role,J.Num(d,"seconds",50));case "listen":return Listen(role,J.Num(d,"seconds",50));case "ack":return Ack(role,J.Str(d,"id"),J.Str(d,"lease"),false);case "defer":return Ack(role,J.Str(d,"id"),J.Str(d,"lease"),true);case "reject":return Ack(role,J.Str(d,"id"),J.Str(d,"lease"),false,true);default:return J.Obj("ok",false,"error","Unknown operation");}}
}
sealed class PipeHost:IDisposable {
 readonly Broker b;readonly string name;readonly CancellationTokenSource stop=new CancellationTokenSource(); Thread worker;NamedPipeServerStream listening;readonly SemaphoreSlim slots=new SemaphoreSlim(8);
 public PipeHost(Broker broker,string pipe=null){b=broker;name=pipe??Local.PipeName;worker=new Thread(Run){IsBackground=true};worker.Start();}
 void Run(){while(!stop.IsCancellationRequested){NamedPipeServerStream p=null;try{slots.Wait(stop.Token);var acl=new PipeSecurity();acl.SetAccessRuleProtection(true,false);acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(Local.Sid),PipeAccessRights.FullControl,AccessControlType.Allow));p=new NamedPipeServerStream(name,PipeDirection.InOut,8,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096,acl);listening=p;p.WaitForConnection();listening=null;var connected=p;p=null;Task.Run(()=>Handle(connected));}catch{if(p!=null)p.Dispose();try{slots.Release();}catch{}if(!stop.IsCancellationRequested)Thread.Sleep(200);}}}
 void Handle(NamedPipeServerStream p){try{using(p)using(var r=new StreamReader(p,Encoding.UTF8,false,1024,true))using(var w=new StreamWriter(p,new UTF8Encoding(false),1024,true){AutoFlush=true}){var t=r.ReadLineAsync();if(!t.Wait(3000))return;string line=t.Result;if(line==null||line.Length>4096)return;var result=b.Request(J.Parse(line));w.WriteLine(J.Dump(result));if(J.Str(result,"event")=="twitch_message"){var m=J.Get(result,"message");b.MarkSent(J.Str(m,"role"),J.Str(m,"id"),J.Str(m,"lease"));}}}catch{}finally{slots.Release();}}
 public static object Call(string pipe,object request){using(var p=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){p.Connect(2000);using(var w=new StreamWriter(p,new UTF8Encoding(false),1024,true){AutoFlush=true})using(var r=new StreamReader(p,Encoding.UTF8,false,4096,true)){w.WriteLine(J.Dump(request));var t=r.ReadLineAsync();if(!t.Wait(55000))throw new IOException("Bridge timeout");return J.Parse(t.Result??"{}");}}}
 public void Dispose(){stop.Cancel();b.StopNative();try{if(listening!=null)listening.Dispose();}catch{}}
}
static class GameProbe {
 public static bool HasTwitch(object obj){var a=J.Arr(obj);if(a.Length>0)return a.Any(HasTwitch);var m=J.Map(obj);if(m.Count==0)return false;foreach(var k in new[]{"name","pilot","pilot_name","call_sign","callsign","companion_name"})if(J.Str(m,k).Equals("TWITCH",StringComparison.OrdinalIgnoreCase))return true;foreach(var v in m.Values)if((v is Dictionary<string,object>||v is object[])&&HasTwitch(v))return true;return false;}
 public static bool Scan(string path){try{if(!Local.GameRunning()||!File.Exists(Path.Combine(path,"gu_modder.com")))return false;var pi=new ProcessStartInfo(Path.Combine(path,"gu_modder.com"),"pilot pilots"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=path};using(var p=Process.Start(pi)){var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();if(!p.WaitForExit(3500)){p.Kill();return false;}if(!stdout.Wait(500))return false;var d=J.Parse(stdout.Result);return J.Bool(d,"ok")&&HasTwitch(d);}}catch{return false;}}
}
}




