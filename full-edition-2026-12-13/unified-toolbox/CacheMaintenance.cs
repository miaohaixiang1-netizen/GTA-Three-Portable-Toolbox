using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class CacheMaintenance {
    internal const string ButtonName="CleanShaderPipelineCache";
    const string FormatPipeline="VICPSOS",FormatShader="VICPSHD";
    static readonly string[] Busy={"larp","larp-xefg","larp-coop-local","larp-dlssnr-official","larp-df-dlssnr-official","larp-radio","larp-qq","larp-trainer","jaxe","delusion","delusion-zh","vodka","vodka-mvfg","vodka-nr-mvfg","game_scarlett_master"};
    static readonly Regex Retired=new Regex(@"^cache-old-\d{8}-\d{6}$",RegexOptions.IgnoreCase);
    static readonly Regex Bucket=new Regex(@"^[0-9a-f]{2}$",RegexOptions.IgnoreCase);
    static readonly Regex HashName=new Regex(@"^(?:[0-9a-f]{30}|[0-9a-f]{62})$",RegexOptions.IgnoreCase);
    internal sealed class Entry {
        internal string Path, Reason;internal bool Shader;internal long Bytes; internal DateTime Written;
    }
    static string Full(string p){return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
    static bool Within(string root,string p){return Full(p).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
    internal static bool IsSafe(string root,string p) {
        try{
            root=Full(root);p=Full(p);
            if(!Within(root,p))return false;
            var x=p;
            while(true) {
                if((File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)return false;
                if(String.Equals(x,root,StringComparison.OrdinalIgnoreCase)){for(var parent=Directory.GetParent(x);parent!=null;parent=parent.Parent)if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return false;return true;}
                x=Path.GetDirectoryName(x);
                if(x==null)return false;
            }
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static void CheckStopped(){
        var processes=Process.GetProcesses();
        try{if(processes.Any(p=>Busy.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase)))throw new IOException("请先退出游戏和管线预热，再清理缓存。 / Close the game and prewarming first.");}
        finally{foreach(var p in processes)p.Dispose();}
    }
    static bool HasFormat(byte[] bytes,string key,out char rev){
        rev='\0';var tag=Encoding.ASCII.GetBytes(key);
        for(int i=0;i+tag.Length<bytes.Length;i++){
            if(bytes[i]!=tag[0])continue;
            int j=1;while(j<tag.Length&&bytes[i+j]==tag[j])j++;
            if(j!=tag.Length)continue;
            char c=(char)bytes[i+j];
            if(c<'0'||c>'9')continue;
            if(rev!='\0'&&rev!=c)return false;
            rev=c;
        }
        return rev!='\0';
    }
    static char FormatFor(string root,string[] bins,string key){
        if(bins.Length==0)return '\0';
        char chosen='\0';
        try{
            foreach(var rel in bins){
                string p=Path.Combine(root,rel);
                if(!IsSafe(root,p)||new FileInfo(p).Length>128L*1024*1024)return '\0';
                char found;
                if(!HasFormat(File.ReadAllBytes(p),key,out found)||(chosen!='\0'&&chosen!=found))return '\0';
                chosen=found;
            }
        }catch(IOException){return '\0';}catch(UnauthorizedAccessException){return '\0';}
        return chosen;
    }
    static string[] EnginePaths(string edition){
        if(edition=="LARP")return new[]{@"bin\larp.exe",@"bin\larp-dlssnr-official.exe",@"bin\larp-xefg.exe",@"bin\larp-coop-local.exe"};
        if(edition=="Delusion")return new[]{@"bin\larp.exe",@"bin\larp-df-dlssnr-official.exe",@"bin\larp-trainer.exe",@"bin\larp-radio.exe",@"bin\larp-qq.exe",@"bin\larp-coop-local.exe"};
        if(edition=="JAXE")return new[]{@"bin\jaxe.exe"};
        if(edition=="VODKA")return new[]{"vodka.exe","vodka-mvfg.exe","vodka-nr-mvfg.exe"};
        return new string[0];
    }
    static IEnumerable<string> CacheRoots(string root,string edition){
        var names=new List<string>{"cache"}; string activeJaxe=null;
        if(edition=="LARP"){names.Add("cache-dlss5");names.Add("cache-xefg");}
        if(edition=="Delusion")names.Add("cache-dlss5");
        if(edition=="VODKA")names.Add("cache-mvfg");
        if(edition=="LARP"||edition=="Delusion"){
            foreach(var mode in new[]{"local","lan"})foreach(var role in new[]{"host","guest"})names.Add(Path.Combine("coop-"+mode+"-"+role,"cache"));
        }
        if(edition=="JAXE"){
            var ini=Path.Combine(root,"jaxe.ini");
            if(File.Exists(ini)&&IsSafe(root,ini)){
                foreach(var line in File.ReadLines(ini)){
                    var m=Regex.Match(line,@"^\s*CacheDir\s*=\s*(.*?)\s*$",RegexOptions.IgnoreCase);
                    if(!m.Success||String.IsNullOrWhiteSpace(m.Groups[1].Value))continue;
                    try{var p=Full(m.Groups[1].Value.Trim('"'));activeJaxe=p;if(Within(root,p)&&String.Equals(Path.GetFileName(p),"cache",StringComparison.OrdinalIgnoreCase))names.Add(p);}
                    catch(ArgumentException){}
                }
            }
            names.AddRange(Directory.EnumerateDirectories(root,"cache-old-*",SearchOption.TopDirectoryOnly).Where(p=>Retired.IsMatch(Path.GetFileName(p))&&(activeJaxe==null||(!String.Equals(Full(p),activeJaxe,StringComparison.OrdinalIgnoreCase)&&!Within(Full(p),activeJaxe)))));
        }
        return names.Select(n=>Full(Path.Combine(root,n))).Distinct(StringComparer.OrdinalIgnoreCase);
    }
    static void Consider(List<Entry> items,string root,string p,bool shader,bool retired,string family,char want){
        if(!File.Exists(p)||!IsSafe(root,p))return;
        var f=new FileInfo(p);
        string reason=(retired?"retired":f.Length==0?"empty":null);
        if(reason==null&&want!='\0'&&family!=null&&f.Length>=8){
            var h=new byte[8];int n;
            using(var s=File.Open(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))n=s.Read(h,0,h.Length);
            if(n==8){
                var tag=Encoding.ASCII.GetString(h);
                if(tag.StartsWith(family,StringComparison.Ordinal)&&tag[7]>='0'&&tag[7]<='9'&&tag[7]!=want)reason="format";
            }
        }
        if(reason!=null)items.Add(new Entry{Path=p,Shader=shader,Bytes=f.Length,Written=f.LastWriteTimeUtc,Reason=reason});
    }
    static void HashFiles(List<Entry> items,string root,string folder,bool shader,bool retired){
        if(!Directory.Exists(folder)||!IsSafe(root,folder))return;
        foreach(var d in Directory.EnumerateDirectories(folder)){
            if(!Bucket.IsMatch(Path.GetFileName(d))||!IsSafe(root,d))continue;
            foreach(var p in Directory.EnumerateFiles(d)){
                if(!HashName.IsMatch(Path.GetFileName(p)))continue;
                // Active hash-addressed blobs can be valid across engine versions.
                if(retired||new FileInfo(p).Length==0)Consider(items,root,p,shader,retired,null,'\0');
            }
        }
    }
    internal static List<Entry> Scan(string root,string edition){
        root=Full(root);var items=new List<Entry>();
        var roots=CacheRoots(root,edition).Where(p=>Directory.Exists(p)&&IsSafe(root,p)).ToArray();
        if(roots.Length==0)return items;
        var bins=EnginePaths(edition);
        char pipeline=FormatFor(root,bins,FormatPipeline),shader=FormatFor(root,bins,FormatShader);
        foreach(var cache in roots){
            bool retired=edition=="JAXE"&&Retired.IsMatch(Path.GetFileName(cache))
                && String.Equals(Path.GetDirectoryName(cache),root,StringComparison.OrdinalIgnoreCase);
            var pl=Path.Combine(cache,"pipelines");
            Consider(items,root,Path.Combine(pl,"created-pipelines.bin"),false,retired,FormatPipeline,pipeline);
            Consider(items,root,Path.Combine(pl,"created-shaders.bin"),true,retired,FormatShader,shader);
            if(retired)foreach(var n in new[]{"drawn-pipelines.txt","quad-pipelines.txt"}){
                Consider(items,root,Path.Combine(pl,n),false,true,null,'\0');
            }
            HashFiles(items,root,Path.Combine(pl,"blobs"),false,retired);
            HashFiles(items,root,Path.Combine(cache,"shaders"),true,retired);
        }
        return items;
    }
    internal static int ApplyVerified(string root,string edition,IEnumerable<Entry> selected){
        root=Full(root);
        var latest=Scan(root,edition).ToDictionary(e=>e.Path,StringComparer.OrdinalIgnoreCase);
        int count=0;
        foreach(var e in selected){
            Entry now;
            if(!latest.TryGetValue(e.Path,out now)||now.Reason!=e.Reason||now.Written!=e.Written||now.Bytes!=e.Bytes||!IsSafe(root,e.Path))continue;
            var f=new FileInfo(e.Path);
            if(!f.Exists||f.Length!=e.Bytes||f.LastWriteTimeUtc!=e.Written)continue;
            try{File.Delete(e.Path);count++;}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return count;
    }
    internal static Button Make(Form owner,string root,string edition,bool en,Action<string> log){
        var b=new Button{Name=ButtonName,Text=en?"Clean obsolete shader / pipeline cache":"清理过时管线 / 着色器缓存",TextAlign=System.Drawing.ContentAlignment.MiddleLeft};
        b.Click+=async (sender,args)=>{
            if(!b.Enabled)return;
            b.Enabled=false;
            try{
                CheckStopped();
                log(en?"Checking this project's caches…":"正在扫描本组缓存…");
                var found=await Task.Run(()=>Scan(root,edition));
                if(owner.IsDisposed)return;
                if(found.Count==0){
                    var no=en?"No confirmed obsolete entries. Compatible or unidentified cache files were kept.":"未找到可确认的过时缓存。可复用或无法确认的缓存已保留。";
                    log(no);MessageBox.Show(owner,no,b.Text);return;
                }
                using(var d=new Form{Text=b.Text,Width=535,Height=265,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false}) {
                    var note=new Label{Left=16,Top=14,Width=485,Height=49,Text=en?"Only confirmed obsolete indexes, empty entries and known retired caches are listed. Saves, settings and other caches are untouched.":"只列出确认不兼容的索引、空缓存和已退役的缓存备份。存档、设置和其他缓存不动。"};
                    var shaders=found.Where(e=>e.Shader).ToArray();var pipelines=found.Where(e=>!e.Shader).ToArray();
                    var sh=new CheckBox{Left=16,Top=72,Width=475,Enabled=shaders.Length!=0,Checked=shaders.Length!=0,Text=(en?"Shader cache: ":"着色器缓存：")+Summary(shaders,en)};
                    var pl=new CheckBox{Left=16,Top=108,Width=475,Enabled=pipelines.Length!=0,Checked=pipelines.Length!=0,Text=(en?"Pipeline cache: ":"管线缓存：")+Summary(pipelines,en)};
                    var yes=new Button{Left=281,Top=164,Width=107,Height=30,Text=en?"Clean selected":"清理所选",DialogResult=DialogResult.OK};
                    var no=new Button{Left=399,Top=164,Width=99,Height=30,Text=en?"Cancel":"取消",DialogResult=DialogResult.Cancel};
                    d.CancelButton=no;d.Controls.AddRange(new Control[]{note,sh,pl,yes,no});
                    if(d.ShowDialog(owner)!=DialogResult.OK)return;
                    var pick=found.Where(e=>e.Shader?sh.Checked:pl.Checked).ToArray();
                    if(pick.Length==0)return;
                    CheckStopped();
                    int n=await Task.Run(()=>{CheckStopped();return ApplyVerified(root,edition,pick);});
                    log(en?String.Format("Cleaned {0} entries; skipped {1} changed or locked.",n,pick.Length-n):String.Format("已清理 {0} 项；{1} 项变动或被占用，已跳过。",n,pick.Length-n));
                }
            }catch(Exception e){log(e.Message);if(!owner.IsDisposed)MessageBox.Show(owner,e.Message,b.Text);}
            finally{if(!b.IsDisposed)b.Enabled=true;}
        };
        return b;
    }
    static string Summary(Entry[] arr,bool en){return String.Format(en?"{0} items · {1:F1} MiB":"{0} 项 · {1:F1} MiB",arr.Length,arr.Sum(e=>e.Bytes)/1048576.0);}
}