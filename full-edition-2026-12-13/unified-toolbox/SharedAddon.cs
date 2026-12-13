using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;
using System.Security.Cryptography;
internal static class SharedAddon {
    internal static bool HasBundledLossless(string group) {
        var parent=Directory.GetParent(group);
        return parent!=null && File.Exists(Path.Combine(parent.FullName,@"统一工具箱源码\LosslessScaling\LosslessScaling.exe"));
    }
    internal static string Lossless(string group) {
        var adapter=Path.Combine(group,"小黄鸭接口.txt");
        if(!File.Exists(adapter))throw new FileNotFoundException("组内小黄鸭接口文件缺失："+adapter);
        var relative=File.ReadAllText(adapter).Trim();
        var root=Directory.GetParent(group).FullName;
        var expected=Path.GetFullPath(Path.Combine(root,@"统一工具箱源码\LosslessScaling\LosslessScaling.exe"));
        var result=Path.GetFullPath(Path.Combine(group,relative));
        if(!String.Equals(expected,result,StringComparison.OrdinalIgnoreCase))throw new IOException("小黄鸭接口路径不正确。");
        return result;
    }
    internal static string BundledLosslessExe(string group) {
        if(!HasBundledLossless(group))throw new FileNotFoundException("内置小黄鸭已移除。 / Bundled Lossless Scaling was removed.");
        var exe=Path.Combine(Directory.GetParent(group).FullName,@"统一工具箱源码\LosslessScaling\LosslessScaling.exe");
        if((File.GetAttributes(exe)&FileAttributes.ReparsePoint)!=0)throw new IOException("内置小黄鸭路径不是普通文件。 / Invalid bundled executable.");
        return exe;
    }
    internal static bool BundledLosslessRunning(string exe) {
        var running=Process.GetProcessesByName("LosslessScaling");
        try {
            foreach(var p in running) {
                string path=null;
                try { path=p.MainModule.FileName; }
                catch(InvalidOperationException) { if(p.HasExited)continue; }
                catch(System.ComponentModel.Win32Exception) {}
                if(!String.Equals(path,exe,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请先退出另一份正在运行的小黄鸭。 / Close the other running copy of Lossless Scaling first.");
                return true;
            }
            return false;
        } finally { foreach(var p in running)p.Dispose(); }
    }
    internal static void LaunchBundledLossless(string exe,bool minimized) {
        using(var p=Process.Start(new ProcessStartInfo(exe,minimized?"-StartMinimized":"") {
            UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
        })) { if(p==null)throw new IOException("内置小黄鸭启动失败。 / Could not start bundled Lossless Scaling."); }
    }
    internal static bool CaptionsPresent(string group) {
        var local=Path.Combine(group,"RadioSub");
        var parent=Directory.GetParent(group);
        if(parent==null)return false;
        var shared=Path.Combine(parent.FullName,@"统一工具箱源码\共享组件\LARP字幕识别");
        return new[]{Path.Combine(local,"radio.py"),Path.Combine(local,"loopback.exe"),
            Path.Combine(local,"caption_settings.ps1"),Path.Combine(shared,@"audioid\probe2.py"),
            Path.Combine(shared,@"py\runtime\python.exe")}.All(File.Exists);
    }
    internal static void OpenCaptionSettings(string group) {
        if(!CaptionsPresent(group))throw new IOException("字幕组件不全，请完整解压。 / Extract the complete bundle.");
        var script=Path.Combine(group,@"RadioSub\caption_settings.ps1");
        var ps=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
        Process.Start(new ProcessStartInfo(ps,"-NoProfile -ExecutionPolicy RemoteSigned -File \""+script+"\""){UseShellExecute=false,WorkingDirectory=group});
    }

    internal const string LunaHash="EB4BE878B7ED207BDC55E015386AB8D63D0B73B183136AC492280B6B325E5A3A";
    const string GhostHash="B896C7E71532DB6FF9BE7F551B8CD5819F69E2B0C44EC0B0F4A814FCC64E2717";
    const string WorldHash="B2B2F15FEC4677BBEB984B124B8EA81C2DAEF38562C70DD67ADC1DFA87231456";
    const int PadOffset=0x62bf5;
    static readonly int[] KeyOffsets={0x62613,0x6289d,0x628ce,0x6371a,0xcbbf0};
    static readonly byte[] PadOn={0x75,0x0c,0x81,0xfa,0x00,0x65,0xcd,0x1d};
    static readonly byte[] PadOff={0xe9,0x71,0x02,0x00,0x00,0x90,0x90,0x90};
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");}
    static byte[] FixedGhost(byte[] source){
        if(source.Length<=KeyOffsets.Last()||!KeyOffsets.All(i=>source[i]==source[KeyOffsets[0]])||
            !(source.Skip(PadOffset).Take(8).SequenceEqual(PadOn)||source.Skip(PadOffset).Take(8).SequenceEqual(PadOff)))
            throw new IOException("Ghost 版本不匹配，未更改 / Unknown Ghost build.");
        var data=(byte[])source.Clone();
        foreach(int i in KeyOffsets)data[i]=0x73;
        Array.Copy(PadOn,0,data,PadOffset,PadOn.Length);
        if(Hash(data)!=GhostHash)throw new IOException("Ghost 文件校验失败 / Ghost checksum mismatch.");
        foreach(int i in KeyOffsets)data[i]=0x7b;
        Array.Copy(PadOff,0,data,PadOffset,PadOff.Length);
        return data;
    }
    static readonly string[] GhostActions={"spawn_vehicle","give_weapons","clear_wanted","never_wanted","invincible","spawn_companion","spawn_prop","inspect","look"};
    static byte[] GhostIni(byte[] current){
        string s=current==null?"[trainer]\r\nweapon_pickups = no\r\n[risky]\r\nmoney = no\r\n":System.Text.Encoding.UTF8.GetString(current).TrimStart('\uFEFF');
        var section=System.Text.RegularExpressions.Regex.Match(s,@"(?im)^[ \t]*\[keys\][^\r\n]*\r?\n(?:(?!^[ \t]*\[)[\s\S])*");
        if(section.Success)s=s.Remove(section.Index,section.Length).Insert(section.Index,"[keys]\r\n"+string.Join("\r\n",GhostActions.Select(k=>k+" = off"))+"\r\n");
        else s=s.TrimEnd('\r','\n')+"\r\n[keys]\r\n"+string.Join("\r\n",GhostActions.Select(k=>k+" = off"))+"\r\n";
        return new System.Text.UTF8Encoding(false).GetBytes(s);
    }
    static byte[] WorldSettings(byte[] current){
        string s=current==null?"":System.Text.Encoding.UTF8.GetString(current).TrimStart('\uFEFF');
        foreach(var key in new[]{"key_open","key_act","key_fp","pad_act_combo","pad_fp_combo"})
            s=System.Text.RegularExpressions.Regex.Replace(s,@"(?im)^[ \t]*"+key+@"[ \t]*=[^\r\n]*(?:\r?\n|$)","");
        return new System.Text.UTF8Encoding(false).GetBytes(s.TrimEnd('\r','\n')+"\r\nkey_open=123\r\nkey_act=0\r\nkey_fp=0\r\npad_act_combo=0\r\npad_fp_combo=0\r\n");
    }

    internal static void PrepareVodkaGhost(string group){
        var pack=Directory.GetParent(group).FullName;
        var stock=Path.Combine(pack,@"统一工具箱源码\共享组件\Ghost\ghst-trainer.dll");
        var dir=Path.Combine(group,"trainer-ghost");
        var dll=Path.Combine(dir,"ghst-trainer.dll");var ini=Path.Combine(dir,"ghst-trainer.ini");
        foreach(var file in new[]{stock,dll,ini})for(string p=file;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked path: "+p);
        var source=Existing(stock);
        if(source==null||Hash(source)!=GhostHash)throw new IOException("Ghost 原包校验失败 / Ghost component failed integrity checks.");
        var expected=FixedGhost(source);
        var present=Existing(dll);
        if(present!=null&&!present.SequenceEqual(expected))throw new IOException("Ghost 文件不是随包版本，未覆盖 / Unknown Ghost file was left unchanged.");
        if(Directory.Exists(dir)&&Directory.EnumerateFiles(dir).Any(f=>(String.Equals(Path.GetExtension(f),".dll",StringComparison.OrdinalIgnoreCase)||String.Equals(Path.GetExtension(f),".asi",StringComparison.OrdinalIgnoreCase))&&!String.Equals(f,dll,StringComparison.OrdinalIgnoreCase)))throw new IOException("Ghost 独立目录有其他插件，未改动 / Unexpected plug-in in Ghost directory.");
        if(!File.Exists(ini))SaveManaged(ini,GhostIni(null));
        if(present==null)SaveManaged(dll,expected);
    }

    internal static void PrepareLuna(string group,string modDir){
        string source=Path.Combine(Directory.GetParent(group).FullName,@"统一工具箱源码\共享组件\LUNA");
        string dll=Path.Combine(source,"worldsmith.dll");
        if(!File.Exists(dll)||Hash(File.ReadAllBytes(dll))!=LunaHash)throw new IOException("LUNA 组件缺失或校验失败 / LUNA component checksum mismatch.");
        string settings=Path.Combine(group,@"trainer-settings\luna");
        Directory.CreateDirectory(settings); Directory.CreateDirectory(modDir);
        string template=Path.Combine(source,@"worldsmith\settings.txt");
        if(!File.Exists(template))throw new IOException("LUNA 设置模板缺失 / LUNA settings missing.");
        if(!File.Exists(Path.Combine(settings,"settings.txt")))File.Copy(template,Path.Combine(settings,"settings.txt"));
        foreach(string name in new[]{"names.txt","names2.txt","ped-models.tsv","props.txt","vehicles.txt"}){
            string src=Path.Combine(source,"data",name); if(!File.Exists(src))throw new IOException("LUNA 数据表缺失: "+name);
            foreach(string destDir in new[]{settings,modDir,Path.Combine(modDir,"worldsmith")}){
                Directory.CreateDirectory(destDir); string dest=Path.Combine(destDir,name);
                if(!File.Exists(dest))File.Copy(src,dest);
            }
        }
    }
    static string TrainerDir(string group,string edition){
        return Path.Combine(group,edition=="D"?@"Delusion-2.0\trainer":edition=="Darner"?@"user\mods":"mods");
    }
    static string DFlag(string group,string flag){return Path.Combine(group,"Delusion-2.0",flag+"-enabled.txt");}
    static bool On(string f){return File.Exists(f)&&File.ReadAllText(f).Trim()=="on";}
    static string ReadMode(string group,string edition){
        var d=TrainerDir(group,edition);
        bool ghost=edition=="D"?On(DFlag(group,"trainer")):File.Exists(Path.Combine(d,"ghst-trainer.dll"));
        var worldFile=Path.Combine(d,"worldsmith.dll");
        bool luna=edition=="D"?On(DFlag(group,"luna")):File.Exists(worldFile)&&Hash(File.ReadAllBytes(worldFile))==LunaHash;
        bool world=edition=="D"?On(DFlag(group,"worldsmith")):File.Exists(worldFile)&&!luna;
        return (ghost?1:0)+(world?1:0)+(luna?1:0)>1?"conflict":ghost?"ghost":luna?"luna":world?"world":"off";
    }
    static string ModeName(string mode,bool en){
        return mode=="ghost"?"Ghost":mode=="luna"?"LUNA 露娜":mode=="world"?"WorldSmith":mode=="off"?(en?"Off":"关闭"):(en?"Both found":"检测到两个");
    }
    internal static string TrainerLabel(string group,string edition,bool en){
        string mode=ReadMode(group,edition); return (en?"Trainer":"修改器")+"\n"+ModeName(mode,en)+(mode=="luna"?" · F8":" · F12");
    }
    static byte[] Existing(string path){return File.Exists(path)?File.ReadAllBytes(path):null;}
    static void SaveManaged(string path,byte[] bytes){
        if(bytes==null){if(File.Exists(path))File.Delete(path);return;}
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,bytes);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static void GuardTrainerProcess(){
        foreach(string n in new[]{"larp","larp-trainer","larp-xefg","larp-coop-local","jaxe","darner"}){
            var ps=Process.GetProcessesByName(n);var any=ps.Length!=0;foreach(var p in ps)p.Dispose();
            if(any)throw new IOException("请先退出游戏再切换修改器。 / Close the game first.");
        }
    }
    static void GuardDuplicates(string group,string edition){
        if(edition!="L"&&edition!="JAXE")return;
        var folders=new[]{Path.Combine(group,@"bin\mods"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),edition=="L"?"larp":"jaxe","mods")};
        foreach(var path in folders)foreach(var file in new[]{"ghst-trainer.dll","worldsmith.dll"})
            if(File.Exists(Path.Combine(path,file)))throw new IOException("另有修改器副本，未改动： / Another copy was left untouched: "+Path.Combine(path,file));
    }
    static void ApplyTrainer(string group,string edition,string mode,bool guard){
        if(!new[]{"off","ghost","world","luna"}.Contains(mode))throw new ArgumentException("Trainer mode");
        if(guard){GuardTrainerProcess();GuardDuplicates(group,edition);}
        var dir=TrainerDir(group,edition);
        var pack=Directory.GetParent(group).FullName;
        var ghost=Path.Combine(dir,"ghst-trainer.dll");var world=Path.Combine(dir,"worldsmith.dll");
        var ghostBytes=Existing(ghost);var worldBytes=Existing(world);
        if(ghostBytes!=null)FixedGhost(ghostBytes);
        if(worldBytes!=null&&Hash(worldBytes)!=WorldHash&&Hash(worldBytes)!=LunaHash)throw new IOException("不是随包 WorldSmith，未覆盖 / Unknown WorldSmith copy.");
        var ini=Path.Combine(dir,"ghst-trainer.ini");
        var data=Path.Combine(group,"trainer-settings","worldsmith","settings.txt");
        var next=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,byte[]>>();
        Action<string,byte[]> put=(p,b)=>next.Add(new System.Collections.Generic.KeyValuePair<string,byte[]>(p,b));
        byte[] activeGhost=null,activeWorld=null;
        if(mode=="ghost"){
            var stock=Path.Combine(pack,@"统一工具箱源码\共享组件\Ghost\ghst-trainer.dll");
            var source=ghostBytes??Existing(ghost+".disabled")??Existing(stock);
            if(source==null)throw new FileNotFoundException("Ghost DLL 缺失 / Missing Ghost DLL.");
            activeGhost=FixedGhost(source);put(ini,GhostIni(Existing(ini)));
        }
        if(mode=="world"){
            var file=Path.Combine(pack,@"统一工具箱源码\共享组件\WorldSmith\worldsmith.dll");
            activeWorld=Existing(file);
            if(activeWorld==null||Hash(activeWorld)!=WorldHash)throw new IOException("WorldSmith 校验失败 / WorldSmith checksum mismatch.");
            put(data,WorldSettings(Existing(data)));
        }
        if(mode=="luna"){
            PrepareLuna(group,dir);
            activeWorld=Existing(Path.Combine(pack,@"统一工具箱源码\共享组件\LUNA\worldsmith.dll"));
            if(activeWorld==null||Hash(activeWorld)!=LunaHash)throw new IOException("LUNA 校验失败 / LUNA checksum mismatch.");
        }
        if(edition=="D"){
            put(DFlag(group,"luna"),mode=="luna"?System.Text.Encoding.ASCII.GetBytes("on"):System.Text.Encoding.ASCII.GetBytes("off"));
            if(activeGhost!=null)put(ghost,activeGhost);
            var yes=System.Text.Encoding.ASCII.GetBytes("on");var no=System.Text.Encoding.ASCII.GetBytes("off");
            if(mode=="world"){put(DFlag(group,"trainer"),no);put(DFlag(group,"worldsmith"),yes);}
            else{put(DFlag(group,"worldsmith"),no);put(DFlag(group,"trainer"),mode=="ghost"?yes:no);}
        }else{
            if(mode!="ghost"&&ghostBytes!=null&& !File.Exists(ghost+".disabled"))put(ghost+".disabled",ghostBytes);
            if(mode=="world"||mode=="luna"){put(ghost,null);put(world,activeWorld);}
            else{put(world,null);put(ghost,activeGhost);}
            if(edition=="Darner"&&mode!="off")put(Path.Combine(group,@"user\mods-enabled.txt"),System.Text.Encoding.ASCII.GetBytes("on"));
        }
        var old=next.Select(x=>Existing(x.Key)).ToArray();int written=0;
        try{for(;written<next.Count;written++)SaveManaged(next[written].Key,next[written].Value);}
        catch{while(written>0){written--;SaveManaged(next[written].Key,old[written]);}throw;}
    }
    internal static void TrainerSettings(string group,string edition,bool en,Form owner,Action<string> report){
        string original=ReadMode(group,edition);
        using(var f=new Form{Text=en?"Trainer":"修改器",ClientSize=new System.Drawing.Size(458,277),StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,Font=owner.Font,BackColor=owner.BackColor,ForeColor=owner.ForeColor}){
            var title=new Label{Text=en?"Choose the trainer for this group":"选择本组修改器",Left=20,Top=16,Width=418,Height=25};
            var labels=new[]{en?"Off (no trainer)":"关闭（不加载修改器）","Ghost","WorldSmith","LUNA 露娜"};
            var modes=new[]{"off","ghost","world","luna"};
            var radios=labels.Select((x,i)=>new RadioButton{Text=x,Left=24,Top=50+i*30,Width=410,Height=26,Checked=original==modes[i]}).ToArray();
            if(!radios.Any(x=>x.Checked))radios[0].Checked=true;
            var note=new Label{Text=en?"Ghost / WorldSmith: F12; LUNA: F8. Single player.":"Ghost / WorldSmith：F12；LUNA：F8。仅用于单人。",Left=20,Top=175,Width=415,Height=22};
            var extra=new Label{Text=edition=="JAXE"?(en?"JAXE requires System > Mods On.":"JAXE 启动器「系统 → 加载 mods 文件夹」须开启。"):"",Left=20,Top=198,Width=415,Height=22};
            var ok=new Button{Text=en?"Save":"保存",Left=239,Top=227,Width=90,Height=34,DialogResult=DialogResult.OK};
            var cancel=new Button{Text=en?"Cancel":"取消",Left=347,Top=227,Width=90,Height=34,DialogResult=DialogResult.Cancel};
            f.Controls.AddRange(radios);f.Controls.AddRange(new Control[]{title,note,extra,ok,cancel});f.AcceptButton=ok;f.CancelButton=cancel;
            if(f.ShowDialog(owner)!=DialogResult.OK)return;
            string mode=modes[Array.FindIndex(radios,x=>x.Checked)];
            ApplyTrainer(group,edition,mode,true);
            report((en?"Trainer: ":"修改器：")+ModeName(mode,en)+(en?". Applies next launch.": "，下次启动生效。")+(mode=="off"?"":mode=="luna"?" F8":" F12"));
        }
    }

    internal static Button Open033Button(bool english,Action<string> report){
        var button=new Button{Name="Open033Window",Text=english?"Open 033 frame-gen window":"打开 033 插帧窗口",
            TextAlign=System.Drawing.ContentAlignment.MiddleLeft};
        button.Click+=(sender,e)=>{
            for(Control c=button.Parent;c!=null;c=c.Parent){
                var hub=c as UnifiedHub;
                if(hub!=null){hub.Open033(english);return;}
            }
            report(english?"Open the unified toolbox to use 033.":"请从四组统一工具箱打开 033。");
        };
        return button;
    }

    internal const string PoliceRelease = "https://github.com/liusihang/Veyra-LocalizationPlus/releases/tag/localizationplus-db-2026.12.7";
    internal const string PoliceZip = "LocalizationPlus-Database-Police-2026.12.7.zip";
    static void PoliceDialog(string group,bool en,Form owner,Action<string> report,string initial){
        var root=Directory.GetParent(group).FullName;
        var addon=Path.Combine(root,@"统一工具箱源码\共享组件\LARP字幕识别");
        var python=Path.Combine(addon,@"py\runtime\python.exe");
        var script=Path.Combine(addon,"import_police.py");
        if(!File.Exists(python)||!File.Exists(script))throw new IOException(en?"Extract the complete toolbox first.":"警频导入组件缺失，请完整解压工具箱。");
        using(var dlg=new Form{Text=en?"Import police subtitles":"导入警频字幕",ClientSize=new System.Drawing.Size(640,376),StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,BackColor=owner.BackColor,ForeColor=owner.ForeColor,Font=owner.Font}){
            var instructions=new Label{Text=(en?"Download only this ZIP from the author's release. Leave it zipped.":"只下载作者发布页里的这个 ZIP，不用解压。")+"\n"+PoliceZip,
                Left=18,Top=14,Width=601,Height=53};
            var download=new Button{Text=en?"Open author release":"打开作者下载页",Left=18,Top=74,Width=175,Height=36};
            var choose=new Button{Text=en?"Select Police ZIP…":"选择 Police ZIP…",Left=207,Top=74,Width=175,Height=36};
            var close=new Button{Text=en?"Close":"关闭",Left=509,Top=74,Width=110,Height=36};
            var output=new TextBox{Left=18,Top=124,Width=601,Height=229,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical};
            bool busy=false;
            Action<string> write=line=>{if(!dlg.IsDisposed&&dlg.IsHandleCreated)try{dlg.BeginInvoke(new Action(()=>{if(!dlg.IsDisposed)output.AppendText(line+Environment.NewLine);}));}catch(InvalidOperationException){}};
            Action<string> run=path=>{
                if(busy)return;
                if(!File.Exists(path)||!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){
                    output.AppendText((en?"Select the original Police ZIP.":"请选择原始 Police ZIP。")+Environment.NewLine);return;
                }
                var info=new ProcessStartInfo(python,"-B \""+script+"\" \""+path+"\""){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=addon,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
                info.EnvironmentVariables["PYTHONIOENCODING"]="utf-8";info.EnvironmentVariables["NUMBA_NUM_THREADS"]="2";
                var process=new Process{StartInfo=info,EnableRaisingEvents=true};
                process.OutputDataReceived+=(sender,args)=>{if(args.Data!=null)write(args.Data);};
                process.ErrorDataReceived+=(sender,args)=>{if(args.Data!=null)write(args.Data);};
                process.Exited+=(sender,args)=>System.Threading.ThreadPool.QueueUserWorkItem(_=>{
                    process.WaitForExit();int code=process.ExitCode;process.Dispose();
                    if(dlg.IsHandleCreated&&!dlg.IsDisposed)try{dlg.BeginInvoke(new Action(()=>{
                        busy=false;choose.Enabled=true;close.Enabled=true;
                        var note=code==0?(en?"Police subtitles ready. Restart the game.":"警频已导入，重启游戏生效。"):(en?"Import failed. Existing subtitles were kept.":"导入失败，原字幕不变。");
                        output.AppendText(note+Environment.NewLine);report(note);
                    }));}catch(InvalidOperationException){}
                });
                busy=true;choose.Enabled=false;close.Enabled=false;output.AppendText(Path.GetFileName(path)+Environment.NewLine);
                try{process.Start();process.BeginOutputReadLine();process.BeginErrorReadLine();}
                catch(Exception ex){busy=false;choose.Enabled=true;close.Enabled=true;process.Dispose();output.AppendText(ex.Message+Environment.NewLine);}
            };
            download.Click+=(s,e)=>Process.Start(new ProcessStartInfo(PoliceRelease){UseShellExecute=true});
            choose.Click+=(s,e)=>{using(var pick=new OpenFileDialog{Filter="ZIP (*.zip)|*.zip",CheckFileExists=true,Multiselect=false})
                if(pick.ShowDialog(dlg)==DialogResult.OK)run(pick.FileName);};
            close.Click+=(s,e)=>dlg.Close();
            dlg.FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
            dlg.Controls.AddRange(new Control[]{instructions,download,choose,close,output});
            if(initial!=null)dlg.Shown+=(s,e)=>run(initial);
            dlg.ShowDialog(owner);
        }
    }

}
