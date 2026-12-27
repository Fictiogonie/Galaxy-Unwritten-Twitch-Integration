using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Reflection;
namespace GUTwitch {
static class JournalBench {
 static int count;static void Check(bool x,string label){if(!x)throw new Exception("FAIL "+label);Console.WriteLine("PASS "+label);count++;}
 static long v=-1;
 static JournalRow[] Rows(Broker b){v=-1;return b.Journal(ref v);}
 static string State(Broker b,string id){return Rows(b).Single(x=>x.Id==id).State;}
 static object Msg(object r){return J.Get(r,"message");}
 static object Req(Broker b,string pipe,string role){return PipeHost.Call(pipe,J.Obj("op","listen","role",role,"key",b.Key(role),"seconds",2));}
 static int Main(){try{
 var b=new Broker();b.Configure(new Settings{Master=true});b.SetStatus(true,true);b.SetConnection(true,"fixture");
 b.NativeFixture=(role,sec,ct)=>{ct.WaitHandle.WaitOne(sec*1000);return J.Obj("ok",true,"events",new object[0]);};
 string pipe=Local.PipeName+"-journal-"+Guid.NewGuid().ToString("N");
 using(var host=new PipeHost(b,pipe)){
  Thread.Sleep(100);Rows(b);var ver=v;
  for(int i=0;i<600;i++)b.Add("ordinary"+i,"viewer","viewer","chat");
  Check(b.Journal(ref ver)==null,"600 ordinary chat messages do not touch journal");
  Check(b.Add("a","u1","Alice","!GU Follow")&&b.Add("b","u2","Bob","!GU Follow"),"accept group");
  Check(State(b,"a")=="Queued"&&State(b,"b")=="Queued","individual queued rows");
  Check(!b.Add("dup","u1","Alice","!GU Follow")&&State(b,"dup")=="Filtered: duplicate command","duplicate viewer command visible");
  Check(!b.Add("a","u1","Alice","!GU Follow")&&State(b,"a")=="Queued","duplicate event never overwrites original");
  Check(!b.Add("link","u3","Third","!GU https://example.com")&&State(b,"link")=="Filtered: link blocked","filtered link reason");
  var reply=Req(b,pipe,"TWITCH");var m=Msg(reply);
  SpinWait.SpinUntil(()=>State(b,"a")=="Sent / processing",1000);
  Check(J.Num(m,"group_size")==2&&State(b,"a")=="Sent / processing"&&State(b,"b")=="Sent / processing","actual pipe transmission marks both processing");
  Check(!J.Bool(b.Ack("GM","a",J.Str(m,"lease"),false),"ok")&&State(b,"a")=="Sent / processing","invalid acknowledgment cannot mutate status");
  Check(J.Num(b.Ack("TWITCH","a",J.Str(m,"lease"),true),"count")==2&&State(b,"a")=="Deferred"&&State(b,"b")=="Deferred","group defer");
  Check(b.Add("gm","u4","GMViewer","!GM Signal"),"GM accepted");
  var g=Msg(Req(b,pipe,"GM"));SpinWait.SpinUntil(()=>State(b,"gm")=="Sent / processing",1000);
  Check(State(b,"gm")=="Sent / processing"&&J.Num(b.Ack("GM","gm",J.Str(g,"lease"),false),"count")==1&&State(b,"gm")=="Acknowledged","GM actual transmission and ACK");
  var q=(List<Msg>)typeof(Broker).GetField("q",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(b);
  foreach(var x in q)x.LeaseUntil=DateTime.UtcNow.AddSeconds(-1);
  b.Status();Check(State(b,"a")=="Retry queued"&&State(b,"b")=="Retry queued","deferred timer retry");
  // Native wait completion has priority; request until next Twitch result.
  object next=null;for(int z=0;z<4;z++){var r=Req(b,pipe,"TWITCH");if(J.Str(r,"source")=="twitch"){next=r;break;}}
  Check(next!=null,"redelivery");var nm=Msg(next);SpinWait.SpinUntil(()=>State(b,"a")=="Sent / processing",1000);
  Check(Rows(b).Single(x=>x.Id=="a").Attempts==2,"redelivery attempt count");
  Check(J.Num(b.Ack("TWITCH","a",J.Str(nm,"lease"),false),"count")==2&&State(b,"a")=="Acknowledged"&&State(b,"b")=="Acknowledged","group ACK");
  b.Add("exp","u5","Expiry","!GU Expired");q.Single(x=>x.id=="exp").Time=DateTime.UtcNow.AddMinutes(-4);b.Status();Check(State(b,"exp")=="Expired","expired status");
  b.Add("clear","u6","Clear","!GU Clear");b.Clear();Check(State(b,"clear")=="Cleared","queue clear status");
  b.Configure(new Settings{Master=false});Check(!b.Add("disabled","u7","NoGM","!GM Ignored")&&State(b,"disabled")=="Filtered: GM disabled","disabled GM visible");
  b.Add("pending","u8","Pending","!GU Pending");
  for(int i=0;i<400;i++)b.Add("filter"+i,"u9","Flood","!GM Disabled");
  Check(Rows(b).Length==300&&State(b,"pending")=="Queued","history bounded and pending retained");
  var snap=Rows(b);snap.Single(x=>x.Id=="pending").State="tampered";Check(State(b,"pending")=="Queued","UI snapshot isolated");
 }
 Console.WriteLine("RESULT "+count+" journal checks passed");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
}
