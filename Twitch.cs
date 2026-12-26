using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text.RegularExpressions;
namespace GUTwitch {
sealed class TwitchClient:IDisposable {
 const string Scope="user:read:chat"; internal const string Redirect="http://localhost:3000";
 readonly HttpClient http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15)};
 readonly Broker broker; readonly Action<string> status;readonly Action<string,string> showCode;
 readonly string client; string access="",refresh="",uid="",login="";DateTime validateAt;
 public TwitchClient(string id,Broker b,Action<string> s,Action<string,string> code){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;client=id;broker=b;status=s;showCode=code;}
 public static bool IdValid(string id){return Regex.IsMatch(id??"",@"^[A-Za-z0-9]{15,80}$");}
 async Task<Dictionary<string,object>> Post(string url,Dictionary<string,string> form,CancellationToken ct,bool acceptError=false){using(var result=await http.PostAsync(url,new FormUrlEncodedContent(form),ct)){var obj=J.Parse(await result.Content.ReadAsStringAsync());if(!result.IsSuccessStatusCode&&!acceptError)throw new IOException("Twitch request failed ("+(int)result.StatusCode+"). Check the public app Client ID.");return obj;}}
 void Store(Dictionary<string,object> d){access=J.Str(d,"access_token");refresh=J.Str(d,"refresh_token");if(access==""||refresh=="")throw new IOException("Twitch did not return valid credentials.");Local.SaveSecret(J.Dump(J.Obj("client_id",client,"access_token",access,"refresh_token",refresh)));}
 async Task<bool> Validate(CancellationToken ct){
  using(var req=new HttpRequestMessage(HttpMethod.Get,"https://id.twitch.tv/oauth2/validate")){req.Headers.Authorization=new AuthenticationHeaderValue("OAuth",access);using(var r=await http.SendAsync(req,ct)){if(r.StatusCode==HttpStatusCode.Unauthorized)return false;if(!r.IsSuccessStatusCode)throw new IOException("Twitch validation failed ("+(int)r.StatusCode+").");var d=J.Parse(await r.Content.ReadAsStringAsync());if(J.Str(d,"client_id")!=client||!J.Arr(J.Get(d,"scopes")).Select(Convert.ToString).SequenceEqual(new[]{Scope}))throw new IOException("Token scope or app identity mismatch.");uid=J.Str(d,"user_id");login=J.Str(d,"login");if(uid==""||login=="")throw new IOException("Twitch did not identify account.");validateAt=DateTime.UtcNow.AddMinutes(30);return true;}}
 }
 async Task<bool> TrySaved(CancellationToken ct){var saved=Local.LoadSecret();if(saved=="")return false;var s=J.Parse(saved);if(J.Str(s,"client_id")!=client)return false;access=J.Str(s,"access_token");refresh=J.Str(s,"refresh_token");if(access==""||refresh=="")return false;if(await Validate(ct))return true;return await Refresh(ct);}
 async Task<bool> Refresh(CancellationToken ct){var d=await Post("https://id.twitch.tv/oauth2/token",new Dictionary<string,string>{{"client_id",client},{"grant_type","refresh_token"},{"refresh_token",refresh}},ct,true);if(J.Str(d,"access_token")=="")return false;Store(d);return await Validate(ct);}
 internal static string Base64Url(byte[] x){return Convert.ToBase64String(x).TrimEnd('=').Replace('+','-').Replace('/','_');}
 internal static string RandomValue(){var bytes=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);return Base64Url(bytes);}
 internal static string Challenge(string verifier){using(var sha=SHA256.Create())return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));}
 internal static string AuthUrl(string client,string state,string challenge){return "https://id.twitch.tv/oauth2/authorize?response_type=code&client_id="+Uri.EscapeDataString(client)+"&redirect_uri="+Uri.EscapeDataString(Redirect)+"&scope="+Uri.EscapeDataString(Scope)+"&state="+Uri.EscapeDataString(state)+"&code_challenge="+Uri.EscapeDataString(challenge)+"&code_challenge_method=S256";}
 internal static Dictionary<string,string> ParseCallback(string request,string state){
  var lines=request.Split(new[]{"\r\n"},StringSplitOptions.None);if(lines.Length<2)return null;var first=lines[0].Split(' ');if(first.Length!=3||first[0]!="GET"||!first[1].StartsWith("/?")||!first[2].StartsWith("HTTP/1."))return null;
  var host=lines.Skip(1).Where(x=>x.StartsWith("Host:",StringComparison.OrdinalIgnoreCase)).Select(x=>x.Substring(5).Trim()).ToArray();
  if(host.Length!=1||!host[0].Equals("localhost:3000",StringComparison.OrdinalIgnoreCase))return null;
  var query=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var part in first[1].Substring(2).Split('&')){int i=part.IndexOf('=');if(i<=0)return null;var k=WebUtility.UrlDecode(part.Substring(0,i));var v=WebUtility.UrlDecode(part.Substring(i+1));if(query.ContainsKey(k))return null;query.Add(k,v);}
  string returned;if(!query.TryGetValue("state",out returned)||!String.Equals(returned,state,StringComparison.Ordinal))return null;
  if(query.ContainsKey("error"))return query;if(!query.ContainsKey("code")||query["code"].Length<1||query["code"].Length>2048)return null;return query;
 }
 static string ReadRequest(NetworkStream stream,CancellationToken ct){
  stream.ReadTimeout=1000;var b=new List<byte>();var end=DateTime.UtcNow.AddSeconds(3);
  while(b.Count<8192&&DateTime.UtcNow<end&&!ct.IsCancellationRequested){int x=stream.ReadByte();if(x<0)break;b.Add((byte)x);int n=b.Count;if(n>=4&&b[n-4]==13&&b[n-3]==10&&b[n-2]==13&&b[n-1]==10)return Encoding.ASCII.GetString(b.ToArray());}return "";
 }
 static void Reply(NetworkStream stream,bool valid,bool denied){string msg=valid?(denied?"Authorization cancelled. Return to Galaxy Unwritten Integration.":"Authorization received. You can close this tab and return to Galaxy Unwritten Integration."):"Invalid authorization callback.";
  byte[] body=Encoding.UTF8.GetBytes("<!doctype html><html><meta charset=utf-8><title>Galaxy Unwritten Integration</title><body style='background:#151822;color:#eee;font:20px Segoe UI;padding:4em'><h1>Galaxy Unwritten Integration</h1><p>"+msg+"</p></body></html>");
  byte[] headers=Encoding.ASCII.GetBytes("HTTP/1.1 "+(valid?"200 OK":"400 Bad Request")+"\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'\r\nConnection: close\r\nContent-Length: "+body.Length+"\r\n\r\n");stream.WriteTimeout=1000;stream.Write(headers,0,headers.Length);stream.Write(body,0,body.Length);
 }
 internal static async Task<string> WaitCallback(Action<string,string> open,string client,string verifier,string state,CancellationToken ct){
  var listeners=new List<TcpListener>();try{
   try{var l=new TcpListener(IPAddress.Loopback,3000);l.ExclusiveAddressUse=true;l.Start(4);listeners.Add(l);}catch(SocketException){throw new IOException("Local authorization port 3000 is already in use or unavailable. Close the other app and retry.");}
   if(Socket.OSSupportsIPv6){try{var l=new TcpListener(IPAddress.IPv6Loopback,3000);l.ExclusiveAddressUse=true;l.Start(4);listeners.Add(l);}catch(SocketException){}}
   open("",AuthUrl(client,state,Challenge(verifier)));var end=DateTime.UtcNow.AddMinutes(5);
   while(DateTime.UtcNow<end){ct.ThrowIfCancellationRequested();foreach(var l in listeners){if(!l.Pending())continue;Dictionary<string,string> query=null;
    try{using(var connection=l.AcceptTcpClient())using(var stream=connection.GetStream()){query=ParseCallback(ReadRequest(stream,ct),state);try{Reply(stream,query!=null,query!=null&&query.ContainsKey("error"));}catch(IOException){}}}catch(IOException){continue;}catch(SocketException){continue;}
    if(query!=null){if(query.ContainsKey("error"))throw new IOException("Twitch authorization cancelled or denied.");return query["code"];}
   }await Task.Delay(100,ct);}
   throw new IOException("Twitch authorization expired. Click Authorize Twitch to retry.");
  }finally{foreach(var l in listeners)l.Stop();}
 }
 async Task Authorize(CancellationToken ct){
  var verifier=RandomValue();var state=RandomValue();
  var code=await WaitCallback(showCode,client,verifier,state,ct);
  var d=await Post("https://id.twitch.tv/oauth2/token",new Dictionary<string,string>{{"client_id",client},{"grant_type","authorization_code"},{"code",code},{"code_verifier",verifier},{"redirect_uri",Redirect}},ct);
  Store(d);if(!await Validate(ct)){Local.ClearSecret();throw new IOException("New Twitch token was not validated.");}
 }
 async Task Subscribe(string session,CancellationToken ct){
  using(var req=new HttpRequestMessage(HttpMethod.Post,"https://api.twitch.tv/helix/eventsub/subscriptions")){req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",access);req.Headers.Add("Client-Id",client);req.Content=new StringContent(J.Dump(J.Obj("type","channel.chat.message","version","1","condition",J.Obj("broadcaster_user_id",uid,"user_id",uid),"transport",J.Obj("method","websocket","session_id",session))),Encoding.UTF8,"application/json");using(var r=await http.SendAsync(req,ct)){if(!r.IsSuccessStatusCode)throw new IOException("EventSub subscription failed ("+(int)r.StatusCode+").");}}
 }
 static Uri WsUri(string url){Uri u;if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="wss"||u.Host!="eventsub.wss.twitch.tv"||u.Port!=443||!string.IsNullOrEmpty(u.UserInfo))throw new IOException("Rejected unexpected Twitch socket address.");return u;}
 static async Task<Dictionary<string,object>> Read(ClientWebSocket ws,CancellationToken ct,int seconds){
  using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){timeout.CancelAfter(TimeSpan.FromSeconds(seconds));var bytes=new byte[4096];using(var ms=new MemoryStream()){while(true){var r=await ws.ReceiveAsync(new ArraySegment<byte>(bytes),timeout.Token);if(r.MessageType==WebSocketMessageType.Close)throw new IOException("Twitch socket closed.");if(r.MessageType!=WebSocketMessageType.Text)throw new IOException("Unexpected socket message.");ms.Write(bytes,0,r.Count);if(ms.Length>262144)throw new IOException("Message too large.");if(r.EndOfMessage)return J.Parse(Encoding.UTF8.GetString(ms.ToArray()));}}}
 }
 public static bool Ingest(Broker b,object envelope,string broadcaster){var meta=J.Get(envelope,"metadata");if(J.Str(meta,"message_type")!="notification"||J.Str(meta,"subscription_type")!="channel.chat.message")return false;var p=J.Get(envelope,"payload");var e=J.Get(p,"event");if(J.Str(e,"broadcaster_user_id")!=broadcaster)return false;return b.Add(J.Str(e,"message_id"),J.Str(e,"chatter_user_id"),J.Str(e,"chatter_user_login"),J.Str(J.Get(e,"message"),"text"));}
 async Task Listen(CancellationToken ct){
  ClientWebSocket ws=null;var url="wss://eventsub.wss.twitch.tv/ws";bool reconnect=false;
  try {while(!ct.IsCancellationRequested){var n=new ClientWebSocket();try{await n.ConnectAsync(WsUri(url),ct);var welcome=await Read(n,ct,10);if(J.Str(J.Get(welcome,"metadata"),"message_type")!="session_welcome")throw new IOException("Missing EventSub welcome.");var sess=J.Get(J.Get(welcome,"payload"),"session");var sid=J.Str(sess,"id");if(sid=="")throw new IOException("Missing session identifier.");int keep=Math.Max(20,Math.Min(120,J.Num(sess,"keepalive_timeout_seconds",30)+10));if(!reconnect)await Subscribe(sid,ct);if(ws!=null)ws.Dispose();ws=n;n=null;broker.SetConnection(true,login);status("Connected to "+login+" • Read-only");
   while(!ct.IsCancellationRequested){if(DateTime.UtcNow>=validateAt){if(!await Validate(ct)){if(!await Refresh(ct))throw new IOException("Twitch access expired. Reconnect.");throw new IOException("Twitch token refreshed; reconnecting.");}}
    var d=await Read(ws,ct,keep);var type=J.Str(J.Get(d,"metadata"),"message_type");
    if(type=="session_reconnect"){url=J.Str(J.Get(J.Get(d,"payload"),"session"),"reconnect_url");reconnect=true;break;}
    if(type=="revocation"){Local.ClearSecret();throw new InvalidOperationException("Twitch authorization revoked. Reconnect manually.");}
    Ingest(broker,d,uid);
   }
  }finally{if(n!=null)n.Dispose();}}}
  finally{if(ws!=null)ws.Dispose();}
 }
 public async Task Run(bool interactive,CancellationToken ct){
  if(!IdValid(client))throw new ArgumentException("Enter a registered public Twitch Client ID.");
  if(!await TrySaved(ct)){if(!interactive)throw new InvalidOperationException("Authorization required. Press Connect Twitch.");await Authorize(ct);}
  int failures=0;while(!ct.IsCancellationRequested){var connectedSince=DateTime.UtcNow;try{await Listen(ct);return;}catch(OperationCanceledException){if(ct.IsCancellationRequested)return;}catch(InvalidOperationException){throw;}catch(Exception e){if(ct.IsCancellationRequested)return;status("Twitch reconnect: "+SafeError(e));}
   broker.SetConnection(false,login);if((DateTime.UtcNow-connectedSince).TotalMinutes>1)failures=0;failures++;status("Connection interrupted • retry "+failures);if(failures>=8)throw new IOException("Connection interrupted repeatedly. Click Connect to retry.");await Task.Delay(TimeSpan.FromSeconds(Math.Min(30,2*failures)),ct);if(!await Validate(ct)&&!await Refresh(ct))throw new InvalidOperationException("Authorization expired. Press Connect.");
  }
 }
 public async Task Revoke(){try{var s=Local.LoadSecret();if(s!=""){var d=J.Parse(s);if(J.Str(d,"client_id")==client&&J.Str(d,"access_token")!=""){using(var r=await http.PostAsync("https://id.twitch.tv/oauth2/revoke",new FormUrlEncodedContent(new Dictionary<string,string>{{"client_id",client},{"token",J.Str(d,"access_token")}}))){if(!r.IsSuccessStatusCode)throw new IOException("Remote token revocation was not confirmed.");}}}}finally{Local.ClearSecret();}}
 public static string SafeError(Exception e){if(e is HttpRequestException){var inner=e;while(inner.InnerException!=null)inner=inner.InnerException;return "Twitch network request failed ("+inner.GetType().Name+"). "+(inner is WebException?"Check Internet, proxy and TLS.":"Check the Internet connection and retry.");}return e.Message;}
 public void Dispose(){http.Dispose();}
}
}


