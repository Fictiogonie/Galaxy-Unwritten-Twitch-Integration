using System;using System.Linq;using System.Net;using System.Net.Sockets;using System.Text;using System.IO;using System.Threading;using System.Threading.Tasks;using GUTwitch;
class OAuthTest {
 static void Check(bool v,string n){if(!v)throw new Exception(n);Console.WriteLine("PASS "+n);}
 static string Req(string q,string host="localhost:3000"){return "GET /?"+q+" HTTP/1.1\r\nHost: "+host+"\r\nConnection: close\r\n\r\n";}
 static string Send(string req){using(var c=new TcpClient("127.0.0.1",3000))using(var s=c.GetStream()){s.ReadTimeout=5000;byte[] b=Encoding.ASCII.GetBytes(req);s.Write(b,0,b.Length);using(var r=new StreamReader(s))return r.ReadToEnd();}}
 static int Main(){try{
  string v=TwitchClient.RandomValue(),st=TwitchClient.RandomValue();
  Check(v.Length==43&&st.Length==43&&v!=st,"random PKCE state and verifier");
  Check(TwitchClient.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk")=="E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM","RFC 7636 S256 fixture");
  Check(TwitchClient.ParseCallback(Req("code=x&state=bad"),st)==null,"reject wrong state");
  Check(TwitchClient.ParseCallback(Req("code=x&state="+st+"&state="+st),st)==null,"reject duplicate state");
  Check(TwitchClient.ParseCallback(Req("code=x&state="+st,"wrong.test:3000"),st)==null,"reject wrong host");
  using(var cancel=new CancellationTokenSource(15000))using(var opened=new ManualResetEventSlim()){
   string url=null;var t=Task.Run(()=>TwitchClient.WaitCallback((a,b)=>{url=b;opened.Set();},Settings.RegisteredClientId,v,st,cancel.Token));
   Check(opened.Wait(5000),"temporary loopback listener bound before browser opens");
   Check(url.StartsWith("https://id.twitch.tv/oauth2/authorize?")&&url.Contains("code_challenge_method=S256")&&url.Contains("scope=user%3Aread%3Achat"),"official read-only authorization URL");
   Check(Send(Req("code=bad&state=wrong")).Contains("400 Bad Request"),"wrong state does not consume session");
   Check(Send(Req("code=synthetic-fixture&state="+st)).Contains("200 OK"),"valid callback returns browser closing page");
   Check(t.Result=="synthetic-fixture","callback delivered exact code");
  }
  using(var cancel=new CancellationTokenSource())using(var opened=new ManualResetEventSlim()){
   var t=Task.Run(()=>TwitchClient.WaitCallback((a,b)=>opened.Set(),Settings.RegisteredClientId,v,st,cancel.Token));Check(opened.Wait(5000),"listener reusable");cancel.Cancel();try{t.Wait();throw new Exception("cancel failed");}catch(AggregateException e){Check(e.InnerException is OperationCanceledException,"cancel closes listener");}
  }
  ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  try{var req=(HttpWebRequest)WebRequest.Create("https://id.twitch.tv/oauth2/validate");req.Timeout=15000;using(var r=(HttpWebResponse)req.GetResponse())Console.WriteLine("TLS reachable HTTP "+(int)r.StatusCode);}catch(WebException e){var r=e.Response as HttpWebResponse;if(r!=null){Console.WriteLine("TLS reachable HTTP "+(int)r.StatusCode+" (no token expected)");r.Dispose();}else Console.WriteLine("NETWORK CHECK NOT VERIFIED: "+e.Status);}
  return 0;
 }catch(Exception e){Console.WriteLine(e.GetType().Name+": "+e.Message);return 1;}}
}