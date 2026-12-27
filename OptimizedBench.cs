
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
namespace GUTwitch {
static class OptimizedBench {
 static int count=0;
 static void Check(bool yes,string label){if(!yes)throw new Exception("FAIL "+label);count++;Console.WriteLine("PASS "+label);}
 static Broker Ready(){var b=new Broker();b.Configure(new Settings{Master=true});b.SetStatus(true,true);b.SetConnection(true,"fixture");return b;}
 static object Msg(object o){return J.Get(o,"message");}
 static object Req(Broker b,string pipe,string role,int sec){return PipeHost.Call(pipe,J.Obj("op","listen","role",role,"key",b.Key(role),"seconds",sec));}
 static object Ack(Broker b,object r,bool defer=false){var m=Msg(r);return b.Ack(J.Str(m,"role"),J.Str(m,"id"),J.Str(m,"lease"),defer);}
 static int Main(){try{
  var b=Ready();string pipe=Local.PipeName+"-opt-"+Guid.NewGuid().ToString("N");
  using(var host=new PipeHost(b,pipe)){
   Thread.Sleep(100);
   b.NativeFixture=(role,sec,ct)=>{ct.WaitHandle.WaitOne(sec*1000);return J.Obj("ok",true,"events",new object[0],"time",100);};
   int wp=b.ListenerWakeups,pr=b.PruneCalls;
   var jobs=new[]{"TWITCH","GM"}.Select(role=>Task.Run(()=>Req(b,pipe,role,3))).ToArray();
   Thread.Sleep(200);
   for(int i=0;i<600;i++){
    if(b.Add("ordinary_"+i,"u","viewer","ordinary chat "+i))throw new Exception("ordinary chat leaked");
    b.SetStatus(true,true);b.SetConnection(true,"fixture");

   }
   Check(jobs.All(t=>!t.IsCompleted),"600 ordinary messages and unchanged status do not wake listeners");
   Task.WaitAll(jobs);
   Check(jobs.All(t=>J.Str(t.Result,"source")=="galaxy"&&J.Num(J.Get(t.Result,"native"),"time")==100),"native idle time/state retained");
   Console.WriteLine("QUIET ordinary="+b.OrdinaryIgnored+" local_wait_wakeups="+(b.ListenerWakeups-wp)+" prune_passes="+(b.PruneCalls-pr));
   Check(b.OrdinaryIgnored==600&&b.ListenerWakeups-wp<=5&&b.PruneCalls-pr<=8,"idle polling and ordinary-chat pruning eliminated");

   var unblock=new ManualResetEventSlim(false);
   b.NativeFixture=(role,sec,ct)=>{unblock.Wait(ct);return J.Obj("ok",true,"event","native_event");};
   Check(b.Add("a","u1","Alice","!GU Follow Amarath"),"queue Alice");
   Check(b.Add("b","u2","Bob","!GU Follow Amarath"),"queue Bob");
   Check(b.Add("c","u3","Chloe","!GU Follow Amarath"),"queue Chloe");
   Check(b.Add("d","u4","Dorian","!GU Hold"),"queue conflicting command");
   Check(b.Add("e","u5","Eve","!GU Follow Amarath"),"queue later separate command");
   Check(b.Add("gm1","u6","GMViewer","!GM Follow Amarath"),"queue separate GM");
   var sw=Stopwatch.StartNew();var group=Req(b,pipe,"TWITCH",3);sw.Stop();
   var m=Msg(group);
   Console.WriteLine("GROUP local delivery_ms="+sw.Elapsed.TotalMilliseconds.ToString("F1"));
   Check(J.Num(m,"group_size")==3&&J.Arr(J.Get(m,"authors")).Select(x=>Convert.ToString(x)).SequenceEqual(new[]{"Alice","Bob","Chloe"}),"identical contiguous requests grouped; all three authors");
   Check(J.Arr(J.Get(m,"messages")).Select(x=>J.Str(x,"id")).SequenceEqual(new[]{"a","b","c"}),"individual IDs preserved");
   Check(!J.Bool(b.Ack("GM","a",J.Str(m,"lease"),false),"ok"),"cross-role grouped acknowledgment rejected");
   Check(J.Num(Ack(b,group),"count")==3,"one acknowledgment removes all three");
   var hold=Req(b,pipe,"TWITCH",3);Check(J.Str(Msg(hold),"text")=="Hold"&&J.Num(Msg(hold),"group_size")==1,"different instruction remains next");Ack(b,hold);
   var last=Req(b,pipe,"TWITCH",3);Check(J.Str(Msg(last),"author")=="Eve"&&J.Num(Msg(last),"group_size")==1,"later same text kept after different instruction");Ack(b,last);
   var gm=Req(b,pipe,"GM",3);Check(J.Str(Msg(gm),"author")=="GMViewer","GM message remained independent");Ack(b,gm);
   Check(b.Add("f","u7","Flo","!GU Regroup"),"queue defer group first");
   Check(b.Add("g","u8","Gina","!GU Regroup"),"queue defer group second");
   var def=Req(b,pipe,"TWITCH",3);var dm=Msg(def);
   Check(J.Num(dm,"group_size")==2&&J.Num(Ack(b,def,true),"count")==2,"group defer applies to both");
   Check(!J.Bool(b.Ack("TWITCH","f","",false),"ok"),"empty lease cannot acknowledge");
   Check(J.Str(b.Wait("TWITCH",1),"event")=="timeout","deferred group not redelivered early");
   sw.Restart();var again=Req(b,pipe,"TWITCH",10);sw.Stop();
   Check(J.Num(Msg(again),"group_size")==2&&J.Num(Msg(again),"delivery")==2,"deferred group redelivered by lease timer");
   Check(J.Num(Ack(b,again),"count")==2,"redelivery acknowledged once");
   b.Hold(1);Check(b.Add("h","u9","Hugo","!GU Test hold"),"hold queue");
   sw.Restart();var held=Req(b,pipe,"TWITCH",3);sw.Stop();
   Check(J.Str(Msg(held),"id")=="h"&&sw.Elapsed.TotalMilliseconds>=800,"hold timer wakes without polling");Ack(b,held);
   unblock.Set();
   var n=Req(b,pipe,"TWITCH",3);Check(J.Str(n,"source")=="galaxy","native result preserved throughout grouping");
   Check(b.Acknowledged==9&&b.GroupedLeases==3,"acknowledgment accounting includes every viewer and grouping count");
  }
  Console.WriteLine("RESULT "+count+" optimized checks passed");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
}
