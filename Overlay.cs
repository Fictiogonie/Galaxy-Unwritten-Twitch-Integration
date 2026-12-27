using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Collections.Generic;

namespace GUTwitch {
sealed class OverlayHost : IDisposable {
 public const int Port=17846;
 public const string Url="http://127.0.0.1:17846/overlay/";
 readonly Broker broker; readonly TcpListener listener; readonly Thread worker; volatile bool stopped;
 static readonly byte[] html=ReadHtml();
 static byte[] ReadHtml(){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Overlay.html"))using(var m=new MemoryStream()){if(s==null)throw new IOException("Overlay resource missing");s.CopyTo(m);return m.ToArray();}}
 public OverlayHost(Broker b,int port=Port){broker=b;listener=new TcpListener(IPAddress.Loopback,port);listener.Start(4);worker=new Thread(Run){IsBackground=true,Name="OBS overlay"};worker.Start();}
 public int BoundPort {get{return ((IPEndPoint)listener.LocalEndpoint).Port;}}
 void Run(){while(!stopped){try{using(var c=listener.AcceptTcpClient()){c.ReceiveTimeout=1000;c.SendTimeout=1000;Serve(c.GetStream());}}catch(SocketException){if(stopped)return;}catch(IOException){}catch(ObjectDisposedException){return;}}}
 void Serve(NetworkStream stream){
  byte[] buffer=new byte[4096];int offset=0;string request="";
  while(offset<buffer.Length){int read=stream.Read(buffer,offset,buffer.Length-offset);if(read<=0)return;offset+=read;request=Encoding.ASCII.GetString(buffer,0,offset);if(request.Contains("\r\n\r\n"))break;}
  if(!request.Contains("\r\n\r\n"))return;
  var lines=request.Split(new[]{"\r\n"},StringSplitOptions.None);var head=lines[0].Split(' ');
  string host=lines.FirstOrDefault(x=>x.StartsWith("Host:",StringComparison.OrdinalIgnoreCase))??"";
  if(host.Substring(Math.Min(5,host.Length)).Trim()!="127.0.0.1:"+BoundPort){Send(stream,403,"text/plain",Encoding.UTF8.GetBytes("Forbidden"));return;}
  if(head.Length!=3||head[0]!="GET"){Send(stream,405,"text/plain",Encoding.UTF8.GetBytes("Read only"));return;}
  if(head[1]=="/overlay/"||head[1]=="/overlay")Send(stream,200,"text/html; charset=utf-8",html);
  else if(head[1]=="/overlay/state")Send(stream,200,"application/json; charset=utf-8",Encoding.UTF8.GetBytes(J.Dump(broker.OverlaySnapshot())));
  else Send(stream,404,"text/plain",Encoding.UTF8.GetBytes("Not found"));
 }
 static void Send(NetworkStream s,int status,string type,byte[] body){
  var h=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+" "+(status==200?"OK":status==404?"Not Found":status==405?"Method Not Allowed":"Forbidden")+"\r\nContent-Type: "+type+"\r\nContent-Length: "+body.Length+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'\r\nConnection: close\r\n\r\n");s.Write(h,0,h.Length);s.Write(body,0,body.Length);
 }
 public void Dispose(){stopped=true;listener.Stop();}
}
}
