using System.Windows.Forms;
using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;

internal static class NetEaseRadio {
    internal const string Plugin = "vi_radio.asi";
    internal const string AssetDir = @"组件\NetEase.Radio";
    internal const string HookDir = @"组件\Kerosene";
    internal const string Hook = "ViceHook.dll";
    static readonly string[] Files = {"icon_rgba.bin", "vi_radio.toml", Plugin};
    static readonly string[] Hashes = {
        "B019615B7FD3B1C23531C7CFD9BE1D501642F887399D83E9C39D7DC759F34E97",
        "A486C80089978E4C73516FBC8CFA5BFA5CDBE37C36479C45B7E6C1CF76D41A94",
        "20BB169C9703E1ACFA1FE9E42CF94E7F81E67550182825BA7B358907B2F3232A"
    };
    const string HookHash = "BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36";
    internal const string ButtonName="NetEaseRadioSettings";
    internal static string Label(bool en){ return en?"NetEase Radio mod":"网易云电台 MOD"; }
    static string Assets(string root) {
        var d=new DirectoryInfo(Path.GetFullPath(root));
        for(int i=0;i<4&&d!=null;i++,d=d.Parent){
            string dir=Path.Combine(d.FullName,@"统一工具箱源码\共享组件\NetEase.Radio");
            if(File.Exists(Path.Combine(dir,Plugin)))return dir;
        }
        throw new IOException("NetEase Radio shared component not found.");
    }
    internal static void ShowSettings(System.Windows.Forms.IWin32Window owner,string root,bool en,Action<string> report) {
        foreach(string n in new[]{"vodka","vodka-mvfg","vodka-nr-mvfg","larp","larp-trainer","larp-qq","larp-radio","larp-dlssnr-official","larp-df-dlssnr-official","jaxe"}){
            var pp=System.Diagnostics.Process.GetProcessesByName(n);
            try { foreach(var pp0 in pp) if(!pp0.HasExited&&pp0.MainModule.FileName.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new IOException(en?"Exit this game's current session first.":"请先退出这一组正在运行的游戏。"); }
            finally { foreach(var pp0 in pp) pp0.Dispose(); }
        }
        string marker=Path.Combine(root,"mods","netease-native-follow.disabled");
        string old=Path.Combine(root,"RadioSub","netease-native-follow.disabled");
        bool radioOn=Enabled(root), lyricsOn=!File.Exists(marker)&&!File.Exists(old);
        bool isD=string.Equals(Path.GetFileName(root),"Delusion-2.0",StringComparison.OrdinalIgnoreCase);
        bool supported=!isD||File.Exists(Path.Combine(root,"bin","larp-radio.exe"));
        using(var box=new System.Windows.Forms.Form()){
            box.Text=Label(en);box.StartPosition=System.Windows.Forms.FormStartPosition.CenterParent;
            box.ClientSize=new System.Drawing.Size(560,270);box.Font=new System.Drawing.Font("Microsoft YaHei UI",10);
            box.FormBorderStyle=System.Windows.Forms.FormBorderStyle.FixedDialog;box.MaximizeBox=false;box.MinimizeBox=false;
            var mod=new System.Windows.Forms.CheckBox{Name="NetEaseModEnabled",Text=en?"Enable NetEase Radio mod":"启用网易云电台 MOD",Checked=radioOn,AutoSize=true,Enabled=supported||radioOn};
            var lyrics=new System.Windows.Forms.CheckBox{Name="NetEaseNativeLyrics",Text=en?"Show native NetEase lyrics while listening to this station":"听网易云电台时显示原生桌面歌词",Checked=lyricsOn,AutoSize=true,Enabled=radioOn&&supported};
            var info=new System.Windows.Forms.Label{AutoSize=false,Text=en?
              "Use the NetEase desktop app and its global Ctrl+Alt+D shortcut. Configure the appearance in NetEase. No online lyric lookup. Changes apply next launch.":
              "需启动网易云桌面版并启用全局快捷键 Ctrl+Alt+D。位置、字号和颜色在网易云里设置，不联网查词。下次启动生效。"};
            if(!supported)info.Text+=(en?"\r\n\r\nThis Delusion build has no verified native module loader; radio cannot be enabled.":"\r\n\r\n此 Delusion 构建暂无已验证的原生 MOD 加载器，暂不能启用电台。");
            else if(!string.Equals(Path.GetFileName(root),"VODKA",StringComparison.OrdinalIgnoreCase))
                info.Text+=(en?"\r\n\r\nThe loader has been adapted, but gameplay compatibility is not verified.":"\r\n\r\n已适配加载方式，实际进游戏的兼容性未验证。");
            mod.SetBounds(20,18,510,25); lyrics.SetBounds(40,55,510,25);info.SetBounds(20,93,520,116);
            mod.CheckedChanged+=(s,e)=>lyrics.Enabled=mod.Checked&&supported;
            var apply=new System.Windows.Forms.Button{Text=en?"Apply":"应用",DialogResult=System.Windows.Forms.DialogResult.OK};
            var cancel=new System.Windows.Forms.Button{Text=en?"Cancel":"取消",DialogResult=System.Windows.Forms.DialogResult.Cancel};
            apply.SetBounds(358,219,88,32);cancel.SetBounds(452,219,88,32);
            box.Controls.AddRange(new System.Windows.Forms.Control[]{mod,lyrics,info,apply,cancel});box.AcceptButton=apply;box.CancelButton=cancel;
            if(box.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
            if(mod.Checked&&!supported)throw new IOException(en?"Native Delusion radio loader is unavailable.":"Delusion 原生电台加载器不可用。");
            if(mod.Checked!=radioOn)SetEnabled(root,mod.Checked,en);
            if(mod.Checked){
                EnsureDirectory(Path.GetDirectoryName(marker));EnsureFile(marker);EnsureFile(old);
                if(lyrics.Checked){if(File.Exists(marker))File.Delete(marker);if(File.Exists(old))File.Delete(old);}
                else File.WriteAllText(marker,"disabled");
            }
            report(!mod.Checked?(en?"NetEase Radio disabled; other mods and subtitles are unchanged.":"网易云电台 MOD 已关闭，其他 MOD 和字幕未改动。"):
                (lyrics.Checked?(en?"NetEase Radio and native lyrics enabled for next launch.":"网易云电台与原生歌词已启用，下次启动生效。"):(en?"NetEase Radio enabled; native lyrics disabled.":"网易云电台已启用，原生歌词已关闭。")));
        }
    }

    static string Hash(string file) { using(var h=SHA256.Create())using(var f=File.OpenRead(file)) return BitConverter.ToString(h.ComputeHash(f)).Replace("-",""); }
    internal static bool Enabled(string root) { return File.Exists(Path.Combine(root, "mods", Plugin)); }
    static void EnsureDirectory(string dir) {
        if (Directory.Exists(dir) && (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException(dir);
    }
    static void EnsureFile(string path) {
        if (File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new IOException(Path.GetFileName(path));
    }
    static void CopyNew(string from,string to,List<string> added) {
        if(File.Exists(to)) return;
        string temp=Path.Combine(Path.GetDirectoryName(to),".netease-"+Guid.NewGuid().ToString("N")+".tmp");
        try { File.Copy(from,temp,false); File.Move(temp,to); added.Add(to); }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    internal static void SetEnabled(string root,bool enabled,bool en) {
        string mods=Path.Combine(root,"mods");
        EnsureDirectory(mods);
        string plugin=Path.Combine(mods,Plugin);
        EnsureFile(plugin);
        if(File.Exists(plugin) && Hash(plugin)!=Hashes[2])
            throw new IOException(en?"Another radio uses vi_radio.asi. Nothing changed.":"已存在另一个 vi_radio.asi 电台，未作任何修改。");
        if(!enabled){if(File.Exists(plugin))File.Delete(plugin); return;}
        string src=Assets(root);
        string hook=Path.Combine(src,Hook), existingHook=Path.Combine(mods,Hook);
        EnsureFile(existingHook);
        if(File.Exists(existingHook)&&Hash(existingHook)!=HookHash)
            throw new IOException(en?"Existing ViceHook version differs. Nothing changed.":"现有 ViceHook 版本不同，未作任何修改。");
        for(int i=0;i<Files.Length;i++) {
            string from=Path.Combine(src,Files[i]),to=Path.Combine(mods,Files[i]);
            EnsureFile(to);
            if(!File.Exists(from)||Hash(from)!=Hashes[i]) throw new IOException((en?"Component missing or changed: ":"组件缺失或校验失败：")+Files[i]);
            if(i==0&&File.Exists(to)&&Hash(to)!=Hashes[i]) throw new IOException(en?"Another mod uses icon_rgba.bin. Nothing changed.":"另有模组使用不同的 icon_rgba.bin，未作任何修改。");
        }
        if(!File.Exists(existingHook) && (!File.Exists(hook)||Hash(hook)!=HookHash)) throw new IOException(en?"Bundled ViceHook is missing or changed.":"内置 ViceHook 缺失或校验失败。");
        Directory.CreateDirectory(mods);
        var added=new List<string>();
        try {
            CopyNew(hook,existingHook,added);
            foreach(string name in Files) CopyNew(Path.Combine(src,name),Path.Combine(mods,name),added);
        } catch {
            for(int i=added.Count-1;i>=0;i--) File.Delete(added[i]);
            throw;
        }
    }
}

internal static class QQRadioSettings {
    const string Plugin="qqradio.asi";
    const string HashQQ="461C32D1A25DAB3C39AEFDBC466EE620EEAD423512A1C985F5F9CFF61C1BA9B6";
    const string HashHook="BECFED30AB81B0C15228C0E2239DA8719F4DDD421BAACF4A21E88857A420DD36";
    static string Hash(string file) {using(var h=SHA256.Create())using(var f=File.OpenRead(file))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");}
    static void Plain(string p) {if((Directory.Exists(p)||File.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unsafe path: "+p);}
    static void CopyNew(string source,string target) {
        string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {File.Copy(source,tmp);File.Move(tmp,target);}finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static Button MakeButton(bool en,Action open){
        var b=new Button{Name="QQRadioEntry",Text=en?"QQ Music radio mod":"QQ 音乐电台 MOD",TextAlign=System.Drawing.ContentAlignment.MiddleLeft};
        b.Click+=(sender,e)=>open();return b;
    }
    static void Idle(string root){
        foreach(string name in new[]{"larp","larp-xefg","larp-dlssnr-official","jaxe","vodka","vodka-mvfg","vodka-nr-mvfg","larp-qq"}){
            foreach(var p in System.Diagnostics.Process.GetProcessesByName(name)){
                using(p){string app=null;try{app=p.MainModule.FileName;}catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
                if(app!=null&&app.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请先退出本组游戏和预热。 / Close this game and its prewarming first.");}
            }
        }
    }
    internal static void Show(System.Windows.Forms.IWin32Window owner,string root,bool en,Action<string> report){
        Idle(root);
        var g=Directory.GetParent(root);
        bool d=String.Equals(Path.GetFileName(root),"Delusion-2.0",StringComparison.OrdinalIgnoreCase);
        if(d)g=g.Parent;
        string shared=Path.Combine(g.FullName,@"统一工具箱源码\共享组件");
        string mods=Path.Combine(root,"mods"),dest=Path.Combine(mods,Plugin),hook=Path.Combine(mods,"ViceHook.dll"),off=Path.Combine(mods,"qq-native-follow.disabled");
        Plain(root); Plain(mods);Plain(dest);Plain(off);Plain(hook);
        var installed=File.Exists(dest);
        if(installed&&Hash(dest)!=HashQQ)throw new IOException(en?"A different QQ radio is installed. Nothing was changed.":"已有不同版本的 QQ 电台 MOD，没有覆盖。");
        using(var f=new System.Windows.Forms.Form()){
            f.Text=en?"QQ Music radio mod":"QQ 音乐电台 MOD";
            f.ClientSize=new System.Drawing.Size(550,235);f.Font=new System.Drawing.Font("Microsoft YaHei UI",10);
            f.StartPosition=System.Windows.Forms.FormStartPosition.CenterParent;
            f.FormBorderStyle=System.Windows.Forms.FormBorderStyle.FixedDialog;f.MaximizeBox=false;f.MinimizeBox=false;
            var mod=new System.Windows.Forms.CheckBox{Text=en?"Enable the separate QQ Music station":"启用独立 QQ 音乐电台",Checked=installed};
            var lyric=new System.Windows.Forms.CheckBox{Text=en?"Show QQ Music desktop lyrics":"听 QQ 音乐台时显示桌面歌词",Checked=!File.Exists(off),Enabled=installed};
            var note=new System.Windows.Forms.Label{Text=en?"Use the matching engine shipped with this toolbox. Start QQ Music and keep Ctrl+Alt+W set to Show/Hide desktop lyrics. PageUp/PageDown skips tracks. NetEase is independent.":"使用此工具包提供的对应组引擎。先开 QQ 音乐，并把显示/隐藏桌面歌词设为 Ctrl+Alt+W。PageUp / PageDown 切歌，不影响网易云。"};
            var ok=new System.Windows.Forms.Button{Text=en?"Apply":"应用",DialogResult=System.Windows.Forms.DialogResult.OK};
            var cancel=new System.Windows.Forms.Button{Text=en?"Cancel":"取消",DialogResult=System.Windows.Forms.DialogResult.Cancel};
            mod.SetBounds(20,15,500,29);lyric.SetBounds(40,50,480,29);note.SetBounds(20,90,510,94);ok.SetBounds(348,187,84,32);cancel.SetBounds(443,187,84,32);
            mod.CheckedChanged+=(s,e)=>lyric.Enabled=mod.Checked;
            f.Controls.AddRange(new System.Windows.Forms.Control[]{mod,lyric,note,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
            if(f.ShowDialog(owner)!=System.Windows.Forms.DialogResult.OK)return;
            Idle(root);
            if(mod.Checked){
                string src=Path.Combine(shared,"QQ.Radio",Plugin),v=Path.Combine(shared,"NetEase.Radio","ViceHook.dll");
                Plain(src);Plain(v);
                if(!File.Exists(src)||Hash(src)!=HashQQ)throw new IOException(en?"QQ component missing or changed.":"QQ 电台组件缺失或校验失败。");
                if(File.Exists(hook)?Hash(hook)!=HashHook:!File.Exists(v)||Hash(v)!=HashHook)throw new IOException(en?"Incompatible ViceHook; nothing was changed.":"ViceHook 不匹配，没有覆盖。");
                Directory.CreateDirectory(mods);
                if(!File.Exists(hook))CopyNew(v,hook);
                if(!installed)CopyNew(src,dest);
                if(lyric.Checked){if(File.Exists(off))File.Delete(off);}else File.WriteAllText(off,"disabled");
            }else if(installed)File.Delete(dest);
            report(mod.Checked?(en?"Independent QQ Music radio enabled; takes effect on next launch.":"独立 QQ 音乐电台已开启，下次启动生效。"):(en?"QQ Music radio disabled.":"QQ 音乐电台已关闭。"));
        }
    }
}