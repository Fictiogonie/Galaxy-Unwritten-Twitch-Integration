using System;
using System.Net;
using System.Linq;
namespace GUTwitch {
static class OverlayTest {
 static int count;static void Check(bool v,string label){if(!v)throw new Exception("FAILED "+label);Console.WriteLine("PASS "+label);count++;}
 static string Get(string url){using(var c=new WebClient()){c.Proxy=null;return c.DownloadString(url);}}
 static object Data(string url){return J.Parse(Get(url+"state"));}
 static bool Viewer(object d,string who,string role,string state){return J.Arr(J.Get(d,"rows")).Any(r=>J.Str(r,"who")==who&&J.Str(r,"role")==role&&J.Str(r,"state")==state);}
 static void Main(){
 var b=new Broker();b.Configure(new Settings{Master=true});b.SetStatus(true,true);b.SetConnection(true,"private-account");
 using(var host=new OverlayHost(b,0)){
 string url="http://127.0.0.1:"+host.BoundPort+"/overlay/";
 Check(Get(url).Contains("TWITCH LINK")&&!Get(url).Contains("innerHTML"),"real local browser page, text-only rendering");
 Check(J.Bool(Data(url),"active")&&J.Num(Data(url),"waiting")==0,"game active, idle");
 b.Add("x1","u1","Archiviste","!GU Escort the flagship");b.Add("gm1","u3","HiddenGM","!GM secret plot");b.Add("bad1","u4","Spam","!GU https://example.com");
 var state=Get(url+"state");var d=J.Parse(state);
 Check(J.Num(d,"waiting")==2&&J.Num(d,"rejected")==1&&Viewer(d,"Archiviste","GU","queued")&&Viewer(d,"HiddenGM","GM","queued")&&Viewer(d,"Spam","GU","filtered"),"individual names, roles and counts");
 Check(!state.Contains("Escort")&&!state.Contains("secret plot")&&!state.Contains("https://")&&!state.Contains("private-account"),"never command text, story content or account");
 var m=J.Get(b.Wait("TWITCH",0),"message");Check(J.Num(Data(url),"processing")==1&&Viewer(Data(url),"Archiviste","GU","dispatching"),"dispatch");
 b.MarkSent("TWITCH",J.Str(m,"id"),J.Str(m,"lease"));
 Check(Viewer(Data(url),"Archiviste","GU","processing"),"sent state");
 b.Ack("TWITCH",J.Str(m,"id"),J.Str(m,"lease"),false);Check(J.Num(Data(url),"acknowledged")==1&&Viewer(Data(url),"Archiviste","GU","handled"),"ack confirmed");
 var m2=J.Get(b.Wait("GM",0),"message");b.Ack("GM",J.Str(m2,"id"),J.Str(m2,"lease"),true);Check(Viewer(Data(url),"HiddenGM","GM","deferred")&&J.Num(Data(url),"waiting")==1,"deferred state");
 b.Configure(new Settings{Master=true,Pause=true});Check(J.Num(Data(url),"waiting")==1,"pause keeps pending count");b.Configure(new Settings{Master=true});
 b.Add("x2","u2","Viewer42","!GU Return to base");var m3=J.Get(b.Wait("TWITCH",0),"message");
 var bad=b.Request(J.Obj("op","reject","role","TWITCH","key","wrong","id",J.Str(m3,"id"),"lease",J.Str(m3,"lease")));Check(!J.Bool(bad,"ok"),"rejection authenticated");
 var rejected=b.Request(J.Obj("op","reject","role","TWITCH","key",b.Key("TWITCH"),"id",J.Str(m3,"id"),"lease",J.Str(m3,"lease")));
 Check(J.Bool(rejected,"ok")&&J.Num(Data(url),"rejected")==2&&J.Num(Data(url),"acknowledged")==1&&Viewer(Data(url),"Viewer42","GU","rejected"),"explicit AI refusal, not ACK");
 Check(!J.Bool(b.Request(J.Obj("op","reject","role","TWITCH","key",b.Key("TWITCH"),"id",J.Str(m3,"id"),"lease",J.Str(m3,"lease"))),"ok"),"reject cannot replay");
 b.Configure(new Settings{Master=false});Check(J.Num(Data(url),"closed")==1&&Viewer(Data(url),"HiddenGM","GM","cleared"),"cancelled not accepted");
 b.Add("html","u5","<svg onload=bad>","!GU <script>bad</script>");Check(!Get(url+"state").Contains("<")&&Viewer(Data(url),"viewer","GU","queued"),"unsafe names suppressed");
 for(int i=0;i<320;i++)b.Add("bad-"+i,"spam-"+i,"ViewerSpam","!GU https://example.com");
 Check(J.Num(Data(url),"rejected")==322&&J.Arr(J.Get(Data(url),"rows")).Length<=24,"session counts persist beyond bounded journal");
 b.SetStatus(false,false);Check(!J.Bool(Data(url),"active")&&J.Arr(J.Get(Data(url),"rows")).Length==0,"hide and clear visible rows when game stops");
 try{Get(url+"unknown");throw new Exception("unknown path served");}catch(WebException e){Check(((HttpWebResponse)e.Response).StatusCode==HttpStatusCode.NotFound,"unknown path 404");}
 var request=(HttpWebRequest)WebRequest.Create(url+"state");request.Proxy=null;request.Method="POST";request.ContentLength=0;try{request.GetResponse();throw new Exception("POST permitted");}catch(WebException e){Check(((HttpWebResponse)e.Response).StatusCode==HttpStatusCode.MethodNotAllowed,"read-only server");}
 }Console.WriteLine(count+" overlay tests passed.");
 }
}
}
