
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
namespace GUTwitch {
static class UnifiedBench {
 static int passed=0;
 static void Check(bool yes,string label){if(!yes)throw new Exception("FAIL "+label);passed++;Console.WriteLine("PASS "+label);}
 static Broker Ready(){var b=new Broker();b.Configure(new Settings{Master=true});b.SetStatus(true,true);b.SetConnection(true,"fixture");return b;}
 static object Req(Broker b,string pipe,string op,string role,int sec){return PipeHost.Call(pipe,J.Obj("op",op,"role",role,"key",b.Key(role),"seconds",sec));}
 static object Native(string role,string e){return J.Obj("ok",true,"event",e,"role",role);}
 static int Main(){try{
  // 3 cycles of quiet chat, two companions. Same 2 s native and Twitch waits.
  // Local fixture substitutes for the game's blocking response; actual broker IPC is used.
  const int cycles=3, sec=2; string[] roles={"TWITCH","GM"};
  var b=Ready();int oldNative=0,oldBridge=0,merNative=0,merBridge=0;
  string pipe=Local.PipeName+"-bench-"+Guid.NewGuid().ToString("N");
  using(var host=new PipeHost(b,pipe)){
   Thread.Sleep(100);
   var sw=Stopwatch.StartNew();var cpu=Process.GetCurrentProcess().TotalProcessorTime;
   for(int i=0;i<cycles;i++){
    var jobs=roles.SelectMany(role=>new[]{
      Task.Run(()=>{Interlocked.Increment(ref oldNative);Thread.Sleep(sec*1000);return Native(role,"timeout");}),
      Task.Run(()=>{Interlocked.Increment(ref oldBridge);return Req(b,pipe,"wait",role,sec);})}).ToArray();
    Task.WaitAll(jobs);Check(jobs.All(t=>J.Str(t.Result,"event")=="timeout"),"legacy quiet cycle "+(i+1));
   }
   sw.Stop();double oldElapsed=sw.Elapsed.TotalMilliseconds,oldCPU=(Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds;
   b.NativeFixture=(role,seconds,ct)=>{Interlocked.Increment(ref merNative);ct.WaitHandle.WaitOne(seconds*1000);return Native(role,"timeout");};
   sw.Restart();cpu=Process.GetCurrentProcess().TotalProcessorTime;
   for(int i=0;i<cycles;i++){
    var jobs=roles.Select(role=>Task.Run(()=>{Interlocked.Increment(ref merBridge);return Req(b,pipe,"listen",role,sec);})).ToArray();
    Task.WaitAll(jobs);Check(jobs.All(t=>J.Str(t.Result,"source")=="galaxy"&&J.Str(J.Get(t.Result,"native"),"event")=="timeout"),"merged quiet cycle "+(i+1));
   }
   sw.Stop();
   Console.WriteLine("BENCH legacy agent-facing calls="+(oldNative+oldBridge)+" native="+oldNative+" twitch="+oldBridge+" elapsed_ms="+oldElapsed.ToString("F1")+" fixture_process_cpu_ms="+oldCPU.ToString("F1"));
   Console.WriteLine("BENCH unified agent-facing calls="+merBridge+" internal_native="+merNative+" elapsed_ms="+sw.Elapsed.TotalMilliseconds.ToString("F1")+" fixture_process_cpu_ms="+(Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds.ToString("F1"));
   Check(merBridge*2==oldNative+oldBridge&&merNative==oldNative,"50% fewer agent calls, same native waits");
   Check(!b.Add("noise","viewer","Viewer","hello"),"ordinary chat does not wake agent");
   Check(!J.Bool(PipeHost.Call(pipe,J.Obj("op","listen","role","TWITCH","key","wrong","seconds",1)),"ok"),"unified wait requires role key");
   // Two roles, one pending native event each. Deliver viewer first, retain native result.
   var twReady=new ManualResetEventSlim(false);var gmReady=new ManualResetEventSlim(false);
   var twRelease=new ManualResetEventSlim(false);var gmRelease=new ManualResetEventSlim(false);
   int twNative=0,gmNative=0;
   b.NativeFixture=(role,seconds,ct)=>{
    if(role=="TWITCH"){Interlocked.Increment(ref twNative);twReady.Set();twRelease.Wait(ct);return Native(role,"player_message");}
    Interlocked.Increment(ref gmNative);gmReady.Set();gmRelease.Wait(ct);return Native(role,"story_event");
   };
   var tw=Task.Run(()=>Req(b,pipe,"listen","TWITCH",10));
   var gm=Task.Run(()=>Req(b,pipe,"listen","GM",10));
   Check(twReady.Wait(2000)&&gmReady.Wait(2000),"both native waits started");
   Check(!J.Bool(Req(b,pipe,"listen","TWITCH",1),"ok"),"duplicate listener rejected");
   var latency=Stopwatch.StartNew();Check(b.Add("tw1","v1","DarkWolf","!GU Follow Amarath"),"GU received");
   Check(tw.Wait(2000),"GU awakens unified wait");latency.Stop();
   Console.WriteLine("BENCH fixture GU delivery_ms="+latency.Elapsed.TotalMilliseconds.ToString("F1"));
   var m=J.Get(tw.Result,"message");
   Check(J.Str(tw.Result,"source")=="twitch"&&J.Str(m,"author")=="DarkWolf"&&J.Str(m,"text")=="Follow Amarath","viewer author text source preserved");
   Check(!gm.IsCompleted,"GU does not wake GM");
   latency.Restart();Check(b.Add("gm1","v2","Archivist","!GM strange signal"),"GM received");Check(gm.Wait(2000),"GM awakens unified wait");latency.Stop();
   Console.WriteLine("BENCH fixture GM delivery_ms="+latency.Elapsed.TotalMilliseconds.ToString("F1"));
   var g=J.Get(gm.Result,"message");
   Check(J.Str(g,"author")=="Archivist"&&J.Str(g,"role")=="GM","GM viewer private role");
   Check(J.Bool(b.Ack("TWITCH",J.Str(m,"id"),J.Str(m,"lease"),false),"ok"),"GU ack");
   Check(J.Bool(b.Ack("GM",J.Str(g,"id"),J.Str(g,"lease"),false),"ok"),"GM ack");
   twRelease.Set();gmRelease.Set();Thread.Sleep(100);
   Check(b.Add("tw2","v3","Nova","!GU Hold"),"second GU pending");
   var n=Req(b,pipe,"listen","TWITCH",2);Check(J.Str(J.Get(n,"native"),"event")=="player_message","native event retained and prioritized over pending GU");
   n=Req(b,pipe,"listen","GM",2);Check(J.Str(J.Get(n,"native"),"event")=="story_event","GM native event retained");
   Check(twNative==1&&gmNative==1,"no duplicate native waits while viewer processed");
   twRelease.Reset();
   var next=Req(b,pipe,"listen","TWITCH",2);Check(J.Str(J.Get(next,"message"),"author")=="Nova","second GU wasn't discarded");
   Check(J.Bool(b.Ack("TWITCH",J.Str(J.Get(next,"message"),"id"),J.Str(J.Get(next,"message"),"lease"),false),"ok"),"second GU ack");
   twRelease.Set();
   // Disconnected Twitch does not interfere with native delivery.
   b.SetConnection(false,"");
   n=Req(b,pipe,"listen","TWITCH",2);Check(J.Str(J.Get(n,"native"),"event")=="player_message","native continues without Twitch");
   // Native release preserved.
   b.NativeFixture=(role,seconds,ct)=>J.Obj("ok",false,"released",true,"error","The game has been closed");
   n=Req(b,pipe,"listen","TWITCH",2);Check(J.Bool(J.Get(n,"native"),"released"),"native release passed through");
  }
  Console.WriteLine("RESULT "+passed+" checks passed");return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}}
}
}
