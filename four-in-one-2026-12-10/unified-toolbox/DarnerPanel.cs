using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;

internal sealed class DarnerPanel : Form {
    const string Release="https://git.gtahub.st/TrustNo1/Darner/releases/tag/v2026.12.08.01";
    const string Hash="8AF09AC299E4FE8CAACF60412D71BE3BDF0C466F5CD5FEB7322BDD54771E25C3";
    readonly string root, exe, state, data, cache, shared;
    readonly TextBox log = new TextBox { Dock=DockStyle.Fill, Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical };
    Process game, captions;
    string preloadLog;
    StreamWriter preloadOutput;
    object preloadGate;
    readonly Timer timer=new Timer {Interval=600};
    readonly List<Button> darnerButtons=new List<Button>();
    readonly ComboBox sr=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=200};
    internal Func<bool> OtherEditionBusy;
    internal bool UnifiedWorking {get {return game!=null&&!game.HasExited;}}
    string Setting(string x){return Path.Combine(state,x+".txt");}
    string Read(string x){var p=Setting(x);return File.Exists(p)?File.ReadAllText(p).Trim():"";}
    void Write(string x,string value){Directory.CreateDirectory(state);File.WriteAllText(Setting(x),value,Encoding.UTF8);}
    string GameFile {get {var dir=Read("game-dir"); return dir.Length==0?"":Path.Combine(dir,"game_scarlett_master.exe");}}
    internal DarnerPanel(string path) {
        root=path;exe=Path.Combine(root,@"bin\darner.exe");state=Path.Combine(root,"user");data=Path.Combine(state,"data");cache=Path.Combine(state,"cache");shared=root;
        BackColor=Color.FromArgb(245,247,249);ForeColor=Color.FromArgb(36,47,55);Font=new Font("Microsoft YaHei UI",10);
        var page=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(25,16,25,15),RowCount=5,ColumnCount=1};
        foreach(int h in new[]{55,44})page.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        page.RowStyles.Add(new RowStyle(SizeType.Percent,100));page.RowStyles.Add(new RowStyle(SizeType.Absolute,29));page.RowStyles.Add(new RowStyle(SizeType.Absolute,125));
        page.Controls.Add(new Label{Text="Darner  ·  便携工具箱",AutoSize=true,Font=new Font(Font.FontFamily,23,FontStyle.Bold),ForeColor=Color.FromArgb(224,201,153)},0,0);
        page.Controls.Add(new Label{Text="12.08.01 正式版  ·  F1 设置 / 预热，F3 性能统计。存档、缓存和其他三组隔离。",Dock=DockStyle.Fill},0,1);
        var buttons=new TableLayoutPanel{Name="DarnerSections",Dock=DockStyle.Fill,ColumnCount=3,RowCount=11};
        for(int i=0;i<3;i++)buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3));
        foreach(int height in new[]{28,54,28,54,54,28,54,28,54,28,54})buttons.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
        Section(buttons,0,"01    基础设置");Section(buttons,2,"02    控制与画面");
        Section(buttons,5,"03    文件与维护");Section(buttons,7,"04    附加工具");Section(buttons,9,"05    诊断与帮助");
        ButtonAt(buttons,0,"启动 Darner",Play);ButtonAt(buttons,1,"预热着色器 / 管线",Preload);ButtonAt(buttons,2,"设置游戏目录",Configure);
        ButtonAt(buttons,3,"超分设置",SuperResolution);ButtonAt(buttons,4,"打开预热日志",()=>{var dir=Path.Combine(state,"logs");Directory.CreateDirectory(dir);Process.Start(dir);});ButtonAt(buttons,5,"帧生成 / 快捷键",()=>MessageBox.Show(this,"游戏内 F1 可调超分、插帧与画质；F3 查看统计。Darner 这版没有经验证的 XeSS 超分或 XeSS 插帧支持。","Darner 设置"));
        ButtonAt(buttons,6,"导出 Darner 存档",Export);ButtonAt(buttons,7,"导入 Darner 存档",Import);ButtonAt(buttons,8,"随游戏启动字幕",Subs);
        ButtonAt(buttons,9,"打开配置与日志",()=>{Directory.CreateDirectory(state);Process.Start(state);});ButtonAt(buttons,10,"Darner 官方发布",()=>Process.Start(Release));ButtonAt(buttons,11,"字幕与功能说明",()=>MessageBox.Show(this,"字幕使用内置多库追踪，和 L 组共用字幕布局。先在本页打开随游戏启动，进游戏按 F2 设置、F5 开关。本机有已还原的旧警频库时会单独显示警频。缓存不跨组迁移。","使用说明"));
        ButtonAt(buttons,12,"安装豪华版补丁",()=>InstallMod("豪华补丁",new[]{"ultimate_dlc_unlock.dll"}));
        ButtonAt(buttons,13,SharedAddon.TrainerLabel(root,"Darner",false),()=>{Idle();SharedAddon.TrainerSettings(root,"Darner",false,TopLevelControl as Form??this,Say);darnerButtons[13].Text=SharedAddon.TrainerLabel(root,"Darner",false);});
        darnerButtons[13].Name="TrainerSelector";
        ButtonAt(buttons,14,"帧生成设置",LosslessSettings);
        ButtonAt(buttons,15,"键鼠 / 手柄设置",()=>MessageBox.Show(this,"在游戏中按 F1，开启 MOUSE AND KEYBOARD，然后重启游戏；再次按 F1 进入 KEY BINDINGS 设置按键与鼠标灵敏度。关闭该选项则使用手柄。设置由 Darner 自己保存。","Darner 键鼠设置",MessageBoxButtons.OK,MessageBoxIcon.Information));
        ReflowActions(buttons);
        var actionScroll=new Panel{Dock=DockStyle.Fill,AutoScroll=false,BackColor=BackColor};actionScroll.Controls.Add(buttons);
        page.Controls.Add(actionScroll,0,2);page.Controls.Add(new Label{Text="操作记录",Dock=DockStyle.Fill},0,3);
        log.BackColor=Color.White;log.ForeColor=ForeColor; page.Controls.Add(log,0,4);Controls.Add(page);
        timer.Tick+=(s,e)=>{ if(game!=null&&game.HasExited){if(preloadLog!=null){game.WaitForExit();int pc=game.ExitCode;game.Dispose();game=null;timer.Stop();lock(preloadGate){preloadOutput.Dispose();}preloadOutput=null;preloadGate=null;preloadLog=null;Say(pc==0?"预热完成。可手动启动 Darner。":"预热失败，退出码 "+pc+"。请查看预热日志。");return;} int c=game.ExitCode;game.Dispose();game=null; if(captions!=null){try{if(!captions.HasExited)captions.Kill();}catch(InvalidOperationException){}captions.Dispose();captions=null;} Say(c==0?"游戏正常退出。":"游戏退出码 "+c+"。请查看 Darner 日志。");timer.Stop();} };
        Disposed+=(s,e)=>timer.Dispose();
        Say("准备就绪。请先设置本组游戏目录。");
    }
    internal void UnifiedGuide(){MessageBox.Show(this,"请先设置本组游戏目录。\n游戏内按 F1 设置画面和键鼠，按 F3 查看性能统计。\n存档可在文件与维护中导入或导出；字幕和附加工具按需设置。","Darner 使用说明",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    internal void UnifiedSupport(){Process.Start(new ProcessStartInfo(Path.Combine(shared,"support.html")){UseShellExecute=true});}
    internal void UnifiedStart(){try{Play();}catch(Exception ex){Say("未完成："+ex.Message);}}
    void ButtonAt(TableLayoutPanel b,int i,string title,Action op) {
        var x=new Button{Text=title,Dock=DockStyle.Fill,Margin=new Padding(2,3,6,4),FlatStyle=FlatStyle.Flat,BackColor=BackColor,ForeColor=ForeColor,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0),UseVisualStyleBackColor=false};
        x.FlatAppearance.BorderSize=0;x.FlatAppearance.MouseOverBackColor=Color.FromArgb(225,233,237);if(i==0)x.Visible=false;
        x.Click+=(s,e)=>{try{op();}catch(Exception err){Say("未完成："+err.Message);}};darnerButtons.Add(x);
        int[] cols={0,0,1,0,0,1,0,1,2,1,2,2,0,1,2,0};
        int[] rows={1,1,1,3,10,3,6,6,6,10,10,8,8,8,3,4};
        b.Controls.Add(x,cols[i],rows[i]);
    }
    void ReflowActions(TableLayoutPanel grid){
        var labels=grid.Controls.Cast<Control>().Where(c=>!(c is Button)).ToArray();grid.SuspendLayout();grid.Controls.Clear();foreach(var c in labels)c.Dispose();
        grid.ColumnStyles.Clear();grid.ColumnCount=1;grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.RowStyles.Clear();
        int[][] groups={new[]{1,2},new[]{3,5,14,15},new[]{12,13},new[]{6,7,8,11},new[]{4,9,10}};
        string[] titles={"01   基础设置","02   控制、画面与插帧","03   修改器与 DLC","04   存档与字幕","05   文件管理与诊断"};
        int row=0;grid.RowCount=groups.Length*2;grid.Dock=DockStyle.Top;grid.Height=groups.Sum(g=>g.Length)*45+groups.Length*32;
        for(int k=0;k<groups.Length;k++){
            var entries=groups[k].Select(i=>darnerButtons[i]).ToList();
            if(k==1){entries.Add(SharedAddon.Open033Button(false,Say));entries.Add(BundlePrune.ButtonFor(4,false));entries.Add(BundlePrune.ButtonFor(5,false));}
            if(k==4)entries.Add(BundlePrune.ButtonFor(3,false));
            if(k==3)entries.Add(SharedAddon.PoliceImportButton(root,false,Say));
            CategoryList.Add(grid,ref row,titles[k],entries,Font,k==0);
        }
        grid.ResumeLayout(true);
    }
    void Section(TableLayoutPanel grid,int row,string title){
        var label=new Label{Text=title,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(224,201,153),Font=new Font(Font.FontFamily,9,FontStyle.Bold),Margin=new Padding(2,0,0,0)};
        grid.Controls.Add(label,0,row);grid.SetColumnSpan(label,3);
    }
    void Say(string s){if(!IsDisposed)log.AppendText(DateTime.Now.ToString("HH:mm:ss")+"  "+s+Environment.NewLine);}
    void Idle(){if(UnifiedWorking||(OtherEditionBusy!=null&&OtherEditionBusy()))throw new InvalidOperationException("请先退出正在运行的游戏或维护任务。");}
    void Configure(){Idle();using(var f=new FolderBrowserDialog{Description="选择含 game_scarlett_master.exe 的文件夹",ShowNewFolderButton=false}){if(f.ShowDialog(this)!=DialogResult.OK)return;if(!File.Exists(Path.Combine(f.SelectedPath,"game_scarlett_master.exe")))throw new IOException("未找到 game_scarlett_master.exe");Write("game-dir",f.SelectedPath);Say("Darner 游戏目录已保存。");}}
    void InstallMod(string name,string[] files){
        Idle();
        var source=Path.Combine(Directory.GetParent(root).FullName,"JAXE","附加工具",name);
        var destination=Path.Combine(state,"mods");
        foreach(var file in files)if(!File.Exists(Path.Combine(source,file)))throw new FileNotFoundException("缺少组件："+file);
        Directory.CreateDirectory(destination);
        foreach(var file in files){var dest=Path.Combine(destination,file);if(File.Exists(dest))File.Copy(dest,dest+".backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));File.Copy(Path.Combine(source,file),dest,true);}
        Write("mods-enabled","on");
        Say("已安装 "+name+" 并启用模组加载。兼容性需游戏内确认。");
    }
    void LosslessSettings(){
        Idle();
        using(var d=new Form{Text="Darner 帧生成设置",ClientSize=new Size(440,200),StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=ForeColor,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
            var method=new ComboBox{Left=18,Top=42,Width=390,DropDownStyle=ComboBoxStyle.DropDownList};
            bool hasLS=SharedAddon.HasBundledLossless(root);
            var modes=new object[]{"使用 Darner 游戏内设置","小黄鸭 LSFG 3 · 2×","小黄鸭 LSFG 3 · 3×","小黄鸭 LSFG 3 · 4×","NVIDIA Streamline · DLSS FG 2×","NVIDIA Streamline · DLSS FG 3×","NVIDIA Streamline · DLSS FG 4×"};
            int[] ids=BundlePrune.ChoiceIds(modes.Length,1,3,hasLS);
            method.Items.AddRange(ids.Select(i=>modes[i]).ToArray());
            string saved=Read("lossless");int n,fg;int value=int.TryParse(saved,out n)&&n>=2&&n<=4?n-1:0;
            if(int.TryParse(Read("streamline-fg"),out fg)&&fg>=2&&fg<=4)value=fg+2;
            method.SelectedIndex=Math.Max(0,Array.IndexOf(ids,value));
            var save=new Button{Text="保存",Left=218,Top=145,Width=90,Height=34,DialogResult=DialogResult.OK};
            var cancel=new Button{Text="取消",Left=318,Top=145,Width=90,Height=34,DialogResult=DialogResult.Cancel};
            d.Controls.AddRange(new Control[]{new Label{Text="选择插帧方式和倍数",Left=18,Top=13,AutoSize=true},method,new Label{Text=hasLS?"选择小黄鸭后，启动游戏时自动配置并运行。\n请使用无边框或窗口模式，并在 F1 中确认内置插帧关闭。":"下次启动生效；也可以继续使用游戏内 F1 设置。",Left=18,Top=80,Width=400,Height=55},save,cancel});d.AcceptButton=save;d.CancelButton=cancel;
            if(d.ShowDialog(this)==DialogResult.OK){int choice=ids[method.SelectedIndex];Write("lossless",choice>=1&&choice<=3?(choice+1).ToString():"off");Write("streamline-fg",choice>=4?(choice-2).ToString():"off");Say("帧生成设置已保存，下次启动生效。");}
        }
    }
    void StartLossless(int multiplier){
        var app=SharedAddon.Lossless(root);if(!File.Exists(app))throw new FileNotFoundException("共用小黄鸭文件缺失："+app);
        string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Lossless Scaling\Settings.xml");
        var running=Process.GetProcessesByName("LosslessScaling");
        try{if(running.Length>0){if(!Toolbox.PrepareLosslessProfile(settings,exe,multiplier,false))throw new IOException("请先退出正在运行的小黄鸭，再启动游戏以应用 Darner 的设置。");Say("小黄鸭已在运行，等待 Darner 窗口。");return;}}
        finally{foreach(var p in running)p.Dispose();}
        Toolbox.PrepareLosslessProfile(settings,exe,multiplier,true);
        if(Process.Start(new ProcessStartInfo(app,"-StartMinimized"){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app)})==null)throw new IOException("小黄鸭启动失败。");
        Say("小黄鸭已启动，等待 Darner 窗口；LSFG 3 · "+multiplier+"×。");
    }
    void SuperResolution(){
        Idle();
        string[] labels={"使用游戏 F1 设置","游戏原生（关闭 DLSS）","DLSS · DLAA","DLSS · 质量","DLSS · 平衡","DLSS · 性能","DLSS · 超级性能"};
        string[] keys={"","off","dlaa","quality","balanced","performance","ultraperformance"};
        using(var d=new Form{Text="Darner 超分设置",Width=420,Height=210,StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=ForeColor,Font=Font}){
            var c=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=18,Top=46,Width=360};c.Items.AddRange(labels);c.SelectedIndex=Math.Max(0,Array.IndexOf(keys,Read("upscaler")));
            var b=new Button{Text="保存",Left=290,Top=115,Width=90,Height=34,DialogResult=DialogResult.OK}; d.AcceptButton=b;
            d.Controls.AddRange(new Control[]{new Label{Text="仅调超分，不更改插帧方式。FSR 请在游戏 F1 设置。",Left=18,Top=16,AutoSize=true},c,b});
            if(d.ShowDialog(this)==DialogResult.OK){Write("upscaler",keys[c.SelectedIndex]);Say("超分设置已保存，下次启动生效。");}
        }
    }
    void Subs(){if(MessageBox.Show(this,"Darner 启动时打开内置字幕？\n选「否」关闭；字幕组件已随工具箱提供。","Darner 字幕",MessageBoxButtons.YesNo)==DialogResult.Yes){Write("subtitles","on");Say("已开启字幕启动联动。尚未实机验证。");}else{Write("subtitles","off");Say("已关闭字幕启动联动。");}}
    static string Quote(string path){if(path.IndexOf('"')>=0)throw new IOException("路径包含无效引号。");return "\""+path+"\"";}

    int MaxPreloadJobs {get {return Math.Max(1,Environment.ProcessorCount);}}
    string PreloadArguments(string folder,int jobs){
        if(jobs<0||jobs>MaxPreloadJobs)throw new ArgumentOutOfRangeException("jobs");
        return "preload"+(jobs==0?"":" --jobs "+jobs.ToString(System.Globalization.CultureInfo.InvariantCulture))+" "+Quote(folder);
    }
    ProcessStartInfo DarnerStartInfo(string args){
        var psi=new ProcessStartInfo(exe,args){UseShellExecute=false,WorkingDirectory=root,CreateNoWindow=true};
        psi.EnvironmentVariables["DARNER_HOME"]=state;psi.EnvironmentVariables["DARNER_DATA_DIR"]=data;psi.EnvironmentVariables["DARNER_CACHE_DIR"]=cache;
        string streamline=Path.Combine(Directory.GetParent(root).FullName,@"统一工具箱源码\共享组件\Streamline");
        if(File.Exists(Path.Combine(streamline,"sl.interposer.dll")))psi.EnvironmentVariables["DARNER_STREAMLINE_DIR"]=streamline;
        psi.EnvironmentVariables["DARNER_UPDATE_CHECK"]="0";psi.EnvironmentVariables["DARNER_MODS"]=Read("mods-enabled")=="on"?"1":"0";
        string worldSettings=Path.Combine(root,@"trainer-settings\worldsmith");
        if(File.Exists(Path.Combine(worldSettings,"settings.txt")))psi.EnvironmentVariables["WORLDSMITH_DATA_DIR"]=worldSettings;
        return psi;
    }
    void Preload(){
        Idle();
        var title=GameFile;if(!File.Exists(title))throw new IOException("请先设置本组游戏目录。");
        int jobs;
        using(var dialog=new Form{Text="Darner · 着色器与管线预热",Width=440,Height=210,StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=ForeColor,Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
            var label=new Label{Text="CPU 并行数：0 为自动；手选同时用于着色器和管线阶段。",Left=18,Top=16,Width=385,Height=44};
            var count=new NumericUpDown{Name="PreloadJobs",Left=18,Top=67,Width=110,Minimum=0,Maximum=MaxPreloadJobs};
            int saved;if(int.TryParse(Read("preload-jobs"),out saved)&&saved>=0&&saved<=MaxPreloadJobs)count.Value=saved;
            var start=new Button{Text="开始预热",Left=180,Top=112,Width=102,Height=36,DialogResult=DialogResult.OK};
            var cancel=new Button{Text="取消",Left=296,Top=112,Width=102,Height=36,DialogResult=DialogResult.Cancel};
            dialog.AcceptButton=start;dialog.CancelButton=cancel;
            dialog.Controls.AddRange(new Control[]{label,count,start,cancel});
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            jobs=(int)count.Value;
        }
        Idle();Directory.CreateDirectory(data);Directory.CreateDirectory(cache);
        var logsDir=Path.Combine(state,"logs");Directory.CreateDirectory(logsDir);
        var outPath=Path.Combine(logsDir,"toolbox-preload-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".log");
        var output=new StreamWriter(outPath,false,new UTF8Encoding(false)){AutoFlush=true};
        object gate=new object();
        var psi=DarnerStartInfo(PreloadArguments(Path.GetDirectoryName(title),jobs));
        psi.EnvironmentVariables.Remove("DARNER_PRELOAD_JOBS");
        psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;
        psi.StandardOutputEncoding=Encoding.UTF8;psi.StandardErrorEncoding=Encoding.UTF8;
        var child=new Process{StartInfo=psi};
        DataReceivedEventHandler receive=(sender,e)=>{if(e.Data!=null)lock(gate){try{output.WriteLine(e.Data);}catch(IOException){}catch(ObjectDisposedException){}}};
        child.OutputDataReceived+=receive;child.ErrorDataReceived+=receive;
        Write("preload-jobs",jobs.ToString());
        try{if(!child.Start())throw new IOException("无法启动 Darner 预热。");}
        catch {output.Dispose();child.Dispose();throw;}
        game=child;preloadLog=outPath;preloadOutput=output;preloadGate=gate;timer.Start();
        child.BeginOutputReadLine();child.BeginErrorReadLine();
        Say("开始预热 · CPU "+(jobs==0?"自动":jobs.ToString()+" 路")+"。预热完成后不会自动启动游戏。");
        Say("日志："+Path.GetFileName(outPath)+"（见「打开配置与日志」下的 logs）");
    }


    static string SharedPython(string dir,string app){
        var local=Path.Combine(dir,"python",app);
        if(File.Exists(local))return local;
        var parent=Directory.GetParent(dir);
        return parent==null?local:Path.Combine(parent.FullName,"统一工具箱源码","共享组件","python",app);
    }
    void Play(){
        Idle();var title=GameFile;if(!File.Exists(title))throw new IOException("请先设置本组游戏目录。");
        Directory.CreateDirectory(data);Directory.CreateDirectory(cache);
        string mode=Read("upscaler"); if(!new[]{"","off","dlaa","quality","balanced","performance","ultraperformance"}.Contains(mode))throw new IOException("超分设置无效。");
        string ls=Read("lossless");int multiplier;
        if(ls!=""&&ls!="off"&&(!int.TryParse(ls,out multiplier)||multiplier<2||multiplier>4))throw new IOException("小黄鸭设置无效，请重新设置。");
        bool useLossless=int.TryParse(ls,out multiplier)&&multiplier>=2&&multiplier<=4;
        if(useLossless&&!SharedAddon.HasBundledLossless(root)){useLossless=false;Say("便携版小黄鸭未安装，本次不启动它。");}
        if(useLossless)StartLossless(multiplier);
        int streamRatio;bool useStream=int.TryParse(Read("streamline-fg"),out streamRatio)&&streamRatio>=2&&streamRatio<=4;
        if(useStream&&useLossless)throw new IOException("请重新选择一种帧生成方式。");
        string args="play "+Quote(title)+(mode==""?"":" --dlss "+mode)+(useLossless?" --set DARNER_FRAMEGEN=0":useStream?" --framegen "+streamRatio+" --fg-type dlss":"");
        var psi=DarnerStartInfo(args);
        game=Process.Start(psi);if(game==null)throw new IOException("无法启动 Darner。");
        timer.Start();Say("Darner 已启动（PID "+game.Id+"）。");
        if(Read("subtitles")=="on"){
            var python=SharedPython(shared,"pythonw.exe");var script=Path.Combine(shared,@"RadioSub\radio.py");
            if(File.Exists(python)&&SharedAddon.CaptionsPresent(shared)){
                captions=Process.Start(new ProcessStartInfo(python,"-B "+Quote(script)+" "+game.Id){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(script),CreateNoWindow=true});
                Say("字幕辅助进程已启动，显示效果请进游戏确认。");
            }else Say("字幕辅助组件不全，请完整解压四组便携工具箱。");
        }
    }
    static void Bound(string p,string parent){
        if(!Path.GetFullPath(p).StartsWith(Path.GetFullPath(parent).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException("无效迁移路径。");
        for(var x=p; x!=null; x=Path.GetDirectoryName(x)){if((Directory.Exists(x)||File.Exists(x))&&(File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0)throw new IOException("迁移路径不能使用链接。");}
    }
    static IEnumerable<string> Files(string dir,string parent){
        foreach(var f in Directory.GetFiles(dir)){Bound(f,parent);yield return f;}
        foreach(var d in Directory.GetDirectories(dir)){Bound(d,parent);foreach(var f in Files(d,parent))yield return f;}
    }
    void Export(){
        Idle();if(!Directory.Exists(data)||!Directory.EnumerateFileSystemEntries(data).Any())throw new IOException("Darner 尚无可导出的存档。");
        using(var f=new SaveFileDialog{Filter="迁移 ZIP|*.zip",FileName="Darner-存档-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".zip"}){if(f.ShowDialog(this)!=DialogResult.OK)return;
            string tmp=f.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{using(var zip=ZipFile.Open(tmp,ZipArchiveMode.Create)){
                using(var w=new StreamWriter(zip.CreateEntry("darner-migration.txt").Open(),Encoding.UTF8))w.Write("darner-data-v1");
                foreach(var p in Files(data,state))zip.CreateEntryFromFile(p,"data/"+p.Substring(data.Length+1).Replace('\\','/'));
            }if(File.Exists(f.FileName))File.Replace(tmp,f.FileName,null);else File.Move(tmp,f.FileName);}
            finally{if(File.Exists(tmp))File.Delete(tmp);}
            Say("Darner 存档已导出；不含着色器、缓存或游戏本体。");
        }
    }
    void Import(){
        Idle();using(var f=new OpenFileDialog{Filter="Darner 迁移 ZIP|*.zip"}){if(f.ShowDialog(this)!=DialogResult.OK)return;
            if(MessageBox.Show(this,"导入将替换本组存档，原存档会保留为可恢复副本。其他组迁移包不能在此导入。继续？","导入 Darner 存档",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            Directory.CreateDirectory(state);var tmp=Path.Combine(state,"import-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(tmp);
            try{
                using(var z=ZipFile.OpenRead(f.FileName)){
                    var m=z.GetEntry("darner-migration.txt");if(m==null||m.Length>64)throw new IOException("不是本工具箱导出的 Darner 存档包。");
                    using(var rd=new StreamReader(m.Open()))if(rd.ReadToEnd()!="darner-data-v1")throw new IOException("不支持此迁移格式。");
                    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long bytes=0;
                    foreach(var e in z.Entries){
                        if(ReferenceEquals(e,m))continue;
                        if(!e.FullName.StartsWith("data/",StringComparison.Ordinal))throw new IOException("迁移包含未知内容。");
                        string rel=e.FullName.Substring(5);
                        if(rel.Split('/').Any(x=>x==""||x=="."||x==".."||x.EndsWith(".")||x.EndsWith(" ")||x.IndexOfAny(Path.GetInvalidFileNameChars())>=0))throw new IOException("不安全的存档文件名。");
                        string dest=Path.Combine(tmp,rel.Replace('/','\\'));Bound(dest,tmp);
                        if(!names.Add(dest))throw new IOException("迁移包有重复路径。");
                        bytes=checked(bytes+e.Length);if(bytes>new DriveInfo(Path.GetPathRoot(state)).AvailableFreeSpace)throw new IOException("磁盘空间不足。");
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));e.ExtractToFile(dest);
                    }
                    if(names.Count==0)throw new IOException("没有存档文件。");
                }
                var bak=Path.Combine(state,"data-before-import-"+Guid.NewGuid().ToString("N"));Bound(data,state);Bound(bak,state);
                if(Directory.Exists(data))Directory.Move(data,bak);
                try{Directory.Move(tmp,data);}catch{if(Directory.Exists(bak)&&!Directory.Exists(data))Directory.Move(bak,data);throw;}
                Say("Darner 存档已导入，缓存不变。");
            }catch{if(Directory.Exists(tmp)){Bound(tmp,state);Directory.Delete(tmp,true);}throw;}
        }
    }
    internal bool VerifyIntegrated(){if(!PreloadArguments(@"C:\Test Path",0).StartsWith("preload ")||PreloadArguments(@"C:\Test Path",0).Contains("--jobs")||PreloadArguments(@"C:\Test Path",1)!="preload --jobs 1 "+Quote(@"C:\Test Path"))return false;using(var h=System.Security.Cryptography.SHA256.Create())using(var f=File.OpenRead(exe)){return BitConverter.ToString(h.ComputeHash(f)).Replace("-","")==Hash&&Controls.Count>0&&root!=state&&SharedAddon.CaptionsPresent(shared)&&File.Exists(Path.Combine(shared,"support.html"));}}
}

