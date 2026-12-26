using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;
using System.Text.RegularExpressions;
namespace GUTwitch {
sealed class VdfToken {public int Start,End;public string Value;public char Kind;}
sealed class VdfNode {
 public VdfToken Key,Value,Open,Close;public List<VdfNode> Children;public bool Object{get{return Children!=null;}}
 public VdfNode Find(string name){if(Children==null)return null;var a=Children.Where(n=>n.Key.Value.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();if(a.Length>1)throw new IOException("Ambiguous Steam configuration key.");return a.FirstOrDefault();}
}
sealed class VdfDoc {
 readonly string s;int pos;VdfToken buffered;public VdfNode Root;
 public VdfDoc(string str){s=str;Root=new VdfNode{Children=Read(false,0)};if(pos<s.Length&&Next()!=null)throw new IOException("Unexpected trailing VDF content.");}
 VdfToken Next(){if(buffered!=null){var b=buffered;buffered=null;return b;}
  while(pos<s.Length){if(char.IsWhiteSpace(s[pos])||s[pos]=='\uFEFF'){pos++;continue;}if(s[pos]=='/'&&pos+1<s.Length&&s[pos+1]=='/'){while(pos<s.Length&&s[pos]!='\n')pos++;continue;}break;}
  if(pos>=s.Length)return null;int start=pos;char c=s[pos++];if(c=='{'||c=='}')return new VdfToken{Start=start,End=pos,Kind=c,Value=c.ToString()};
  var sb=new StringBuilder();if(c=='"'){bool closed=false;while(pos<s.Length){char x=s[pos++];if(x=='"'){closed=true;break;}if(x=='\\'&&pos<s.Length){char k=s[pos];if(k=='\\'||k=='"'){sb.Append(k);pos++;continue;}}sb.Append(x);}if(!closed)throw new IOException("Unclosed Steam string.");}
  else {if(c=='#'||c=='[')throw new IOException("Unsupported Steam configuration directive.");sb.Append(c);while(pos<s.Length&&!char.IsWhiteSpace(s[pos])&&s[pos]!='{'&&s[pos]!='}'&&s[pos]!='"')sb.Append(s[pos++]);}
  return new VdfToken{Start=start,End=pos,Kind='s',Value=sb.ToString()};
 }
 List<VdfNode> Read(bool inside,int depth){if(depth>64)throw new IOException("Steam file nesting too deep.");var result=new List<VdfNode>();while(true){var k=Next();if(k==null){if(inside)throw new IOException("Unclosed Steam object.");return result;}if(k.Kind=='}'){if(!inside)throw new IOException("Unexpected closing brace.");buffered=k;return result;}if(k.Kind!='s')throw new IOException("Invalid Steam key.");var v=Next();if(v==null)throw new IOException("Missing Steam value.");var n=new VdfNode{Key=k};if(v.Kind=='{'){n.Open=v;n.Children=Read(true,depth+1);n.Close=Next();if(n.Close==null||n.Close.Kind!='}')throw new IOException("Invalid Steam object.");}else if(v.Kind=='s')n.Value=v;else throw new IOException("Invalid Steam value.");result.Add(n);}}
 public VdfNode At(params string[] path){var p=Root;foreach(var n in path){p=p.Find(n);if(p==null)return null;}return p;}
 public static string Quote(string s){return "\""+s.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
 public static string Replace(string s,int from,int to,string val){return s.Substring(0,from)+val+s.Substring(to);}
 public static int LineStart(string s,int pos){while(pos>0&&s[pos-1]!='\n')pos--;return pos;}
 public static string Indent(string s,int pos){int from=LineStart(s,pos);var t=s.Substring(from,pos-from);if(t.Any(c=>c!=' '&&c!='\t'&&c!='\r'))throw new IOException("Unsupported inline Steam block.");return t;}
 public static string RemoveLine(string s,int start,int end){int a=LineStart(s,start);if(s.Substring(a,start-a).Any(c=>c!=' '&&c!='\t'&&c!='\r'))throw new IOException("Unsafe Steam row removal.");int z=end;while(z<s.Length&&(s[z]==' '||s[z]=='\t'||s[z]=='\r'))z++;if(z>=s.Length||s[z]!='\n')throw new IOException("Unsafe Steam row removal.");return Replace(s,a,z+1,"");}
}
sealed class SteamChange {
 public string path,oldRaw,oldValue,newValue,wrapper;public bool appExisted,optionExisted;public string Original,Modified;
}
static class SteamLaunch {
 static string AppId="5489350";static readonly string[] Apps={"UserLocalConfigStore","Software","Valve","Steam","apps"};
 static VdfNode FindApps(string s){var a=new VdfDoc(s).At(Apps);if(a==null||!a.Object)throw new IOException("Steam app settings not found. Use manual launch option.");return a;}
 public static SteamChange Plan(string s,string wrapper){
  var apps=FindApps(s);var app=apps.Find(AppId);if(app!=null&&!app.Object)throw new IOException("Unexpected Galaxy Unwritten settings.");var opt=app==null?null:app.Find("LaunchOptions");if(opt!=null&&opt.Object)throw new IOException("Unexpected Steam launch option type.");
  var old=opt==null?"":opt.Value.Value;if(old.IndexOf("%command%",StringComparison.OrdinalIgnoreCase)>=0||old.IndexOf("GU-Twitch.exe",StringComparison.OrdinalIgnoreCase)>=0)throw new IOException("Existing Steam launch wrapper must be configured manually, to avoid overriding another mod.");
  var p=new SteamChange{oldValue=old,oldRaw=opt==null?"":s.Substring(opt.Value.Start,opt.Value.End-opt.Value.Start),wrapper=wrapper,newValue=wrapper+(old.Length==0?"":" "+old),appExisted=app!=null,optionExisted=opt!=null,Original=s};
  if(opt!=null)p.Modified=VdfDoc.Replace(s,opt.Value.Start,opt.Value.End,VdfDoc.Quote(p.newValue));
  else {var parent=app??apps;var indent=VdfDoc.Indent(s,parent.Close.Start);var nl=s.Contains("\r\n")?"\r\n":"\n";int at=VdfDoc.LineStart(s,parent.Close.Start);string add=app!=null?indent+"\t\"LaunchOptions\"\t\t"+VdfDoc.Quote(p.newValue)+nl:indent+"\t\""+AppId+"\""+nl+indent+"\t{"+nl+indent+"\t\t\"LaunchOptions\"\t\t"+VdfDoc.Quote(p.newValue)+nl+indent+"\t}"+nl;
   p.Modified=VdfDoc.Replace(s,at,at,add);}
  var n=FindApps(p.Modified).Find(AppId).Find("LaunchOptions");if(n==null||n.Value.Value!=p.newValue)throw new IOException("Steam change verification failed.");return p;
 }
 public static string Undo(string s,SteamChange p){
  var apps=FindApps(s);var app=apps.Find(AppId);if(app==null)return s;var opt=app.Find("LaunchOptions");if(opt==null)return s;string val=opt.Value.Value;
  if(val==p.newValue){if(p.optionExisted)return VdfDoc.Replace(s,opt.Value.Start,opt.Value.End,p.oldRaw);if(!p.appExisted&&app.Children.Count==1)return VdfDoc.RemoveLine(s,app.Key.Start,app.Close.End);return VdfDoc.RemoveLine(s,opt.Key.Start,opt.Value.End);}
  if(val==p.wrapper){return VdfDoc.Replace(s,opt.Value.Start,opt.Value.End,VdfDoc.Quote(""));} if(val.StartsWith(p.wrapper+" ",StringComparison.Ordinal)){string after=val.Substring(p.wrapper.Length+1);return VdfDoc.Replace(s,opt.Value.Start,opt.Value.End,VdfDoc.Quote(after));}
  if(val.IndexOf("GU-Twitch.exe",StringComparison.OrdinalIgnoreCase)>=0)throw new IOException("The Steam option was manually changed and still references Twitch Integration. Remove that wrapper in Steam before uninstalling.");return s;
 }
 static string Root(){string root=Convert.ToString(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",""));if(string.IsNullOrEmpty(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");root=Path.GetFullPath(root);if(!File.Exists(Path.Combine(root,"steam.exe")))throw new IOException("Steam installation not found.");return root;}
 static void NoReparse(string p){if((Directory.Exists(p)||File.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Steam config is a reparse point; use manual option.");}
 static string ValidatePath(string path){string root=Root(),basePath=Path.Combine(root,"userdata")+Path.DirectorySeparatorChar;string full=Path.GetFullPath(path);if(!full.StartsWith(basePath,StringComparison.OrdinalIgnoreCase)||!Regex.IsMatch(full.Substring(basePath.Length),@"^\d+\\config\\localconfig\.vdf$",RegexOptions.IgnoreCase))throw new IOException("Refused unexpected Steam config path.");for(var q=full;q.Length>=basePath.Length;q=Path.GetDirectoryName(q))NoReparse(q);return full;}
 public static string Locate(){var root=Root();var userDir=Path.Combine(root,"userdata");var paths=Directory.GetDirectories(userDir).Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^\d+$")).Select(p=>Path.Combine(p,"config","localconfig.vdf")).Where(File.Exists).ToArray();
  if(paths.Length==1)return ValidatePath(paths[0]);var f=Path.Combine(root,"config","loginusers.vdf");if(!File.Exists(f))throw new IOException("Multiple Steam users: configure manually.");var users=new VdfDoc(File.ReadAllText(f)).At("users");if(users==null)throw new IOException("Steam account not identifiable.");
  var candidates=users.Children.Where(x=>x.Object&&x.Find("MostRecent")!=null&&x.Find("MostRecent").Value.Value=="1").ToArray();if(candidates.Length!=1)throw new IOException("Multiple Steam users: configure manually.");
  ulong id;if(!ulong.TryParse(candidates[0].Key.Value,out id)||id<76561197960265728UL)throw new IOException("Steam account id invalid.");var target=Path.Combine(userDir,(id-76561197960265728UL).ToString(),"config","localconfig.vdf");if(!File.Exists(target))throw new IOException("Active Steam config not found.");return ValidatePath(target);}
 static void Closed(){if(Process.GetProcessesByName("steam").Length>0)throw new IOException("Exit Steam completely before changing launch settings, then rerun Setup.");}
 static string Read(string path,out bool bom){byte[] b=File.ReadAllBytes(path);if(b.Length>32*1024*1024)throw new IOException("Steam config too large.");bom=b.Length>=3&&b[0]==239&&b[1]==187&&b[2]==191;return new UTF8Encoding(false,true).GetString(b,bom?3:0,b.Length-(bom?3:0));}
 static void Write(string path,string original,string changed,bool bom){if(original==changed)return;Closed();bool again;var read=Read(path,out again);if(again!=bom||read!=original)throw new IOException("Steam config changed while preparing edit; retry.");var enc=new UTF8Encoding(bom,true);string tmp=path+".guti-"+Guid.NewGuid().ToString("N")+".tmp",bak=tmp+".bak";try{File.WriteAllText(tmp,changed,enc);Closed();if(Read(path,out again)!=original||again!=bom)throw new IOException("Concurrent Steam config change.");File.Replace(tmp,path,bak,true);if(Read(path,out again)!=changed||again!=bom)throw new IOException("Steam change verification failed. Recovery: "+Path.GetFileName(bak));File.Delete(bak);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 public static bool HasRecord(){return File.Exists(Path.Combine(Local.Root,"steam-launch.json"));}
 static SteamChange Load(){var d=J.Parse(Local.LoadText("steam-launch.json"));return new SteamChange{path=J.Str(d,"path"),wrapper=J.Str(d,"wrapper"),oldValue=J.Str(d,"oldValue"),oldRaw=J.Str(d,"oldRaw"),newValue=J.Str(d,"newValue"),appExisted=J.Bool(d,"appExisted"),optionExisted=J.Bool(d,"optionExisted")};}
 public static void CheckReady(string wrapper){Closed();var path=Locate();if(!HasRecord()){bool bom;Plan(Read(path,out bom),wrapper);}}
 public static void Enable(string wrapper){Closed();var path=Locate();if(HasRecord()){var prior=Load();if(prior.wrapper==wrapper&&prior.path==path){bool b;var a=FindApps(Read(path,out b)).Find(AppId);var o=a==null?null:a.Find("LaunchOptions");if(o!=null&&o.Value.Value==prior.newValue)return;}Restore();}
  bool bom;var s=Read(path,out bom);var p=Plan(s,wrapper);p.path=path;Local.SaveText("steam-launch.json",J.Dump(J.Obj("path",p.path,"wrapper",p.wrapper,"oldValue",p.oldValue,"oldRaw",p.oldRaw,"newValue",p.newValue,"appExisted",p.appExisted,"optionExisted",p.optionExisted)));Write(path,s,p.Modified,bom);
 }
 public static void Restore(){if(!HasRecord())return;Closed();var p=Load();var path=ValidatePath(p.path);bool bom;var s=Read(path,out bom);var output=Undo(s,p);Write(path,s,output,bom);File.Delete(Path.Combine(Local.Root,"steam-launch.json"));}
 public static int DryRun(){string wrapper="\"C:\\GU-test\\GU-Twitch.exe\" --steam %command%";bool bom;string path=Locate(),s=Read(path,out bom);var p=Plan(s,wrapper);if(Undo(p.Modified,p)!=s)throw new IOException("Dry-run did not restore original bytes.");Console.WriteLine("PASS real Steam structure read-only, simulated patch and exact restoration; no file changes.");return 0;}
 public static int SelfTest(){string w="\"C:\\Steam Library\\GU-Twitch.exe\" --steam %command%";string head="\"UserLocalConfigStore\"\r\n{\r\n\t\"Software\"\r\n\t{\r\n\t\t\"Valve\"\r\n\t\t{\r\n\t\t\t\"Steam\"\r\n\t\t\t{\r\n\t\t\t\t\"apps\"\r\n\t\t\t\t{\r\n";string tail="\t\t\t\t\t\"42\"\r\n\t\t\t\t\t{\r\n\t\t\t\t\t\t\"LaunchOptions\"\t\"-other\"\r\n\t\t\t\t\t}\r\n\t\t\t\t}\r\n\t\t\t}\r\n\t\t}\r\n\t}\r\n}\r\n";
  var existing=head+"\t\t\t\t\t\"5489350\"\r\n\t\t\t\t\t{\r\n\t\t\t\t\t\t\"LaunchOptions\"\t\"-windowed -foo \\\"a b\\\"\"\r\n\t\t\t\t\t}\r\n"+tail;var noOpt=head+"\t\t\t\t\t\"5489350\"\r\n\t\t\t\t\t{\r\n\t\t\t\t\t\t\"LastPlayed\"\t\"1\"\r\n\t\t\t\t\t}\r\n"+tail;var absent=head+tail;
  foreach(var s in new[]{existing,noOpt,absent}){var p=Plan(s,w);if(Undo(p.Modified,p)!=s)throw new IOException("Exact restoration failed.");if(new VdfDoc(p.Modified).At("UserLocalConfigStore","Software","Valve","Steam","apps","42","LaunchOptions").Value.Value!="-other")throw new IOException("Other app modified.");}
  var prior=Plan(existing,w);var userUpdated=prior.Modified.Replace(VdfDoc.Quote(prior.newValue),VdfDoc.Quote(prior.wrapper+" -user-new"));var restore=Undo(userUpdated,prior);if(FindApps(restore).Find(AppId).Find("LaunchOptions").Value.Value!="-user-new")throw new IOException("New user flags lost.");
  var replaced=prior.Modified.Replace(VdfDoc.Quote(prior.newValue),"\"-new-only\"");if(Undo(replaced,prior)!=replaced)throw new IOException("User override lost.");
  bool refused=false;try{Plan(existing.Replace("-windowed","tool %command%"),w);}catch(IOException){refused=true;}if(!refused)throw new IOException("Existing third-party wrapper not protected.");Console.WriteLine("PASS Steam VDF: prior options, missing property, missing app, exact undo, other app preservation, user edits, third-party wrapper protection.");return 0;}
}
}



